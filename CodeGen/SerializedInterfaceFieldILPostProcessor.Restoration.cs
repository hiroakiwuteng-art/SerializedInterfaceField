using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace SerializedInterfaceFieldILPostProcessor.CodeGen
{
    public partial class SerializedInterfaceFieldILPostProcessor
    {
        private MethodDefinition AddRestoreMethod(
            TypeDefinition type, List<(FieldDefinition Original, FieldDefinition Storage)> restoreFields, ILData data)
        {
            const string methodName = "<SerializedInterfaceField>_RestoreDeclaredFields";

            ModuleDefinition module = type.Module;

            MethodDefinition baseRestore = null;

            for (var parent = GetLocalBaseType(type); parent != null; parent = GetLocalBaseType(parent))
            {
                baseRestore = parent.Methods.FirstOrDefault(method => method.Name == methodName);

                if (baseRestore != null)
                {
                    break;
                }
            }

            var flags = MethodAttributes.Family | MethodAttributes.Virtual | MethodAttributes.HideBySig;

            if (baseRestore == null)
            {
                flags |= MethodAttributes.NewSlot;
            }


            MethodDefinition method = new MethodDefinition(methodName, flags, module.TypeSystem.Void);

            type.Methods.Add(method);

            ILProcessor il = method.Body.GetILProcessor();

            if (baseRestore != null)
            {
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Call, baseRestore);
            }

            foreach (var (original, storage) in restoreFields)
            {
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldfld, storage);

                if (original.FieldType is ArrayType array)
                {
                    var restoreArray = new GenericInstanceMethod(module.ImportReference(data.RestoreArrayMethod));

                    restoreArray.GenericArguments.Add(module.ImportReference(array.ElementType));

                    il.Emit(OpCodes.Call, restoreArray);
                }
                else if (original.FieldType is GenericInstanceType list &&
                         list.ElementType.FullName == ListTypeName)
                {
                    var restore = new GenericInstanceMethod(
                        module.ImportReference(data.RestoreListMethod));
                    restore.GenericArguments.Add(module.ImportReference(list.GenericArguments[0]));
                    il.Emit(OpCodes.Call, restore);
                }
                else if (original.FieldType is GenericInstanceType dictionary &&
                         dictionary.ElementType.FullName == DictionaryTypeName)
                {
                    TypeReference keyType = dictionary.GenericArguments[0];
                    bool hasInterfaceKey = IsInterfaceElement(keyType);
                    var restore = new GenericInstanceMethod(
                        module.ImportReference(hasInterfaceKey
                            ? data.RestoreDictionaryWithInterfaceKeysMethod
                            : data.RestoreDictionaryMethod));
                    restore.GenericArguments.Add(module.ImportReference(keyType));
                    restore.GenericArguments.Add(module.ImportReference(dictionary.GenericArguments[1]));
                    if (hasInterfaceKey)
                    {
                        var storageDictionary = (GenericInstanceType)storage.FieldType;
                        restore.GenericArguments.Add(storageDictionary.GenericArguments[1]);
                    }
                    il.Emit(OpCodes.Call, restore);
                }
                else
                {
                    il.Emit(OpCodes.Isinst, module.ImportReference(original.FieldType));
                }

                il.Emit(OpCodes.Stfld, original);
            }

            il.Emit(OpCodes.Ret);
            return method;
        }
        private void AddSerializationCallbacks(
            TypeDefinition type,
            TypeDefinition receiver,
            MethodDefinition restore)
        {
            ModuleDefinition module = type.Module;
            type.Interfaces.Add(new InterfaceImplementation(module.ImportReference(receiver)));

            MethodDefinition before = AddCallback("OnBeforeSerialize");
            before.Body.GetILProcessor().Emit(OpCodes.Ret);

            MethodDefinition after = AddCallback("OnAfterDeserialize");
            ILProcessor il = after.Body.GetILProcessor();


            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Callvirt, restore);
            il.Emit(OpCodes.Ret);

            MethodDefinition AddCallback(string name)
            {
                MethodDefinition contract = receiver.Methods.Single(method => method.Name == name);

                var callback = new MethodDefinition(
                    $"<SerializedInterfaceField>_{name}",
                    MethodAttributes.Private |
                    MethodAttributes.Final |
                    MethodAttributes.Virtual |
                    MethodAttributes.HideBySig |
                    MethodAttributes.NewSlot,
                    module.TypeSystem.Void);

                callback.Overrides.Add(module.ImportReference(contract));
                type.Methods.Add(callback);
                return callback;
            }
        }
    }
}
