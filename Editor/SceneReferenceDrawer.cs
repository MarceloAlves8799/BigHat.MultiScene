using UnityEditor;
using UnityEngine;

namespace BigHat.MultiScene
{
    [CustomPropertyDrawer(typeof(SceneReference))]
    internal sealed class SceneReferenceDrawer : PropertyDrawer
    {
        private const float ButtonWidth = 54f;
        private const float Spacing = 2f;

        private static readonly GUIContent AddButton = new GUIContent("Add", "This scene is not in the Build Settings. Click to add it.");
        private static readonly GUIContent EnableButton = new GUIContent("Enable", "This scene is disabled in the Build Settings. Click to enable it.");

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            return EditorGUIUtility.singleLineHeight;
        }

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            label = EditorGUI.BeginProperty(position, label, property);

            var asset = SceneReferenceUtility.Refresh(property);
            var path = SceneReferenceUtility.GetPath(property);
            var state = asset != null ? BuildSettingsUtility.GetState(path) : SceneBuildState.Enabled;
            var fieldRect = position;

            if (state != SceneBuildState.Enabled)
            {
                fieldRect.width -= ButtonWidth + Spacing;
                var buttonRect = new Rect(fieldRect.xMax + Spacing, position.y, ButtonWidth, position.height);
                if (GUI.Button(buttonRect, state == SceneBuildState.Disabled ? EnableButton : AddButton, EditorStyles.miniButton))
                {
                    BuildSettingsUtility.AddOrEnable(path);
                }
            }

            EditorGUI.BeginChangeCheck();
            var selected = EditorGUI.ObjectField(fieldRect, label, asset, typeof(SceneAsset), false) as SceneAsset;
            if (EditorGUI.EndChangeCheck())
            {
                SceneReferenceUtility.Assign(property, selected);
            }

            EditorGUI.EndProperty();
        }
    }
}
