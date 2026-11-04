using System;
using System.Threading;
using UnityEngine;
using UnityEngine.SceneManagement;
using ThreadPriority = UnityEngine.ThreadPriority;

namespace BigHat.MultiScene
{
    public static class MultiSceneManager
    {
        private static SceneGroupLoader loader = new SceneGroupLoader();

        public static event Action<SceneGroup> GroupLoadStarted
        {
            add => loader.GroupLoadStarted += value;
            remove => loader.GroupLoadStarted -= value;
        }

        public static event Action<string> SceneUnloaded
        {
            add => loader.SceneUnloaded += value;
            remove => loader.SceneUnloaded -= value;
        }

        public static event Action<Scene> SceneLoaded
        {
            add => loader.SceneLoaded += value;
            remove => loader.SceneLoaded -= value;
        }

        public static event Action<SceneGroup> GroupLoaded
        {
            add => loader.GroupLoaded += value;
            remove => loader.GroupLoaded -= value;
        }

        public static SceneGroup CurrentGroup => loader.CurrentGroup;
        public static Scene BootstrapScene => loader.BootstrapScene;
        public static bool IsLoading => loader.IsLoading;
        public static float Progress => loader.Progress;

        public static ISceneTransition Transition
        {
            get => loader.Transition;
            set => loader.Transition = value;
        }

        public static bool UnloadUnusedAssets
        {
            get => loader.UnloadUnusedAssets;
            set => loader.UnloadUnusedAssets = value;
        }

        public static ThreadPriority LoadingPriority
        {
            get => loader.LoadingPriority;
            set => loader.LoadingPriority = value;
        }

        internal static SceneGroupLoader Loader => loader;

        public static Awaitable LoadAsync(SceneGroup group, bool reload = false, CancellationToken cancellationToken = default)
        {
            return loader.LoadAsync(group, reload, cancellationToken);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void ResetState()
        {
            loader = new SceneGroupLoader();
        }
    }
}
