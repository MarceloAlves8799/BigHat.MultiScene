using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BigHat.MultiScene
{
    [CustomEditor(typeof(SceneGroup))]
    internal sealed class SceneGroupEditor : UnityEditor.Editor
    {
        private static readonly GUIContent ActiveSceneLabel = new GUIContent("Active Scene", "Scene set as active after the group loads. It owns lighting settings and receives instantiated objects.");

        private SerializedProperty scenes;
        private SerializedProperty activeSceneIndex;

        private void OnEnable()
        {
            scenes = serializedObject.FindProperty("scenes");
            activeSceneIndex = serializedObject.FindProperty("activeSceneIndex");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.PropertyField(scenes);
            DrawActiveScenePopup();
            serializedObject.ApplyModifiedProperties();

            EditorGUILayout.Space();
            DrawActions((SceneGroup)target);
        }

        private void DrawActiveScenePopup()
        {
            var count = scenes.arraySize;
            if (count == 0)
            {
                return;
            }

            var names = new string[count];
            for (var i = 0; i < count; i++)
            {
                var path = SceneReferenceUtility.GetPath(scenes.GetArrayElementAtIndex(i));
                names[i] = string.IsNullOrEmpty(path) ? $"Element {i} (empty)" : $"{i}: {Path.GetFileNameWithoutExtension(path)}";
            }

            var current = Mathf.Clamp(activeSceneIndex.intValue, 0, count - 1);
            activeSceneIndex.intValue = EditorGUILayout.Popup(ActiveSceneLabel, current, names);
        }

        private static void DrawActions(SceneGroup group)
        {
            if (EditorApplication.isPlaying)
            {
                using (new EditorGUI.DisabledScope(MultiSceneManager.IsLoading))
                {
                    if (GUILayout.Button("Load Group"))
                    {
                        LoadInPlayMode(group);
                    }
                }

                return;
            }

            if (GUILayout.Button("Open Scenes"))
            {
                OpenInEditor(group);
            }

            if (HasScenesOutsideBuild(group) && GUILayout.Button("Add Scenes To Build Settings"))
            {
                AddToBuildSettings(group);
            }
        }

        private static async void LoadInPlayMode(SceneGroup group)
        {
            await MultiSceneManager.LoadAsync(group);
        }

        private static void OpenInEditor(SceneGroup group)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            var mode = OpenSceneMode.Single;
            var bootstrapPath = BuildSettingsUtility.BootstrapPath;
            if (!string.IsNullOrEmpty(bootstrapPath))
            {
                EditorSceneManager.OpenScene(bootstrapPath, mode);
                mode = OpenSceneMode.Additive;
            }

            var activeScene = default(Scene);
            for (var i = 0; i < group.Count; i++)
            {
                if (!group[i].IsValid)
                {
                    continue;
                }

                var scene = EditorSceneManager.OpenScene(group[i].Path, mode);
                mode = OpenSceneMode.Additive;

                if (i == group.ActiveSceneIndex)
                {
                    activeScene = scene;
                }
            }

            if (activeScene.IsValid())
            {
                SceneManager.SetActiveScene(activeScene);
            }
        }

        private static bool HasScenesOutsideBuild(SceneGroup group)
        {
            for (var i = 0; i < group.Count; i++)
            {
                if (group[i].IsValid && BuildSettingsUtility.GetState(group[i].Path) != SceneBuildState.Enabled)
                {
                    return true;
                }
            }

            return false;
        }

        private static void AddToBuildSettings(SceneGroup group)
        {
            for (var i = 0; i < group.Count; i++)
            {
                if (group[i].IsValid && BuildSettingsUtility.GetState(group[i].Path) != SceneBuildState.Enabled)
                {
                    BuildSettingsUtility.AddOrEnable(group[i].Path);
                }
            }
        }
    }
}
