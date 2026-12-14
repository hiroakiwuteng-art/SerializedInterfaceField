using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SerializedInterfaceField.Editor
{
    [CustomPropertyDrawer(typeof(SerializedInterfaceFieldAttribute))]
    public class SerializedInterfaceFieldEditor : PropertyDrawer
    {
        public override VisualElement CreatePropertyGUI(SerializedProperty property)
        {
            var marker = (SerializedInterfaceFieldAttribute)attribute;
            string label = ObjectNames.NicifyVariableName(marker.InspectorName);

            var originalField = fieldInfo?.DeclaringType?.GetField(
                marker.InspectorName,
                BindingFlags.Instance | BindingFlags.Public |
                BindingFlags.NonPublic | BindingFlags.DeclaredOnly);

            if (originalField == null)
                return new PropertyField(property, label);

            Type declaredType = originalField.FieldType;
            Type genericDefinition = declaredType.IsGenericType
                ? declaredType.GetGenericTypeDefinition()
                : null;

            if (genericDefinition == typeof(Dictionary<,>) && property.isArray)
            {
                var display = fieldInfo.GetCustomAttribute<DictionaryDisplayAttribute>();
                return CreateDictionary(property, label, declaredType, display);
            }

            // 配列とリストの見出し、追加・削除、並べ替えは Unity に任せる。
            if (property.propertyType != SerializedPropertyType.ObjectReference)
                return new PropertyField(property, label);

            if (declaredType.IsArray)
            {
                return CreateTypedObjectField(
                    property, property.displayName, declaredType.GetElementType());
            }

            if (genericDefinition == typeof(List<>))
            {
                return CreateTypedObjectField(
                    property, property.displayName, declaredType.GetGenericArguments()[0]);
            }

            return CreateTypedObjectField(property, label, declaredType);
        }

        private static VisualElement CreateTypedObjectField(
            SerializedProperty property, string label, Type requiredType)
        {
            var field = new ObjectField(label)
            {
                objectType = requiredType,
                bindingPath = property.propertyPath,
                tooltip = property.tooltip,
                allowSceneObjects = true
            };

            // 編集対象にアセットが含まれる場合は、シーン参照を受け付けない。
            foreach (Object target in property.serializedObject.targetObjects)
            {
                if (EditorUtility.IsPersistent(target))
                {
                    field.allowSceneObjects = false;
                    break;
                }
            }

            if (!string.IsNullOrEmpty(label))
                field.AddToClassList(BaseField<Object>.alignedFieldUssClassName);

            var container = new VisualElement();
            container.Add(field);

            container.RegisterCallback<ChangeEvent<Object>>(evt =>
            {
                if (evt.target != field ||
                    evt.newValue == null ||
                    requiredType.IsInstanceOfType(evt.newValue))
                {
                    return;
                }

                field.SetValueWithoutNotify(evt.previousValue);
                evt.StopImmediatePropagation();
            }, TrickleDown.TrickleDown);

            return container;
        }

        private static VisualElement CreateDictionary(
            SerializedProperty property,
            string label,
            Type declaredType,
            DictionaryDisplayAttribute display)
        {
            var serializedObject = property.serializedObject;
            string path = property.propertyPath;

            var foldout = new Foldout
            {
                text = label,
                tooltip = property.tooltip,
                value = property.isExpanded
            };

            foldout.RegisterValueChangedCallback(evt =>
            {
                if (evt.target != foldout)
                    return;

                using var dictionary = serializedObject.FindProperty(path);
                if (dictionary != null)
                    dictionary.isExpanded = evt.newValue;
            });

            if (serializedObject.isEditingMultipleObjects)
            {
                foldout.Add(new HelpBox(
                    "Select a single object to edit this dictionary.",
                    HelpBoxMessageType.Info));
                return foldout;
            }

            Type[] types = declaredType.GetGenericArguments();
            string keyLabel = string.IsNullOrEmpty(display?.keyLabel)
                ? "Key"
                : display.keyLabel;
            string valueLabel = string.IsNullOrEmpty(display?.valueLabel)
                ? "Value"
                : display.valueLabel;
            float keyWidth = Mathf.Clamp(display?.keyColumnFraction ?? 0.5f, 0.2f, 0.8f);

            var summary = new Label { pickingMode = PickingMode.Ignore };
            summary.style.position = Position.Absolute;
            summary.style.top = 2;
            summary.style.right = 4;
            summary.style.opacity = 0.7f;
            if (foldout.Q<Toggle>() is Toggle toggle)
                toggle.style.paddingRight = 130;
            foldout.hierarchy.Add(summary);

            bool dark = EditorGUIUtility.isProSkin;
            Color border = dark ? new Color32(35, 35, 35, 255) : new Color32(146, 146, 146, 255);
            Color headerBackground = dark ? new Color32(65, 65, 65, 255) : new Color32(199, 199, 199, 255);
            Color alternateBackground = dark ? new Color32(60, 60, 60, 255) : new Color32(211, 211, 211, 255);
            Color selectedBackground = dark ? new Color32(51, 71, 91, 255) : new Color32(176, 205, 232, 255);
            Texture warningIcon = EditorGUIUtility.IconContent("console.warnicon.sml").image;

            var table = new VisualElement();
            table.style.borderTopWidth = table.style.borderRightWidth =
                table.style.borderBottomWidth = table.style.borderLeftWidth = 1;
            table.style.borderTopColor = table.style.borderRightColor =
                table.style.borderBottomColor = table.style.borderLeftColor = border;
            table.style.borderTopLeftRadius = table.style.borderTopRightRadius =
                table.style.borderBottomLeftRadius = table.style.borderBottomRightRadius = 4;
            table.style.overflow = Overflow.Hidden;
            foldout.Add(table);

            var header = new VisualElement();
            header.style.flexDirection = FlexDirection.Row;
            header.style.minHeight = 22;
            header.style.backgroundColor = headerBackground;
            header.style.borderBottomWidth = 1;
            header.style.borderBottomColor = border;

            var keyHeading = new Label(keyLabel);
            keyHeading.style.marginLeft = 0;

            var valueHeading = new Label(valueLabel);
            valueHeading.style.marginLeft = 0;

            AddColumns(header, keyHeading, valueHeading);
            table.Add(header);

            var rows = new VisualElement();
            table.Add(rows);

            var footer = new VisualElement();
            footer.style.flexDirection = FlexDirection.Row;
            footer.style.justifyContent = Justify.FlexEnd;
            footer.style.marginTop = 2;
            foldout.Add(footer);

            var add = new Button { text = "+", tooltip = "Add entry" };
            var remove = new Button
            {
                text = "−",
                tooltip = "Remove selected entry"
            };
            add.style.minWidth = remove.style.minWidth = 27;
            footer.Add(add);
            footer.Add(remove);

            int displayedCount = -1;
            int selectedIndex = -1;
            var rowWarnings = new List<Image>();

            void AddColumns(VisualElement row, VisualElement key, VisualElement value)
            {
                var keyColumn = new VisualElement();
                keyColumn.style.width = Length.Percent(keyWidth * 100f);
                keyColumn.style.flexShrink = 0;
                keyColumn.style.paddingLeft = 24;
                keyColumn.style.paddingRight = 5;
                keyColumn.style.justifyContent = Justify.Center;
                keyColumn.style.borderRightWidth = 1;
                keyColumn.style.borderRightColor = border;
                keyColumn.Add(key);

                var valueColumn = new VisualElement();
                valueColumn.style.flexGrow = 1;
                valueColumn.style.minWidth = 0;
                valueColumn.style.paddingLeft = valueColumn.style.paddingRight = 5;
                valueColumn.style.justifyContent = Justify.Center;
                valueColumn.Add(value);

                row.Add(keyColumn);
                row.Add(valueColumn);
            }

            void SelectRow(int index)
            {
                int previous = selectedIndex;
                selectedIndex = index >= 0 && index < rows.childCount ? index : -1;

                if (previous >= 0 && previous < rows.childCount)
                {
                    rows[previous].style.backgroundColor = previous % 2 == 0
                        ? new StyleColor(StyleKeyword.Null)
                        : new StyleColor(alternateBackground);
                }

                if (selectedIndex >= 0)
                    rows[selectedIndex].style.backgroundColor = selectedBackground;

                remove.SetEnabled(selectedIndex >= 0);
            }

            void Refresh(SerializedProperty dictionary)
            {
                if (dictionary.arraySize != displayedCount)
                {
                    rows.Unbind();
                    rows.Clear();
                    rowWarnings.Clear();
                    displayedCount = dictionary.arraySize;

                    for (int i = 0; i < displayedCount; i++)
                    {
                        int index = i;
                        using var entry = dictionary.GetArrayElementAtIndex(index);
                        using var key = entry.FindPropertyRelative("key");
                        using var value = entry.FindPropertyRelative("value");

                        var row = new VisualElement();
                        row.style.flexDirection = FlexDirection.Row;
                        row.style.minHeight = 25;
                        row.style.paddingTop = row.style.paddingBottom = 2;
                        if (index % 2 != 0)
                            row.style.backgroundColor = alternateBackground;

                        AddColumns(row, CreateDictionaryCell(key, types[0]),
                            CreateDictionaryCell(value, types[1]));

                        var warning = new Image { image = warningIcon };
                        warning.style.position = Position.Absolute;
                        warning.style.width = warning.style.height = 14;
                        warning.style.left = 5;
                        warning.style.top = 5;
                        row.Add(warning);
                        rowWarnings.Add(warning);

                        row.RegisterCallback<PointerDownEvent>(evt =>
                        {
                            if (evt.button == 0)
                                SelectRow(index);
                        }, TrickleDown.TrickleDown);
                        row.RegisterCallback<FocusInEvent>(_ => SelectRow(index));

                        rows.Add(row);
                    }

                    SelectRow(selectedIndex);

                    // 初回は Unity が自動でバインドする。
                    // Inspector 表示後に作り直した行は、ここでバインドする。
                    if (rows.panel != null)
                        rows.Bind(serializedObject);
                }

                var ignored = dictionary.GetDictionaryIgnoredEntries();
                var duplicates = new HashSet<int>(ignored.duplicateEntryIndices ?? Array.Empty<int>());
                var nullKeys = new HashSet<int>(ignored.nullKeyEntryIndices ?? Array.Empty<int>());
                for (int i = 0; i < rowWarnings.Count; i++)
                {
                    bool duplicate = duplicates.Contains(i);
                    bool nullKey = nullKeys.Contains(i);
                    rowWarnings[i].style.display = duplicate || nullKey
                        ? DisplayStyle.Flex
                        : DisplayStyle.None;
                    rowWarnings[i].tooltip = nullKey
                        ? "Null key. This entry is ignored."
                        : "Duplicate key. This entry is ignored.";
                }

                string entries = displayedCount == 1 ? "1 item" : $"{displayedCount} items";
                duplicates.UnionWith(nullKeys);
                summary.text = duplicates.Count == 0 ? entries : $"{entries}, {duplicates.Count} ignored";
            }

            void AddRow()
            {
                serializedObject.UpdateIfRequiredOrScript();
                using var dictionary = serializedObject.FindProperty(path);
                if (dictionary == null)
                    return;

                int index = dictionary.arraySize;
                dictionary.InsertArrayElementAtIndex(index);

                using (var entry = dictionary.GetArrayElementAtIndex(index))
                using (var key = entry.FindPropertyRelative("key"))
                using (var value = entry.FindPropertyRelative("value"))
                {
                    // Unity が挿入時に参照をコピーする場合でも、新しい参照欄は空にする。
                    if (key.propertyType == SerializedPropertyType.ObjectReference)
                        key.objectReferenceValue = null;

                    if (value.propertyType == SerializedPropertyType.ObjectReference)
                        value.objectReferenceValue = null;
                }

                serializedObject.ApplyModifiedProperties();
                Refresh(dictionary);
                SelectRow(index);
            }

            void RemoveRow(int index)
            {
                serializedObject.UpdateIfRequiredOrScript();
                using var dictionary = serializedObject.FindProperty(path);
                if (dictionary == null || index < 0 || index >= dictionary.arraySize)
                    return;

                dictionary.DeleteArrayElementAtIndex(index);
                serializedObject.ApplyModifiedProperties();
                Refresh(dictionary);
                SelectRow(Math.Min(index, dictionary.arraySize - 1));
            }

            add.clicked += AddRow;
            remove.clicked += () => RemoveRow(selectedIndex);
            Refresh(property);
            foldout.TrackPropertyValue(property, Refresh);
            return foldout;
        }

        private static VisualElement CreateDictionaryCell(
            SerializedProperty property, Type declaredType)
        {
            if (declaredType.IsInterface &&
                property.propertyType == SerializedPropertyType.ObjectReference)
            {
                return CreateTypedObjectField(property, string.Empty, declaredType);
            }

            return new PropertyField(property, string.Empty);
        }
    }
}
