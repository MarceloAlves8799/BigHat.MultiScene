using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace BigHat.MultiScene
{
    internal sealed class SceneGroupPathUpdater : AssetPostprocessor, IPreprocessBuildWithReport
    {
        private static readonly string[] SearchFolders = { "Assets" };

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            RefreshAll();
        }

        private static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets, string[] movedAssets, string[] movedFromAssetPaths)
        {
            for (var i = 0; i < movedAssets.Length; i++)
            {
                if (movedAssets[i].EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
                {
                    EditorApplication.delayCall -= RefreshAll;
                    EditorApplication.delayCall += RefreshAll;
                    return;
                }
            }
        }

        internal static void RefreshAll()
        {
            var guids = AssetDatabase.FindAssets("t:" + nameof(SceneGroup), SearchFolders);

            for (var i = 0; i < guids.Length; i++)
            {
                var group = AssetDatabase.LoadAssetAtPath<SceneGroup>(AssetDatabase.GUIDToAssetPath(guids[i]));
                if (group == null)
                {
                    continue;
                }

                using var serializedGroup = new SerializedObject(group);
                var scenes = serializedGroup.FindProperty("scenes");

                for (var j = 0; j < scenes.arraySize; j++)
                {
                    SceneReferenceUtility.Refresh(scenes.GetArrayElementAtIndex(j));
                }

                if (serializedGroup.ApplyModifiedPropertiesWithoutUndo())
                {
                    AssetDatabase.SaveAssetIfDirty(group);
                }
            }
        }
    }
}
