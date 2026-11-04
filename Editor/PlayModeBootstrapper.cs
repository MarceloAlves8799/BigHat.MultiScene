using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace BigHat.MultiScene
{
    [InitializeOnLoad]
    internal static class PlayModeBootstrapper
    {
        private const string ToggleMenuPath = "Tools/BigHat/MultiScene/Start Play Mode From Bootstrap";
        private const string SetBootstrapMenuPath = "Tools/BigHat/MultiScene/Set Active Scene As Bootstrap";
        private const string MissingBootstrapWarningKey = "BigHat.MultiScene.MissingBootstrapWarned";
        private const string TestRunnerObjectName = "Code-based tests runner";

        static PlayModeBootstrapper()
        {
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            EditorBuildSettings.sceneListChanged += RefreshStartScene;
            EditorApplication.delayCall += RefreshStartScene;
        }

        [MenuItem(ToggleMenuPath, priority = 0)]
        private static void ToggleStartFromBootstrap()
        {
            var settings = MultiSceneUserSettings.instance;
            settings.StartFromBootstrap = !settings.StartFromBootstrap;
            RefreshStartScene();
        }

        [MenuItem(ToggleMenuPath, true)]
        private static bool CanToggleStartFromBootstrap()
        {
            Menu.SetChecked(ToggleMenuPath, MultiSceneUserSettings.instance.StartFromBootstrap);
            return !EditorApplication.isPlayingOrWillChangePlaymode;
        }

        [MenuItem(SetBootstrapMenuPath, priority = 1)]
        private static void SetActiveSceneAsBootstrap()
        {
            BuildSettingsUtility.SetAsBootstrap(SceneManager.GetActiveScene().path);
            RefreshStartScene();
        }

        [MenuItem(SetBootstrapMenuPath, true)]
        private static bool CanSetActiveSceneAsBootstrap()
        {
            return !EditorApplication.isPlayingOrWillChangePlaymode && !string.IsNullOrEmpty(SceneManager.GetActiveScene().path);
        }

        private static void RefreshStartScene()
        {
            var path = MultiSceneUserSettings.instance.StartFromBootstrap ? BuildSettingsUtility.BootstrapPath : null;
            EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                PlayModeSceneRestorer.Clear();
                RefreshStartScene();
                return;
            }

            if (state != PlayModeStateChange.ExitingEditMode)
            {
                return;
            }

            PlayModeSceneRestorer.Clear();

            if (IsTestRun())
            {
                EditorSceneManager.playModeStartScene = null;
                return;
            }

            RefreshStartScene();

            if (EditorSceneManager.playModeStartScene == null)
            {
                WarnMissingBootstrap();
                return;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                EditorApplication.isPlaying = false;
                return;
            }

            StoreOpenScenes(AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
        }

        private static void StoreOpenScenes(string bootstrapPath)
        {
            var activePath = SceneManager.GetActiveScene().path;
            var paths = new List<string>(SceneManager.sceneCount);
            var activeIndex = 0;

            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded || string.IsNullOrEmpty(scene.path) || scene.path == bootstrapPath)
                {
                    continue;
                }

                if (scene.path == activePath)
                {
                    activeIndex = paths.Count;
                }

                paths.Add(scene.path);
            }

            if (paths.Count > 0)
            {
                PlayModeSceneRestorer.Store(paths.ToArray(), activeIndex);
            }
        }

        private static bool IsTestRun()
        {
            var roots = SceneManager.GetActiveScene().GetRootGameObjects();
            for (var i = 0; i < roots.Length; i++)
            {
                if (roots[i].name == TestRunnerObjectName)
                {
                    return true;
                }
            }

            return false;
        }

        private static void WarnMissingBootstrap()
        {
            if (!MultiSceneUserSettings.instance.StartFromBootstrap || SessionState.GetBool(MissingBootstrapWarningKey, false))
            {
                return;
            }

            SessionState.SetBool(MissingBootstrapWarningKey, true);
            Log.Warning("No enabled scene at index 0 of the Build Settings, so Play Mode starts from the open scenes. Use Tools > BigHat > MultiScene > Set Active Scene As Bootstrap.");
        }
    }
}
