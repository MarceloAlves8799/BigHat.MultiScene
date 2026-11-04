using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using ThreadPriority = UnityEngine.ThreadPriority;

namespace BigHat.MultiScene
{
    internal sealed class SceneGroupLoader
    {
        private enum OperationKind
        {
            Unload,
            Release,
            Load
        }

        private readonly struct PendingOperation
        {
            public readonly AsyncOperation Operation;
            public readonly OperationKind Kind;
            public readonly string Path;
            public readonly Scene Scene;

            public PendingOperation(AsyncOperation operation, OperationKind kind, string path, Scene scene)
            {
                Operation = operation;
                Kind = kind;
                Path = path;
                Scene = scene;
            }
        }

        private readonly List<PendingOperation> operations = new List<PendingOperation>(8);
        private readonly List<Scene> scenesToUnload = new List<Scene>(8);
        private readonly List<int> retainedHandles = new List<int>(8);

        private Scene bootstrapScene;
        private SceneGroup loadingGroup;
        private int completedSteps;
        private int totalSteps;

        public event Action<SceneGroup> GroupLoadStarted;
        public event Action<string> SceneUnloaded;
        public event Action<Scene> SceneLoaded;
        public event Action<SceneGroup> GroupLoaded;

        public SceneGroup CurrentGroup { get; private set; }
        public float Progress { get; private set; }
        public ISceneTransition Transition { get; set; }
        public bool UnloadUnusedAssets { get; set; } = true;
        public ThreadPriority LoadingPriority { get; set; } = ThreadPriority.High;
        public bool IsLoading => loadingGroup != null;

        internal bool UnloadBeforeLoad { get; set; } = true;
        internal bool QueueAllOperations { get; set; } = true;

        public Scene BootstrapScene
        {
            get
            {
                if (!bootstrapScene.isLoaded && SceneManager.sceneCount > 0)
                {
                    bootstrapScene = SceneManager.GetSceneAt(0);
                }

                return bootstrapScene;
            }
        }

        public async Awaitable LoadAsync(SceneGroup group, bool reload, CancellationToken cancellationToken)
        {
            if (group == null)
            {
                throw new ArgumentNullException(nameof(group));
            }

            if (!Application.isPlaying)
            {
                throw new InvalidOperationException("Scene groups can only be loaded in Play Mode.");
            }

            if (loadingGroup != null)
            {
                Log.Warning($"Load of '{group.name}' ignored because '{loadingGroup.name}' is still loading.");
                return;
            }

            loadingGroup = group;
            Progress = 0f;

            var transition = Transition;
            var previousPriority = Application.backgroundLoadingPriority;
            using var linkedSource = cancellationToken.CanBeCanceled
                ? CancellationTokenSource.CreateLinkedTokenSource(Application.exitCancellationToken, cancellationToken)
                : null;
            var token = linkedSource?.Token ?? Application.exitCancellationToken;
            var startTime = Time.realtimeSinceStartupAsDouble;

            Log.Info($"Loading '{group.name}'.");

            try
            {
                GroupLoadStarted?.Invoke(group);

                var begin = IsAlive(transition) ? transition.BeginAsync(group) : null;
                if (begin != null)
                {
                    await begin;
                }

                token.ThrowIfCancellationRequested();
                Application.backgroundLoadingPriority = LoadingPriority;
                Prepare(group, reload);

                var bootstrap = BootstrapScene;
                if (bootstrap.isLoaded && WillUnload(SceneManager.GetActiveScene()))
                {
                    SceneManager.SetActiveScene(bootstrap);
                }

                if (UnloadBeforeLoad && bootstrap.isLoaded)
                {
                    QueueUnloads();
                    if (!QueueAllOperations)
                    {
                        await WaitAsync(token);
                    }

                    QueueRelease();
                    if (!QueueAllOperations)
                    {
                        await WaitAsync(token);
                    }

                    QueueLoads(group, reload);
                }
                else
                {
                    QueueLoads(group, reload);
                    if (!QueueAllOperations)
                    {
                        await WaitAsync(token);
                    }

                    QueueUnloads();
                    if (!QueueAllOperations)
                    {
                        await WaitAsync(token);
                    }

                    QueueRelease();
                }

                await WaitAsync(token);
                Application.backgroundLoadingPriority = previousPriority;
                ActivateScene(group);
                CurrentGroup = group;
                await Awaitable.NextFrameAsync(token);

                var end = IsAlive(transition) ? transition.EndAsync(group) : null;
                if (end != null)
                {
                    await end;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                Log.Info($"Loading '{group.name}' was canceled.");
                return;
            }
            finally
            {
                Application.backgroundLoadingPriority = previousPriority;
                Clear();
                loadingGroup = null;
            }

            Progress = 1f;
            Log.Info($"Loaded '{group.name}' in {(Time.realtimeSinceStartupAsDouble - startTime) * 1000d:0} ms.");
            GroupLoaded?.Invoke(group);
        }

        private void Prepare(SceneGroup group, bool reload)
        {
            var bootstrapHandle = BootstrapScene.handle;
            var loadCount = 0;

            for (var i = 0; i < group.Count; i++)
            {
                var reference = group[i];
                if (!reference.IsValid)
                {
                    Log.Error($"'{group.name}' has an empty scene reference at index {i}.");
                    continue;
                }

                var scene = SceneManager.GetSceneByPath(reference.Path);
                if (scene.isLoaded && (!reload || scene.handle == bootstrapHandle))
                {
                    retainedHandles.Add(scene.handle);
                }
                else
                {
                    loadCount++;
                }
            }

            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded && scene.handle != bootstrapHandle && !retainedHandles.Contains(scene.handle))
                {
                    scenesToUnload.Add(scene);
                }
            }

            var releaseStep = UnloadUnusedAssets && scenesToUnload.Count > 0 ? 1 : 0;
            completedSteps = 0;
            totalSteps = loadCount + scenesToUnload.Count + releaseStep;
        }

        private void QueueUnloads()
        {
            var notify = SceneUnloaded != null;

            for (var i = 0; i < scenesToUnload.Count; i++)
            {
                var scene = scenesToUnload[i];
                var path = notify ? scene.path : null;
                var operation = SceneManager.UnloadSceneAsync(scene, UnloadSceneOptions.UnloadAllEmbeddedSceneObjects);
                if (operation == null)
                {
                    totalSteps--;
                    continue;
                }

                operations.Add(new PendingOperation(operation, OperationKind.Unload, path, default));
            }
        }

        private void QueueRelease()
        {
            if (UnloadUnusedAssets && scenesToUnload.Count > 0)
            {
                operations.Add(new PendingOperation(Resources.UnloadUnusedAssets(), OperationKind.Release, null, default));
            }
        }

        private void QueueLoads(SceneGroup group, bool reload)
        {
            var bootstrapHandle = BootstrapScene.handle;

            for (var i = 0; i < group.Count; i++)
            {
                var reference = group[i];
                if (!reference.IsValid)
                {
                    continue;
                }

                var existing = SceneManager.GetSceneByPath(reference.Path);
                if (existing.isLoaded && (!reload || existing.handle == bootstrapHandle))
                {
                    continue;
                }

                var operation = StartLoad(group, reference.Path);
                if (operation == null)
                {
                    totalSteps--;
                    continue;
                }

                operations.Add(new PendingOperation(operation, OperationKind.Load, null, SceneManager.GetSceneAt(SceneManager.sceneCount - 1)));
            }
        }

        private async Awaitable WaitAsync(CancellationToken token)
        {
            var pending = operations.Count;

            while (true)
            {
                var running = 0f;

                for (var i = 0; i < operations.Count; i++)
                {
                    var entry = operations[i];
                    if (entry.Operation == null)
                    {
                        continue;
                    }

                    if (!entry.Operation.isDone)
                    {
                        running += entry.Operation.progress;
                        continue;
                    }

                    operations[i] = default;
                    pending--;
                    completedSteps++;
                    Notify(entry);
                }

                Progress = totalSteps > 0 ? Mathf.Clamp01((completedSteps + running) / totalSteps) : 1f;

                if (pending == 0)
                {
                    break;
                }

                await Awaitable.NextFrameAsync(token);
            }

            operations.Clear();
        }

        private bool WillUnload(Scene scene)
        {
            for (var i = 0; i < scenesToUnload.Count; i++)
            {
                if (scenesToUnload[i].handle == scene.handle)
                {
                    return true;
                }
            }

            return false;
        }

        private void Notify(in PendingOperation entry)
        {
            if (entry.Kind == OperationKind.Unload)
            {
                SceneUnloaded?.Invoke(entry.Path);
            }
            else if (entry.Kind == OperationKind.Load)
            {
                SceneLoaded?.Invoke(entry.Scene);
            }
        }

        private void Clear()
        {
            operations.Clear();
            scenesToUnload.Clear();
            retainedHandles.Clear();
        }

        private static AsyncOperation StartLoad(SceneGroup group, string path)
        {
#if UNITY_EDITOR
            if (group.AllowScenesOutsideBuild)
            {
                return PlayModeSceneRestorer.LoadInPlayMode(path);
            }
#endif
            return SceneManager.LoadSceneAsync(path, LoadSceneMode.Additive);
        }

        private static void ActivateScene(SceneGroup group)
        {
            var index = group.ActiveSceneIndex;
            if ((uint)index >= (uint)group.Count || !group[index].IsValid)
            {
                return;
            }

            var scene = SceneManager.GetSceneByPath(group[index].Path);
            if (scene.isLoaded)
            {
                SceneManager.SetActiveScene(scene);
            }
        }

        private static bool IsAlive(ISceneTransition transition)
        {
            return transition is Object unityObject ? unityObject != null : transition != null;
        }
    }
}
