using Ecliptic.UI;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(StoryDefinition)), CanEditMultipleObjects]
internal sealed class StoryDefinitionEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        EditorGUILayout.PropertyField(serializedObject.FindProperty("inDevelopment"), new GUIContent("В разработке"));
        DrawPropertiesExcluding(serializedObject, "inDevelopment");
        serializedObject.ApplyModifiedProperties();
    }
}
