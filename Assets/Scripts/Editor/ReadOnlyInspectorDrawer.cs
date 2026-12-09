#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// PropertyDrawer personalizado que deshabilita la edición en el Inspector para campos con <see cref="ReadOnlyInspectorAttribute"/>.
/// </summary>
[CustomPropertyDrawer(typeof(ReadOnlyInspectorAttribute))]
public sealed class ReadOnlyInspectorDrawer : PropertyDrawer
{
    /// <summary>
    /// Dibuja la propiedad en el Inspector con la interfaz deshabilitada para evitar edición manual.
    /// </summary>
    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        bool previousGuiEnabled = GUI.enabled;
        GUI.enabled = false;
        EditorGUI.PropertyField(position, property, label, true);
        GUI.enabled = previousGuiEnabled;
    }

    /// <summary>
    /// Calcula la altura necesaria en el Inspector para la propiedad decorada.
    /// </summary>
    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        return EditorGUI.GetPropertyHeight(property, label, true);
    }
}
#endif
