using System;
using System.Linq;
using Mono.Cecil;

namespace SerializedInterfaceFieldILPostProcessor.CodeGen
{
    public partial class SerializedInterfaceFieldILPostProcessor
    {
        private FieldDefinition AddInterfaceStorage(FieldDefinition field, ILData data)
        {
            ModuleDefinition module = field.Module;
            TypeDefinition declaringType = field.DeclaringType;

            string declaringTypeId = module.Assembly.Name.Name + ":" + declaringType.FullName;

            string encodedTypeId = Convert.ToBase64String(
                System.Text.Encoding.UTF8.GetBytes(declaringTypeId))
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');

            string GetStorageName(string fieldName) => $"<SerializedInterfaceField>_{encodedTypeId}_{fieldName}";

            string storageName = GetStorageName(field.Name);

            if (declaringType.Fields.Any(candidate => candidate.Name == storageName))
            {
                Diagnostics.LogError(
                    $"SerializedInterfaceField: '{declaringType.FullName}.{field.Name}' の保存用フィールドを追加できません。 " +
                    $"生成名 '{storageName}' は既に使われています。アセンブリ '{module.Assembly.Name.Name}' の変換を中止します。");
                return null;
            }

            TypeReference storageType = module.ImportReference(data.UnityObjectType);

            if (field.FieldType is ArrayType)
            {
                storageType = new ArrayType(storageType);
            }
            else if (field.FieldType is GenericInstanceType generic)
            {
                if (generic.ElementType.FullName == ListTypeName)
                {
                    var listType = new GenericInstanceType(
                        module.ImportReference(generic.ElementType));
                    listType.GenericArguments.Add(storageType); // UnityEngine.Object
                    storageType = listType;
                }
                else if (generic.ElementType.FullName == DictionaryTypeName)
                {
                    TypeReference keyType = generic.GenericArguments[0];
                    string reason = IsInterfaceElement(keyType) ? null : GetUnsupportedDictionaryKeyReason(keyType);
                    if (reason != null)
                    {
                        Diagnostics.LogWarning(
                            $"SerializedInterfaceField: '{declaringType.FullName}.{field.Name}' の変換をスキップしました。 " +
                            $"辞書のキー型 '{keyType.FullName}' は Unity の辞書に保存できません。{reason}");
                        return null;
                    }

                    var dictionaryType = new GenericInstanceType(
                        module.ImportReference(generic.ElementType));
                    foreach (var argument in generic.GenericArguments)
                    {
                        dictionaryType.GenericArguments.Add(IsInterfaceElement(argument)
                            ? storageType
                            : module.ImportReference(argument));
                    }
                    storageType = dictionaryType;
                }
            }

            FieldDefinition storage = new(storageName, FieldAttributes.Private, storageType);

            int originalIndex = declaringType.Fields.IndexOf(field);
            declaringType.Fields.Insert(originalIndex + 1, storage);

            AttributeManager.AddAttribute(storage, data.SerializeFieldConstructor);

            var inspectorName = new CustomAttributeArgument(
                module.TypeSystem.String, field.Name);

            // 単体・配列・リスト・辞書のフィールド本体に付ける。
            AttributeManager.AddAttribute(
                storage,
                data.SerializedInterfaceFieldConstructor,
                inspectorName,
                new CustomAttributeArgument(module.TypeSystem.Boolean, true));

            bool isArrayOrList = field.FieldType is ArrayType ||
                (field.FieldType is GenericInstanceType collection &&
                 collection.ElementType.FullName == ListTypeName);

            if (isArrayOrList)
            {
                // 配列とリストだけ、要素にも Drawer を適用する。
                AttributeManager.AddAttribute(
                    storage,
                    data.SerializedInterfaceFieldConstructor,
                    inspectorName,
                    new CustomAttributeArgument(module.TypeSystem.Boolean, false));
            }

            CopyInspectorAttributes(field, storage);

            foreach (var attribute in field.CustomAttributes)
            {
                if (attribute.AttributeType.FullName != "UnityEngine.Serialization.FormerlySerializedAsAttribute")
                {
                    continue;
                }

                string oldFieldName = (string)attribute.ConstructorArguments[0].Value;
                string oldStorageName = GetStorageName(oldFieldName);

                AttributeManager.AddAttribute(
                    storage,
                    attribute.Constructor,
                    new CustomAttributeArgument(module.TypeSystem.String, oldStorageName)
                );
            }

            return storage;
        }

        private static string GetUnsupportedDictionaryKeyReason(TypeReference keyType)
        {
            if (keyType.MetadataType == MetadataType.String)
            {
                return null;
            }

            if (keyType is TypeSpecification && keyType is not GenericInstanceType)
            {
                return "配列やポインターはキーに使用できません。";
            }

            TypeDefinition definition = keyType.Resolve();
            if (definition == null)
            {
                return "型の定義を取得できません。";
            }

            if (definition.IsEnum)
            {
                var underlyingType = definition.Fields.FirstOrDefault(field => field.Name == "value__")?.FieldType;
                return underlyingType?.MetadataType is MetadataType.Int64 or MetadataType.UInt64
                    ? "64ビットの列挙型はキーに使用できません。"
                    : null;
            }

            bool isEnumerable = false;
            for (TypeDefinition current = definition; current != null; current = current.BaseType?.Resolve())
            {
                if (current.FullName == "UnityEngine.Object")
                {
                    return null;
                }

                isEnumerable |= current.Interfaces.Any(entry => IsEnumerableInterface(entry.InterfaceType));
            }

            if (definition.IsAbstract)
            {
                return "UnityEngine.Object を継承しない抽象型はキーに使用できません。";
            }

            return isEnumerable ? "IEnumerable を実装する型はキーに使用できません。" : null;
        }

        private static bool IsEnumerableInterface(TypeReference interfaceType)
        {
            string name = interfaceType.GetElementType().FullName;
            return name == "System.Collections.IEnumerable"
                || name == "System.Collections.Generic.IEnumerable`1"
                || interfaceType.Resolve()?.Interfaces.Any(entry => IsEnumerableInterface(entry.InterfaceType)) == true;
        }

        private void CopyInspectorAttributes(FieldDefinition original, FieldDefinition storage)
        {
            foreach (var attribute in original.CustomAttributes)
            {
                switch (attribute.AttributeType.FullName)
                {
                    case "UnityEngine.HideInInspector":
                    case "UnityEngine.TooltipAttribute":
                    case "UnityEngine.HeaderAttribute":
                    case "UnityEngine.SpaceAttribute":
                    case "UnityEngine.NonReorderableAttribute" when storage.FieldType is ArrayType:
                    case "UnityEngine.NonReorderableAttribute" when storage.FieldType is GenericInstanceType list &&
                        list.ElementType.FullName == ListTypeName:
                    case "UnityEngine.DictionaryDisplayAttribute" when storage.FieldType is GenericInstanceType dictionary &&
                        dictionary.ElementType.FullName == DictionaryTypeName:
                        break;
                    default:
                        continue;
                }

                var copy = new CustomAttribute(
                    storage.Module.ImportReference(attribute.Constructor));

                foreach (var argument in attribute.ConstructorArguments)
                {
                    copy.ConstructorArguments.Add(argument);
                }

                foreach (var property in attribute.Properties)
                {
                    copy.Properties.Add(property);
                }

                foreach (var namedField in attribute.Fields)
                {
                    copy.Fields.Add(namedField);
                }

                storage.CustomAttributes.Add(copy);
            }
        }
    }
}
