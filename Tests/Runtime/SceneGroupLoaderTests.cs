using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace BigHat.MultiScene.Tests
{
    public sealed class SceneGroupLoaderTests : IPrebuildSetup, IPostBuildCleanup
    {
        private const string ScenesFolder = "Packages/com.bighat.multiscene/Tests/Runtime/Scenes/";
        private const string NameA = "MultiSceneTest_A";
        private const string NameB = "MultiSceneTest_B";
        private const string NameShared = "MultiSceneTest_Shared";
        private const string SceneA = ScenesFolder + NameA + ".unity";
        private const string SceneB = ScenesFolder + NameB + ".unity";
        private const string SceneShared = ScenesFolder + NameShared + ".unity";

        private static readonly string[] TestScenes = { SceneA, SceneB, SceneShared };

        private readonly List<SceneGroup> createdGroups = new List<SceneGroup>();

        public void Setup()
        {
#if UNITY_EDITOR
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            foreach (var path in TestScenes)
            {
                if (!scenes.Exists(scene => scene.path == path))
                {
                    scenes.Add(new EditorBuildSettingsScene(path, true));
                }
            }

            EditorBuildSettings.scenes = scenes.ToArray();
#endif
        }

        public void Cleanup()
        {
#if UNITY_EDITOR
            EditorBuildSettings.scenes = Array.FindAll(EditorBuildSettings.scenes, scene => Array.IndexOf(TestScenes, scene.path) < 0);
#endif
        }

        [SetUp]
        public void ResetState()
        {
            MultiSceneManager.ResetState();
            SceneProbe.ResetCounts();
        }

        [UnityTearDown]
        public IEnumerator UnloadEverything()
        {
            while (HasScenesInProgress())
            {
                yield return null;
            }

            MultiSceneManager.ResetState();
            yield return Run(MultiSceneManager.LoadAsync(Group("Empty", 0)));
            MultiSceneManager.ResetState();

            foreach (var group in createdGroups)
            {
                Object.Destroy(group);
            }

            createdGroups.Clear();
        }

        [UnityTest]
        public IEnumerator LoadsScenesAdditivelyAndActivatesTheConfiguredScene()
        {
            var group = Group("AB", 1, SceneA, SceneB);

            yield return Run(MultiSceneManager.LoadAsync(group));

            Assert.IsTrue(SceneManager.GetSceneByPath(SceneA).isLoaded);
            Assert.IsTrue(SceneManager.GetSceneByPath(SceneB).isLoaded);
            Assert.AreEqual(SceneB, SceneManager.GetActiveScene().path);
            Assert.AreSame(group, MultiSceneManager.CurrentGroup);
            Assert.AreEqual(1f, MultiSceneManager.Progress);
            Assert.IsTrue(MultiSceneManager.BootstrapScene.isLoaded);
        }

        [UnityTest]
        public IEnumerator KeepsSharedScenesLoadedBetweenGroups()
        {
            yield return Run(MultiSceneManager.LoadAsync(Group("A+Shared", 0, SceneA, SceneShared)));
            yield return Run(MultiSceneManager.LoadAsync(Group("B+Shared", 0, SceneB, SceneShared)));

            Assert.IsFalse(SceneManager.GetSceneByPath(SceneA).isLoaded);
            Assert.IsTrue(SceneManager.GetSceneByPath(SceneB).isLoaded);
            Assert.AreEqual(1, SceneProbe.AwakeCount(NameShared));
            Assert.AreEqual(1, CountLoaded(SceneShared));
        }

        [UnityTest]
        public IEnumerator ReloadLoadsSharedScenesAgainWithoutDuplicates()
        {
            yield return Run(MultiSceneManager.LoadAsync(Group("A+Shared", 0, SceneA, SceneShared)));
            yield return Run(MultiSceneManager.LoadAsync(Group("B+Shared", 0, SceneB, SceneShared), true));

            Assert.AreEqual(2, SceneProbe.AwakeCount(NameShared));
            Assert.AreEqual(1, CountLoaded(SceneShared));
            Assert.IsFalse(SceneManager.GetSceneByPath(SceneA).isLoaded);
        }

        [UnityTest]
        public IEnumerator GroupLoadedRunsAfterEveryStart()
        {
            var startsWhenCompleted = -1;
            MultiSceneManager.GroupLoaded += _ => startsWhenCompleted = SceneProbe.StartCount(NameA) + SceneProbe.StartCount(NameB);

            yield return Run(MultiSceneManager.LoadAsync(Group("AB", 0, SceneA, SceneB)));

            Assert.AreEqual(2, startsWhenCompleted);
        }

        [UnityTest]
        public IEnumerator SceneLoadedReportsEachLoadedSceneInGroupOrder()
        {
            var loaded = new List<string>();
            MultiSceneManager.SceneLoaded += scene =>
            {
                Assert.IsTrue(scene.isLoaded);
                Assert.AreEqual(1, SceneProbe.AwakeCount(scene.name));
                loaded.Add(scene.path);
            };

            yield return Run(MultiSceneManager.LoadAsync(Group("AB", 0, SceneA, SceneB)));

            CollectionAssert.AreEqual(new[] { SceneA, SceneB }, loaded);
        }

        [UnityTest]
        public IEnumerator EventsAndTransitionRunInOrder()
        {
            var log = new List<string>();
            MultiSceneManager.Transition = new RecordingTransition(log);
            yield return Run(MultiSceneManager.LoadAsync(Group("A", 0, SceneA)));
            log.Clear();

            MultiSceneManager.GroupLoadStarted += _ => log.Add("started");
            MultiSceneManager.SceneUnloaded += path => log.Add("unloaded " + path);
            MultiSceneManager.SceneLoaded += scene => log.Add("loaded " + scene.path);
            MultiSceneManager.GroupLoaded += _ => log.Add("completed");

            yield return Run(MultiSceneManager.LoadAsync(Group("B", 0, SceneB)));

            CollectionAssert.AreEqual(new[] { "started", "begin", "unloaded " + SceneA, "loaded " + SceneB, "end", "completed" }, log);
        }

        [UnityTest]
        public IEnumerator ConcurrentLoadIsIgnoredWithAWarning()
        {
            var first = MultiSceneManager.LoadAsync(Group("A", 0, SceneA));
            LogAssert.Expect(LogType.Warning, new Regex("ignored because 'A' is still loading"));
            var second = MultiSceneManager.LoadAsync(Group("B", 0, SceneB));

            yield return Run(second);
            yield return Run(first);

            Assert.IsTrue(SceneManager.GetSceneByPath(SceneA).isLoaded);
            Assert.IsFalse(SceneManager.GetSceneByPath(SceneB).isLoaded);
        }

        [UnityTest]
        public IEnumerator ProgressNeverDecreasesAndEndsAtOne()
        {
            yield return Run(MultiSceneManager.LoadAsync(Group("A+Shared", 0, SceneA, SceneShared)));

            var samples = new List<float>();
            var load = MultiSceneManager.LoadAsync(Group("B", 0, SceneB));
            while (!load.IsCompleted)
            {
                samples.Add(MultiSceneManager.Progress);
                yield return null;
            }

            load.GetAwaiter().GetResult();

            for (var i = 1; i < samples.Count; i++)
            {
                Assert.GreaterOrEqual(samples[i], samples[i - 1]);
            }

            Assert.AreEqual(1f, MultiSceneManager.Progress);
        }

        [UnityTest]
        public IEnumerator CancellationStopsWithoutCompleting()
        {
            var source = new CancellationTokenSource();
            var completed = false;
            MultiSceneManager.GroupLoaded += _ => completed = true;

            var load = MultiSceneManager.LoadAsync(Group("AB", 0, SceneA, SceneB), false, source.Token);
            source.Cancel();
            yield return Run(load);
            source.Dispose();

            Assert.IsFalse(completed);
            Assert.IsFalse(MultiSceneManager.IsLoading);
        }

        [UnityTest]
        public IEnumerator BootstrapSceneIsNeverUnloaded()
        {
            var bootstrap = MultiSceneManager.BootstrapScene;

            yield return Run(MultiSceneManager.LoadAsync(Group("A", 0, SceneA)));
            yield return Run(MultiSceneManager.LoadAsync(Group("Empty", 0), true));

            Assert.IsTrue(bootstrap.isLoaded);
            Assert.AreEqual(1, SceneManager.loadedSceneCount);
        }

        [UnityTest]
        public IEnumerator BootstrapSceneListedInAGroupIsNeverReloaded()
        {
            var bootstrapPath = MultiSceneManager.BootstrapScene.path;

            yield return Run(MultiSceneManager.LoadAsync(Group("Bootstrap+A", 1, bootstrapPath, SceneA), true));

            Assert.AreEqual(1, CountLoaded(bootstrapPath));
            Assert.AreEqual(1, CountLoaded(SceneA));
            Assert.AreEqual(2, SceneManager.loadedSceneCount);
        }

        private SceneGroup Group(string name, int activeSceneIndex, params string[] paths)
        {
            var scenes = new SceneReference[paths.Length];
            for (var i = 0; i < paths.Length; i++)
            {
                scenes[i] = new SceneReference(paths[i]);
            }

            var group = SceneGroup.Create(name, scenes, activeSceneIndex);
            createdGroups.Add(group);
            return group;
        }

        private static IEnumerator Run(Awaitable awaitable)
        {
            while (!awaitable.IsCompleted)
            {
                yield return null;
            }

            awaitable.GetAwaiter().GetResult();
        }

        private static int CountLoaded(string path)
        {
            var count = 0;
            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded && scene.path == path)
                {
                    count++;
                }
            }

            return count;
        }

        private static bool HasScenesInProgress()
        {
            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                if (!SceneManager.GetSceneAt(i).isLoaded)
                {
                    return true;
                }
            }

            return false;
        }

        private sealed class RecordingTransition : ISceneTransition
        {
            private readonly List<string> log;

            public RecordingTransition(List<string> log)
            {
                this.log = log;
            }

            public async Awaitable BeginAsync(SceneGroup target)
            {
                log.Add("begin");
                await Awaitable.NextFrameAsync();
            }

            public async Awaitable EndAsync(SceneGroup target)
            {
                log.Add("end");
                await Awaitable.NextFrameAsync();
            }
        }
    }
}
