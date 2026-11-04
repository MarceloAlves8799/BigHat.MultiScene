using System.Collections.Generic;
using UnityEditor;

namespace BigHat.MultiScene
{
    internal enum SceneBuildState
    {
        Missing,
        Disabled,
        Enabled
    }

    internal static class BuildSettingsUtility
    {
        private static EditorBuildSettingsScene[] cachedScenes;

        private static EditorBuildSettingsScene[] Scenes => cachedScenes ??= EditorBuildSettings.scenes;

        internal static string BootstrapPath
        {
            get
            {
                var scenes = Scenes;
                for (var i = 0; i < scenes.Length; i++)
                {
                    if (scenes[i].enabled)
                    {
                        return scenes[i].path;
                    }
                }

                return null;
            }
        }

        [InitializeOnLoadMethod]
        private static void Initialize()
        {
            EditorBuildSettings.sceneListChanged += Invalidate;
        }

        internal static SceneBuildState GetState(string path)
        {
            var scenes = Scenes;
            for (var i = 0; i < scenes.Length; i++)
            {
                if (scenes[i].path == path)
                {
                    return scenes[i].enabled ? SceneBuildState.Enabled : SceneBuildState.Disabled;
                }
            }

            return SceneBuildState.Missing;
        }

        internal static void AddOrEnable(string path)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            var index = scenes.FindIndex(scene => scene.path == path);

            if (index >= 0)
            {
                scenes[index].enabled = true;
            }
            else
            {
                scenes.Add(new EditorBuildSettingsScene(path, true));
            }

            EditorBuildSettings.scenes = scenes.ToArray();
        }

        internal static void SetAsBootstrap(string path)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(scene => scene.path == path);
            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static void Invalidate()
        {
            cachedScenes = null;
        }
    }
}
