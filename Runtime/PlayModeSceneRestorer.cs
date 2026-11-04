#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BigHat.MultiScene
{
    internal static class PlayModeSceneRestorer
    {
        private const string SessionKey = "BigHat.MultiScene.PlayModeScenes";
        private const string GroupName = "Editor Play Mode Scenes";

        [Serializable]
        private sealed class SceneSet
        {
            public string[] paths;
            public int activeIndex;
        }

        internal static void Store(string[] paths, int activeIndex)
        {
            SessionState.SetString(SessionKey, JsonUtility.ToJson(new SceneSet { paths = paths, activeIndex = activeIndex }));
        }

        internal static void Clear()
        {
            SessionState.EraseString(SessionKey);
        }

        internal static AsyncOperation LoadInPlayMode(string path)
        {
            return EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Additive));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static async void Restore()
        {
            var json = SessionState.GetString(SessionKey, string.Empty);
            if (json.Length == 0)
            {
                return;
            }

            Clear();

            var set = JsonUtility.FromJson<SceneSet>(json);
            if (set.paths == null || set.paths.Length == 0)
            {
                return;
            }

            var scenes = new SceneReference[set.paths.Length];
            for (var i = 0; i < scenes.Length; i++)
            {
                scenes[i] = new SceneReference(set.paths[i]);
            }

            await MultiSceneManager.LoadAsync(SceneGroup.CreateOutsideBuild(GroupName, scenes, set.activeIndex));
        }
    }
}
#endif
