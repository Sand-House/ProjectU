using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ProjectU.Editor
{
    [CustomPropertyDrawer(typeof(ActionBase), true)]
    [CustomPropertyDrawer(typeof(AttackBase), true)]
    public sealed class ActionPropertyDrawer : PropertyDrawer
    {
        private static readonly float RowHeight = EditorGUIUtility.singleLineHeight;
        private static readonly float Spacing = EditorGUIUtility.standardVerticalSpacing;
        private static readonly GUIContent[] AttackAlertModes =
        {
            new GUIContent("Use Default"), new GUIContent("Show"), new GUIContent("Hide")
        };

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            float height = RowHeight;
            if (property.isExpanded && property.managedReferenceValue != null)
            {
                foreach (SerializedProperty field in Fields(property))
                    height += field.name == "attackAlertStages" && property.managedReferenceValue is EnemyAttackAction attack
                        ? (Spacing + RowHeight) * (1 + attack.AttackAlertStageCount)
                        : Spacing + EditorGUI.GetPropertyHeight(field, true);
            }
            return height;
        }

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            EditorGUI.BeginProperty(position, label, property);
            var row = new Rect(position.x, position.y, position.width, RowHeight);
            Type current = property.managedReferenceValue?.GetType();
            float labelWidth = Mathf.Min(EditorGUIUtility.labelWidth, row.width * 0.5f);
            var labelRect = new Rect(row.x, row.y, labelWidth, row.height);
            if (current != null) property.isExpanded = EditorGUI.Foldout(labelRect, property.isExpanded, label, true);
            else EditorGUI.LabelField(labelRect, label);

            var picker = new Rect(row.x + labelWidth, row.y, row.width - labelWidth, row.height);
            using (new EditorGUI.DisabledScope(Application.isPlaying))
            {
                if (EditorGUI.DropdownButton(picker, new GUIContent(current == null ? "None" : current.Name), FocusType.Keyboard))
                    ChooseType(picker, property, current);
            }

            if (property.isExpanded && current != null)
            {
                EditorGUI.indentLevel++;
                foreach (SerializedProperty field in Fields(property))
                {
                    row.y += row.height + Spacing;
                    if (field.name == "attackAlertStages" && property.managedReferenceValue is EnemyAttackAction attack)
                    {
                        row.height = RowHeight;
                        DrawAttackAlertStages(ref row, field, attack);
                    }
                    else
                    {
                        row.height = EditorGUI.GetPropertyHeight(field, true);
                        EditorGUI.PropertyField(row, field, true);
                    }
                }
                EditorGUI.indentLevel--;
            }
            EditorGUI.EndProperty();
        }

        private static void DrawAttackAlertStages(ref Rect row, SerializedProperty stages, EnemyAttackAction attack)
        {
            EditorGUI.LabelField(row, "Attack Alert Stages");
            EditorGUI.indentLevel++;
            for (int index = 0; index < attack.AttackAlertStageCount; index++)
            {
                row.y += RowHeight + Spacing;
                var label = new GUIContent(attack.GetAttackAlertStageName(index));
                int savedCount = stages.arraySize;
                SerializedProperty stage = index < savedCount ? stages.GetArrayElementAtIndex(index) : null;
                if (stage != null) label = EditorGUI.BeginProperty(row, label, stage);
                EditorGUI.BeginChangeCheck();
                int mode = EditorGUI.Popup(row, label, stage?.enumValueIndex ?? 0, AttackAlertModes);
                bool changed = EditorGUI.EndChangeCheck();
                if (stage != null) EditorGUI.EndProperty();
                if (!changed) continue;

                if (index >= savedCount)
                {
                    stages.arraySize = index + 1;
                    for (int added = savedCount; added < index; added++)
                        stages.GetArrayElementAtIndex(added).enumValueIndex = (int)AttackAlertStageMode.UseDefault;
                }
                stages.GetArrayElementAtIndex(index).enumValueIndex = mode;
            }
            EditorGUI.indentLevel--;
        }

        private static void ChooseType(Rect position, SerializedProperty property, Type current)
        {
            string fieldType = property.managedReferenceFieldTypename;
            int separator = fieldType.IndexOf(' ');
            if (separator < 0) return;
            Type baseType = Type.GetType(fieldType.Substring(separator + 1) + ", " + fieldType.Substring(0, separator));
            if (baseType == null) return;

            SerializedObject host = property.serializedObject;
            string path = property.propertyPath;
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("None"), current == null, () => Assign(host, path, null));
            var types = TypeCache.GetTypesDerivedFrom(baseType).Append(baseType)
                .Where(type => !type.IsAbstract && !type.ContainsGenericParameters &&
                    type.IsDefined(typeof(SerializableAttribute), false) && type.GetConstructor(Type.EmptyTypes) != null)
                .OrderBy(type => type.Name, StringComparer.Ordinal);
            foreach (Type type in types)
                menu.AddItem(new GUIContent(type.Name), type == current, () => Assign(host, path, type));
            menu.DropDown(position);
        }

        private static void Assign(SerializedObject host, string path, Type type)
        {
            host.Update();
            SerializedProperty action = host.FindProperty(path);
            if (action == null || action.managedReferenceValue?.GetType() == type) return;
            action.managedReferenceValue = type == null ? null : Activator.CreateInstance(type);
            action.isExpanded = type != null;
            host.ApplyModifiedProperties();
        }

        private static IEnumerable<SerializedProperty> Fields(SerializedProperty property)
        {
            bool combo = property.managedReferenceValue is EnemyComboMeleeAttack;
            SerializedProperty field = property.Copy();
            SerializedProperty end = field.GetEndProperty();
            if (!field.NextVisible(true)) yield break;
            do
            {
                if (SerializedProperty.EqualContents(field, end)) yield break;
                if (!combo || field.name != "attack") yield return field.Copy();
            }
            while (field.NextVisible(false));
        }
    }
}
