using System.Linq;
using Mono.Cecil;
using Unity.CompilationPipeline.Common.ILPostProcessing;

namespace SerializedInterfaceFieldILPostProcessor.CodeGen
{
    public partial class SerializedInterfaceFieldILPostProcessor
    {
        private class AttributeManager
        {
            public static ILData GetData(ICompiledAssembly compiledAssembly)
            {
                string coreModulePath = compiledAssembly.References.First(path => IsAssemblyFile(path, CoreModuleFileName));
                string runtimePath = compiledAssembly.References.First(path => IsAssemblyFile(path, RuntimeFileName));

                ReaderParameters referenceReaderParameters = new() { InMemory = true };
                AssemblyDefinition coreModuleAssembly = AssemblyDefinition.ReadAssembly(coreModulePath, referenceReaderParameters);

                AssemblyDefinition serializedInterfaceFieldRuntimeAssembly = AssemblyDefinition.ReadAssembly(runtimePath, referenceReaderParameters);

                TypeDefinition unityObjectType = coreModuleAssembly.MainModule.GetType("UnityEngine.Object");

                TypeDefinition serializeFieldType = coreModuleAssembly.MainModule.GetType("UnityEngine.SerializeField");

                TypeDefinition serializeReferenceType = coreModuleAssembly.MainModule.GetType("UnityEngine.SerializeReference");

                TypeDefinition callbackReceiverType = coreModuleAssembly.MainModule.GetType("UnityEngine.ISerializationCallbackReceiver");

                TypeDefinition serializedInterfaceFieldType = serializedInterfaceFieldRuntimeAssembly.MainModule.GetType("SerializedInterfaceField.SerializedInterfaceFieldAttribute");

                MethodDefinition serializeFieldConstructor = serializeFieldType.Methods.Single(method => method.IsConstructor && !method.IsStatic && !method.HasParameters);

                MethodDefinition serializedInterfaceFieldConstructor =
                    serializedInterfaceFieldType.Methods.Single(method =>
                        method.IsConstructor &&
                        !method.IsStatic &&
                        method.Parameters.Count == 2 &&
                        method.Parameters[0].ParameterType.MetadataType == MetadataType.String &&
                        method.Parameters[1].ParameterType.MetadataType == MetadataType.Boolean);

                TypeDefinition collectionRestoreType = serializedInterfaceFieldRuntimeAssembly.MainModule.GetType("SerializedInterfaceField.CollectionRestore");

                MethodDefinition restoreArrayMethod = collectionRestoreType.Methods.Single(method =>
                    method.Name == "RestoreArray" &&
                    method.IsStatic &&
                    method.GenericParameters.Count == 1 &&
                    method.Parameters.Count == 1);

                MethodDefinition restoreListMethod = collectionRestoreType.Methods.Single(method =>
                    method.Name == "RestoreList" &&
                    method.IsStatic &&
                    method.GenericParameters.Count == 1 &&
                    method.Parameters.Count == 1);

                MethodDefinition restoreDictionaryMethod = collectionRestoreType.Methods.Single(method =>
                    method.Name == "RestoreDictionary" &&
                    method.IsStatic &&
                    method.GenericParameters.Count == 2 &&
                    method.Parameters.Count == 1);

                MethodDefinition restoreDictionaryWithInterfaceKeysMethod = collectionRestoreType.Methods.Single(method =>
                    method.Name == "RestoreDictionaryWithInterfaceKeys" &&
                    method.IsStatic &&
                    method.GenericParameters.Count == 3 &&
                    method.Parameters.Count == 1);

                return new ILData(
                    unityObjectType,
                    serializeFieldType,
                    serializeReferenceType,
                    callbackReceiverType,
                    serializeFieldConstructor,
                    serializedInterfaceFieldConstructor,
                    restoreArrayMethod,
                    restoreListMethod,
                    restoreDictionaryMethod,
                    restoreDictionaryWithInterfaceKeysMethod);
            }

            public static void AddAttribute(FieldDefinition field, MethodReference constructor, params CustomAttributeArgument[] arguments)
            {
                MethodReference constructorReference = field.Module.ImportReference(constructor);
                CustomAttribute attribute = new CustomAttribute(constructorReference);

                foreach (CustomAttributeArgument argument in arguments)
                {
                    attribute.ConstructorArguments.Add(argument);
                }

                field.CustomAttributes.Add(attribute);
            }
        }

        private class ILData
        {
            public TypeDefinition UnityObjectType { get; }
            public TypeDefinition SerializeFieldType { get; }
            public TypeDefinition SerializeReferenceType { get; }
            public TypeDefinition ISerializationCallbackReceiverType { get; }
            public MethodReference SerializeFieldConstructor { get; }
            public MethodReference SerializedInterfaceFieldConstructor { get; }
            public MethodReference RestoreArrayMethod { get; }
            public MethodReference RestoreListMethod { get; }
            public MethodReference RestoreDictionaryMethod { get; }
            public MethodReference RestoreDictionaryWithInterfaceKeysMethod { get; }

            public ILData(
                TypeDefinition unityObjectType,
                TypeDefinition serializeFieldType,
                TypeDefinition serializeReferenceType,
                TypeDefinition callbackReceiverType,
                MethodDefinition serializeFieldConstructor,
                MethodReference serializedInterfaceFieldConstructor,
                MethodReference restoreArrayMethod,
                MethodReference restoreListMethod,
                MethodReference restoreDictionaryMethod,
                MethodReference restoreDictionaryWithInterfaceKeysMethod
            )
            {
                UnityObjectType = unityObjectType;
                SerializeFieldType = serializeFieldType;
                SerializeReferenceType = serializeReferenceType;
                ISerializationCallbackReceiverType = callbackReceiverType;
                SerializeFieldConstructor = serializeFieldConstructor;
                SerializedInterfaceFieldConstructor = serializedInterfaceFieldConstructor;
                RestoreArrayMethod = restoreArrayMethod;
                RestoreListMethod = restoreListMethod;
                RestoreDictionaryMethod = restoreDictionaryMethod;
                RestoreDictionaryWithInterfaceKeysMethod = restoreDictionaryWithInterfaceKeysMethod;
            }
        }
    }
}
