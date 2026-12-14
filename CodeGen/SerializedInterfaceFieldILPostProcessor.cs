using Unity.CompilationPipeline.Common.ILPostProcessing;
using Unity.CompilationPipeline.Common.Diagnostics;
using Mono.Cecil.Cil;
using Mono.Cecil;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SerializedInterfaceFieldILPostProcessor.CodeGen
{
    public partial class SerializedInterfaceFieldILPostProcessor : ILPostProcessor
    {
        private const string CoreModuleFileName = "UnityEngine.CoreModule.dll";
        private const string RuntimeFileName = "SerializedInterfaceField.Runtime.dll";
        private const string ListTypeName = "System.Collections.Generic.List`1";
        private const string DictionaryTypeName = "System.Collections.Generic.Dictionary`2";

        public override ILPostProcessor GetInstance()
        {
            return this;
        }
        public override bool WillProcess(ICompiledAssembly compiledAssembly)
        {
            return compiledAssembly.References.Any(path => IsAssemblyFile(path, CoreModuleFileName))
                && compiledAssembly.References.Any(path => IsAssemblyFile(path, RuntimeFileName));
        }

        private static bool IsAssemblyFile(string path, string fileName)
        {
            return string.Equals(Path.GetFileName(path), fileName, StringComparison.OrdinalIgnoreCase);
        }

        public override ILPostProcessResult Process(ICompiledAssembly compiledAssembly)
        {
            ILData data = AttributeManager.GetData(compiledAssembly);

            AssemblyResolver loader = new();

            HashSet<string> folders = new();

            foreach (var reference in compiledAssembly.References)
            {
                folders.Add(Path.Combine(Environment.CurrentDirectory, Path.GetDirectoryName(reference)));
            }

            foreach (var folder in folders)
            {
                loader.AddSearchDirectory(folder);
            }

            InMemoryAssembly input = compiledAssembly.InMemoryAssembly;
            bool hasSymbols = input.PdbData is { Length: > 0 };
            using var inputPeStream = new MemoryStream(input.PeData);
            using var inputPdbStream = hasSymbols ? new MemoryStream(input.PdbData) : null;

            var readerParameters = new ReaderParameters
            {
                InMemory = true,
                AssemblyResolver = loader,
                ReadSymbols = hasSymbols,
                SymbolStream = inputPdbStream,
                ReadingMode = ReadingMode.Deferred
            };

            using AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(inputPeStream, readerParameters);

            ProcessAssembly(assembly, data);

            var diagnostics = Diagnostics.Flush().ToList();

            if (diagnostics.Any(message => message.DiagnosticType == DiagnosticType.Error))
            {
                return new ILPostProcessResult(null, diagnostics);
            }

            using var peStream = new MemoryStream();
            using var pdbStream = hasSymbols ? new MemoryStream() : null;

            var writeParameters = new WriterParameters
            {
                SymbolWriterProvider = hasSymbols ? new PortablePdbWriterProvider() : null,
                WriteSymbols = hasSymbols,
                SymbolStream = pdbStream
            };

            assembly.Write(peStream, writeParameters);

            return new ILPostProcessResult(
                new InMemoryAssembly(peStream.ToArray(), pdbStream?.ToArray() ?? input.PdbData), diagnostics);
        }

        private void ProcessAssembly(AssemblyDefinition assembly, ILData data)
        {
            foreach (var module in assembly.Modules)
            {
                ProcessModule(module, data);
            }
        }
        private void ProcessModule(ModuleDefinition module, ILData data)
        {
            string receiverName = data.ISerializationCallbackReceiverType.FullName;
            List<TypeDefinition> targetTypes = new();

            foreach (var type in module.GetTypes())
            {
                TypeDefinition callbackOwner = FindExistingCallbackOwner(type, receiverName);
                if (callbackOwner == null)
                {
                    targetTypes.Add(type);
                    continue;
                }

                if (type.Fields.Any(field => IsTargetField(field, data)))
                {
                    Diagnostics.LogWarning(
                        $"SerializedInterfaceField: '{type.FullName}' の変換をスキップしました。 " +
                        $"'{callbackOwner.FullName}' に既存の ISerializationCallbackReceiver 実装があります。");
                }
            }

            foreach (var type in targetTypes.OrderBy(GetLocalInheritanceDepth))
            {
                ProcessType(type, data);
            }
        }

        private TypeDefinition FindExistingCallbackOwner(TypeDefinition type, string receiverName)
        {
            for (var current = type; current != null; current = current.BaseType?.Resolve())
            {
                if (current.Interfaces.Any(entry =>
                        entry.InterfaceType.FullName == receiverName))
                {
                    return current;
                }
            }

            return null;
        }

        private int GetLocalInheritanceDepth(TypeDefinition type)
        {
            int depth = 0;
            for (var parent = GetLocalBaseType(type); parent != null; parent = GetLocalBaseType(parent))
            {
                depth++;
            }

            return depth;
        }

        private TypeDefinition GetLocalBaseType(TypeDefinition type)
        {
            TypeReference baseType = type.BaseType;

            if (baseType == null || !ReferenceEquals(baseType.Scope, type.Module))
            {
                return null;
            }

            return baseType.Resolve();
        }

        private void ProcessType(TypeDefinition type, ILData data)
        {
            List<FieldDefinition> interfaceFields = new();

            foreach (var field in type.Fields)
            {
                if (IsTargetField(field, data))
                {
                    interfaceFields.Add(field);
                }
            }

            if (interfaceFields.Count == 0)
            {
                return;
            }

            List<(FieldDefinition Original, FieldDefinition Storage)> restoreFields = new();

            for (var current = type; current != null; current = GetLocalBaseType(current))
            {
                if (current.HasGenericParameters || current.BaseType is GenericInstanceType)
                {
                    string genericTypeName = current.HasGenericParameters ? current.FullName : current.BaseType.FullName;
                    Diagnostics.LogWarning(
                        $"SerializedInterfaceField: '{type.FullName}' の変換をスキップしました。 " +
                        $"継承階層にあるジェネリック型 '{genericTypeName}' には対応していません。");
                    return;
                }
            }

            foreach (var field in interfaceFields)
            {
                FieldDefinition storage = AddInterfaceStorage(field, data);
                if (storage == null)
                {
                    continue;
                }
                field.IsNotSerialized = true;
                restoreFields.Add((field, storage));
            }

            if (restoreFields.Count == 0)
            {
                return;
            }

            MethodDefinition restoreMethod = AddRestoreMethod(type, restoreFields, data);

            if (restoreMethod.IsNewSlot)
            {
                AddSerializationCallbacks(type, data.ISerializationCallbackReceiverType, restoreMethod);
            }
        }

        private bool IsTargetField(FieldDefinition field, ILData data)
        {
            TypeReference fieldType = field.FieldType;

            if (field.IsNotSerialized ||
                field.IsStatic ||
                field.IsInitOnly ||
                field.IsLiteral)
            {
                return false;
            }

            bool hasSerializeField = field.CustomAttributes.Any(attribute =>
                attribute.AttributeType.FullName == data.SerializeFieldType.FullName);


            bool hasSerializeReference = field.CustomAttributes.Any(attribute =>
                attribute.AttributeType.FullName == data.SerializeReferenceType.FullName);

            if (hasSerializeReference)
            {
                return false;
            }

            if (fieldType is GenericInstanceType dictionary &&
                dictionary.ElementType.FullName == DictionaryTypeName)
            {
                bool hasSerializeInterfaceDictionary = field.CustomAttributes.Any(attribute =>
                    attribute.AttributeType.FullName == "SerializedInterfaceField.SerializeInterfaceDictionaryAttribute");
                return (hasSerializeInterfaceDictionary || hasSerializeField)
                    && (IsInterfaceElement(dictionary.GenericArguments[0])
                        || IsInterfaceElement(dictionary.GenericArguments[1]));
            }

            if (!hasSerializeField)
            {
                return false;
            }

            if (fieldType is ArrayType array)
            {
                return array.IsVector && !array.ElementType.IsArray && array.ElementType.Resolve()?.IsInterface == true;
            }

            if (fieldType is GenericInstanceType list &&
                list.ElementType.FullName == ListTypeName)
            {
                return IsInterfaceElement(list.GenericArguments[0]);
            }

            return fieldType.Resolve()?.IsInterface == true;
        }

        private bool IsInterfaceElement(TypeReference type)
        {
            return (type is not TypeSpecification || type is GenericInstanceType)
                && type.Resolve()?.IsInterface == true;
        }

        private class AssemblyResolver : BaseAssemblyResolver
        {
            private readonly Dictionary<string, AssemblyDefinition> _cachedAssemblies = new();

            protected override AssemblyDefinition SearchDirectory(AssemblyNameReference name, IEnumerable<string> directories, ReaderParameters parameters)
            {
                if (_cachedAssemblies.TryGetValue(name.Name, out var cached))
                {
                    return cached;
                }

                var resolved = base.SearchDirectory(name, directories, parameters);

                if (resolved != null)
                {
                    _cachedAssemblies[name.Name] = resolved;
                }

                return resolved;
            }
        }

        public class Diagnostics
        {
            [ThreadStatic] private static List<DiagnosticMessage> _messages;

            public static void LogWarning(string message)
            {
                _messages ??= new();
                _messages.Add(new DiagnosticMessage()
                {
                    DiagnosticType = DiagnosticType.Warning,
                    MessageData = message
                });
            }

            public static void LogError(string message)
            {
                _messages ??= new();
                _messages.Add(new DiagnosticMessage()
                {
                    DiagnosticType = DiagnosticType.Error,
                    MessageData = message
                });
            }

            public static DiagnosticMessage[] Flush()
            {
                _messages ??= new();
                var res = _messages.ToArray();
                _messages.Clear();
                return res;
            }
        }
    }
}
