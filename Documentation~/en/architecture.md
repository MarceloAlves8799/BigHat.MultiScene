# Architecture

[Index](index.md) · [Getting started](getting-started.md) · [Benchmarks](benchmarks.md)

This page explains every file of the package, in the order a transition uses them. The code itself has no comments on purpose; this document is its explanation.

## Package layout

```
com.bighat.multiscene
├── package.json                      Package manifest: name, Unity 6000.0, no dependencies, sample
├── Runtime/                          BigHat.MultiScene.asmdef (all platforms)
│   ├── SceneReference.cs             Serializable reference to a scene asset
│   ├── SceneGroup.cs                 ScriptableObject listing the scenes of a group
│   ├── ISceneTransition.cs           Optional awaitable hook for loading screens
│   ├── MultiSceneManager.cs          Public static API
│   ├── SceneGroupLoader.cs           Transition algorithm and state
│   ├── SceneBootstrap.cs             Component that loads the initial group
│   ├── PlayModeSceneRestorer.cs      Editor-only: reopens the scenes you were editing
│   ├── Log.cs                        Console output policy
│   └── AssemblyInfo.cs               Internals shared with the Editor, tests and benchmarks
├── Editor/                           BigHat.MultiScene.Editor.asmdef (Editor only)
│   ├── PlayModeBootstrapper.cs       Starts Play Mode from the Bootstrap scene
│   ├── MultiSceneUserSettings.cs     Per-user Editor setting
│   ├── BuildSettingsUtility.cs       Cached access to the Build Settings scene list
│   ├── SceneReferenceUtility.cs      Keeps GUID and path of a reference in sync
│   ├── SceneReferenceDrawer.cs       Inspector field for SceneReference
│   ├── SceneGroupEditor.cs           Inspector for SceneGroup
│   └── SceneGroupPathUpdater.cs      Fixes paths after moves and before builds
├── Tests/Runtime/                    Play Mode tests and their scenes
└── Samples~/Basic/                   Importable sample
```

Folders ending with `~` (`Samples~`, `Documentation~`) are ignored by the Unity importer, so they cost nothing in the projects that install the package.

## Runtime

### `SceneReference`

A `[Serializable]` struct with two serialized strings:

- `guid`: the asset GUID of the scene. It never changes when the scene is moved or renamed, so the Editor uses it to find the scene again.
- `path`: the scene path, for example `Assets/Scenes/Level.unity`. It is the value used at runtime.

Public surface: `Path`, `IsValid` and a constructor that takes a path, for groups created at runtime.

**Why not a third-party scene reference.** The runtime only needs a path, so the struct stores it directly. Reading `Path` is a field access with no allocation. Eflatun.SceneReference, used before, rebuilds that information at runtime: it loads a JSON map from `Resources` at startup, parses it with Newtonsoft.Json, and computes `Name` with `Path.GetFileNameWithoutExtension` on every call. That costs about 1 µs and 84 bytes of garbage per call, compared with nanoseconds and zero bytes here (see [Benchmarks](benchmarks.md)). It also cannot be declared as a dependency of a Git package, because the Package Manager does not resolve Git dependencies from `package.json`.

Keeping the path correct is the Editor's job. `SceneReferenceUtility` refreshes it from the GUID whenever the field is drawn, `SceneGroupPathUpdater` refreshes every group when a scene moves, and again before every build.

### `SceneGroup`

A `ScriptableObject` (`Create > BigHat > MultiScene > Scene Group`) with:

- `scenes`: array of `SceneReference`;
- `activeSceneIndex`: the scene that becomes active after loading.

Read access is `Count`, the indexer and `ActiveSceneIndex`. The indexer is used instead of exposing the array or an `IReadOnlyList` because it is allocation-free, works inside `async` methods (unlike `Span`) and does not let callers modify the asset.

`SceneGroup.Create` builds groups at runtime. They are flagged `HideAndDontSave`, because a runtime-created object that nothing references in the scene hierarchy could otherwise be destroyed by `Resources.UnloadUnusedAssets` in the middle of a transition.

`CreateOutsideBuild` (internal) creates the group used to restore the Editor's open scenes. It allows loading scenes that are not in the Build Settings.

**Why assets instead of an enum.** A package installed from Git is read-only, so users could not add values to an enum shipped with it. Assets are also type-safe, can be dragged into any field and can be created by designers without code.

### `ISceneTransition`

```csharp
Awaitable BeginAsync(SceneGroup target);
Awaitable EndAsync(SceneGroup target);
```

An optional hook registered in `MultiSceneManager.Transition`. `BeginAsync` runs before any scene is touched, for example to fade the screen to black. `EndAsync` runs after the new scenes are loaded and every `Start` has run, for example to fade back in. The loader keeps the registered instance for the whole transition and skips it if it is a destroyed `UnityEngine.Object`.

### `MultiSceneManager`

The public API: a static class, so any script can load groups without references to a manager object. It holds a single `SceneGroupLoader` and forwards to it:

- `LoadAsync`, `CurrentGroup`, `IsLoading`, `Progress`, `BootstrapScene`, `Transition`, `UnloadUnusedAssets`, `LoadingPriority`;
- the four events. They are declared with `add`/`remove` accessors that subscribe directly on the loader instance.

`ResetState` runs at `RuntimeInitializeLoadType.SubsystemRegistration`, the earliest point of every Play session, and replaces the loader with a new one. Replacing the instance clears state, options and event subscribers in one step. This is what makes the package safe with **Enter Play Mode Options** that disable domain reload, where static fields would otherwise keep values from the previous session.

### `SceneGroupLoader`

The transition algorithm. It is internal: the public surface is `MultiSceneManager`.

#### State

- `operations`: a `List` of `PendingOperation` structs (operation, kind, path, scene). It is allocated once and reused by every transition.
- `scenesToUnload`, `retainedScenes`: reusable lists filled by `Prepare`.
- `loadingGroup`: the group being loaded, or `null`. `IsLoading` is `loadingGroup != null`.
- `completedSteps` and `totalSteps`, used to compute `Progress`.

Two internal switches, `UnloadBeforeLoad` and `QueueAllOperations`, exist only so the benchmark suite can reproduce the alternatives that were measured. Both are `true` in the package.

#### Bootstrap scene

`BootstrapScene` returns the first scene of the hierarchy (`SceneManager.GetSceneAt(0)`) and caches it. It is captured again only if it is no longer loaded. That scene is never unloaded. In builds and in Play Mode it is the Bootstrap scene. In the Test Runner it is the test scene, which is why tests can use the loader without breaking the runner.

#### `LoadAsync`

1. **Validation.** `null` throws `ArgumentNullException`, and calling outside Play Mode throws `InvalidOperationException`. If another transition is running, the call logs one warning and returns.
2. **Cancellation.** The token is `Application.exitCancellationToken`, which Unity cancels when Play Mode ends or the application quits. If the caller passed a token, both are linked. A cancelled transition stops quietly, without `GroupLoaded`.
3. **Start.** `GroupLoadStarted` is raised, then `ISceneTransition.BeginAsync` is awaited. Next, `Application.backgroundLoadingPriority` is set to `LoadingPriority` (`High` by default). The previous value is saved and restored as soon as the scenes are loaded, and also in the `finally` block if the transition fails or is cancelled.
4. **`Prepare`** decides what to do before anything changes:
   - For each scene of the group, `SceneManager.GetSceneByPath` tells whether it is already loaded. A loaded scene is *retained* (added to `retainedScenes`) unless `reload` is `true`. Otherwise it counts as a load.
   - Every loaded scene that is not the bootstrap and is not retained goes to `scenesToUnload`.
   - Scenes are compared with `==`, which compares their `Scene.handle` and allocates nothing. The handle itself is never stored, because its type depends on the Unity version: `int` up to 6000.2, `SceneHandle` from 6000.3. Comparing names, as the previous versions did, allocates a new string on each `Scene.name` call and breaks when two scenes in different folders share a name.
   - The lists are searched by the small `Contains` method instead of `List<Scene>.Contains`, which would box every scene it compares and create garbage.
   - `totalSteps` = loads + unloads + one release step if memory will be released.
5. **Active scene.** If the current active scene is about to be unloaded, the bootstrap becomes the active scene first. Objects created during the transition, for example by `OnDisable` or `OnDestroy` handlers or by the loading screen, then land in a scene that stays loaded. When the active scene is kept, nothing changes, so `SceneManager.activeSceneChanged` does not fire for nothing.
6. **Queue everything.** All operations are started in the same frame, in this order:
   1. `SceneManager.UnloadSceneAsync(scene, UnloadSceneOptions.UnloadAllEmbeddedSceneObjects)` for every scene to unload;
   2. `Resources.UnloadUnusedAssets()`, if enabled and something was unloaded;
   3. `SceneManager.LoadSceneAsync(path, LoadSceneMode.Additive)` for every missing scene, in group order.

   Unity executes asynchronous scene and asset operations through a single queue, in the order they were started. Queuing everything at once therefore keeps the memory-friendly order: old content out, memory released, then new content in. It also removes the frames the loader would otherwise wait between stages. Measured: one frame less per transition, which is 10% on heavy groups and 20% on light ones.

   If no bootstrap scene is loaded (Play Mode started directly from a level with the redirect disabled), the order becomes load, then unload, then release, because Unity cannot unload the last loaded scene.
7. **`WaitAsync`.** Once per frame (`Awaitable.NextFrameAsync`), every pending operation is checked:
   - When an operation is done, its slot is cleared and its event is raised: `SceneUnloaded(path)` for unloads and `SceneLoaded(scene)` for loads.
   - `Progress` = (completed steps + progress of running operations) / total steps. It is real and never decreases.

   For `SceneLoaded`, the loaded `Scene` is taken from `SceneManager.GetSceneAt(sceneCount - 1)` right after `LoadSceneAsync`, because Unity appends the new scene to the end of the list. That gives the exact instance even when `reload` loads a second copy of a scene before the first one is gone. The path of an unloaded scene is read only if someone listens to `SceneUnloaded`, so the event costs nothing when unused.
8. **Finish.**
   - The loading priority is restored, `SetActiveScene` applies the group's active scene, and `CurrentGroup` is updated.
   - One more frame is awaited so that every `Start` of the new objects has run.
   - `ISceneTransition.EndAsync` is awaited.
   - The `finally` block clears the reusable lists and `IsLoading`, then `GroupLoaded` is raised. Because `IsLoading` is already `false`, a `GroupLoaded` handler can start the next transition, for example a splash group that moves on to the menu.

#### Allocations

The loader allocates only what Unity requires: the `AsyncOperation` objects and two async state machines (`LoadAsync` and `WaitAsync`). Lists are reused and events are raised without closures. Reading `Progress` or `IsLoading` never allocates. Measured: about 1.2 KB of garbage per transition, including Unity's own allocations, against 1.8 KB for the previous version and 4.5 KB for the reference implementation.

### `SceneBootstrap`

A component for the Bootstrap scene with three fields:

- `initialGroup`: the group loaded at startup.
- `unloadUnusedAssets` and `loadingPriority`: applied to `MultiSceneManager` in `Awake`.

`Start` loads the initial group unless a transition is already running or a group is already loaded. That happens when the Editor is restoring the scenes you were editing. Using `Start` instead of `Awake` lets every other object of the Bootstrap scene, such as the loading screen registering itself as `Transition`, finish `Awake` and `OnEnable` first.

### `PlayModeSceneRestorer`

Compiled only in the Editor (`#if UNITY_EDITOR`). It connects the Editor part (which records the open scenes) to the runtime (which loads them):

- `Store` and `Clear` keep the list of scenes in `SessionState`, which survives the domain reload that happens when entering Play Mode.
- `Restore` runs at `RuntimeInitializeLoadType.AfterSceneLoad`, right after the Bootstrap scene's `Awake` and before any `Start`. It reads and erases the list, creates a group with `SceneGroup.CreateOutsideBuild` and loads it through `MultiSceneManager`. The restored scenes go through the same pipeline as any group: events, progress, loading screen and active scene.
- `LoadInPlayMode` uses `EditorSceneManager.LoadSceneAsyncInPlayMode`, so restored scenes do not need to be in the Build Settings.

### `Log`

All Console output goes through this class:

- `Warning` and `Error` are used only for misconfiguration or misuse.
- `Info` is marked `[Conditional("BIGHAT_MULTISCENE_VERBOSE")]`. Without that define, the compiler removes the calls *and* the evaluation of their arguments, including interpolated strings. A `Debug.Log` in a Mono development player costs about 0.06 ms and 3.7 KB of garbage per call (see [Benchmarks](benchmarks.md)).

### `AssemblyInfo`

`InternalsVisibleTo` for `BigHat.MultiScene.Editor`, `BigHat.MultiScene.Tests` and `BigHat.MultiScene.Benchmarks`. The Editor needs `PlayModeSceneRestorer` and `Log`. The tests and benchmarks need `ResetState`, `Log` and the internal switches.

## Editor

### `PlayModeBootstrapper`

An `[InitializeOnLoad]` class that makes Play Mode start from the Bootstrap scene.

- **Start scene.** `RefreshStartScene` sets `EditorSceneManager.playModeStartScene` to the first enabled scene of the Build Settings. It runs when the Editor loads, when the Build Settings change, when the option is toggled and right before entering Play Mode. With `playModeStartScene`, Unity loads that scene *instead of* the open ones. The open scenes never run `Awake` and are never loaded twice.

  The previous approach was a `RuntimeInitializeOnLoadMethod(BeforeSceneLoad)` that called `LoadSceneAsync(Bootstrap, Single)`. That method runs after the first scene is already in memory, so the Bootstrap loaded twice. This was measured in the Editor log: 316 ms + 524 ms, plus an extra `UnloadUnusedAssets`. The reference implementation sets `playModeStartScene` at runtime, which only takes effect from the second Play of an Editor session.
- **Entering Play Mode** (`ExitingEditMode`):
  1. If the active scene contains the Test Runner object (`Code-based tests runner`), the redirect is disabled for that session so Play Mode tests work.
  2. If there is no bootstrap, Play Mode starts normally and a warning is logged once per Editor session.
  3. `SaveCurrentModifiedScenesIfUserWantsTo` asks to save modified scenes, because Play Mode will load them from disk. **Cancel** aborts Play Mode.
  4. The loaded scenes other than the bootstrap are stored, with the index of the active one, through `PlayModeSceneRestorer.Store`.
- **Back in Edit Mode**, the stored list is cleared and the start scene refreshed.
- **Menu items:** *Start Play Mode From Bootstrap* (toggle) and *Set Active Scene As Bootstrap*.

### `MultiSceneUserSettings`

A `ScriptableSingleton` saved to `UserSettings/BigHat.MultiScene.asset`. It stores the *Start Play Mode From Bootstrap* toggle per user and per project. `UserSettings/` is not meant for version control, so turning the redirect off never affects the team.

### `BuildSettingsUtility`

Wraps `EditorBuildSettings.scenes`, which allocates a new array on every read. The array is cached and invalidated by `EditorBuildSettings.sceneListChanged`, so drawing many scene fields in the Inspector does not allocate. It provides `BootstrapPath` (first enabled scene), `GetState` (missing, disabled or enabled), `AddOrEnable` and `SetAsBootstrap`.

### `SceneReferenceUtility`

Shared by the drawer and the path updater:

- `Refresh` resolves the GUID to the current path and fixes the stored path if the scene was moved or renamed. If only a path is stored (references created from code), it recovers the GUID.
- `Assign` writes both values from a `SceneAsset`.

### `SceneReferenceDrawer`

The Inspector field for every `SceneReference`. It shows a `SceneAsset` object field. When the scene is missing from the Build Settings or disabled there, an **Add** or **Enable** button appears next to it. Every repaint also refreshes the path from the GUID.

### `SceneGroupEditor`

The `SceneGroup` Inspector:

- the scene list (drawn with `SceneReferenceDrawer`) and an **Active Scene** popup;
- in Edit Mode, **Open Scenes**, which opens the bootstrap plus the group with the right active scene, and **Add Scenes To Build Settings**, shown only when needed;
- in Play Mode, **Load Group**, to test transitions without code.

### `SceneGroupPathUpdater`

Two Unity callbacks in one class:

- As an `AssetPostprocessor`, it watches for moved `.unity` files and schedules `RefreshAll` with `EditorApplication.delayCall`, after the import finishes.
- As an `IPreprocessBuildWithReport`, it runs `RefreshAll` before every build.

`RefreshAll` finds every `SceneGroup` under `Assets`, refreshes each reference through `SceneReferenceUtility` and saves only the groups that changed.

## Tests

`Tests/Runtime` contains Play Mode tests that use three scenes with a `SceneProbe` component, which counts `Awake` and `Start`. `IPrebuildSetup` adds the scenes to the Build Settings for the run, and `IPostBuildCleanup` removes them afterwards. They cover:

- additive loading and active scene;
- shared scenes kept between groups, and `reload` reloading them without duplicates;
- `GroupLoaded` firing after every `Start`;
- `SceneLoaded` order and payload;
- the full order of events and transition hooks;
- the concurrent-load warning;
- monotonic progress;
- cancellation;
- the bootstrap scene never being unloaded, nor reloaded when a group lists it.

To run them in your project, add the package to `testables` in `Packages/manifest.json`:

```json
"testables": [ "com.bighat.multiscene" ]
```

## Design decisions at a glance

Numbers are Mono medians unless stated otherwise.

| Decision | Reason | Evidence |
|---|---|---|
| `playModeStartScene` instead of reloading the bootstrap at runtime | No double load and no `Awake` of the scene being edited | Editor log: 2 loads → 1; player: `Awake` 2 → 1 |
| Unity `Awaitable` instead of UniTask | Same latency, fewer allocations, no dependency | 12.16 ms both; 0.16 KB vs 1.31 KB per 300 frames |
| Own `SceneReference` instead of Eflatun | Field access instead of a dictionary lookup and string allocation; no JSON at startup; no dependency | `Path` 2 ns vs 480 ns; `Name` 1.05 µs + 84 B |
| Diff between groups, `reload` optional | Shared scenes are not reloaded | 54.5 ms vs 60.6 ms per heavy transition |
| Unload, release, then load | Old and new content are never in memory together | Peak 209 MB vs 244 MB |
| Queue all operations at once | Unity's queue keeps the order; no frames lost between stages | 10 frames vs 11 (heavy), 5 vs 6 (light) |
| `UnloadUnusedAssets` on by default | Assets of unloaded scenes are otherwise never released | Textures 22.7 MB vs 65.7 MB after three groups |
| `backgroundLoadingPriority` `High` during transitions | Fastest documented setting while loading; restored right after | Same median as Unity's default; 85% vs 67% of heavy transitions in ≤ 10 frames; `Low` one frame slower |
| Conditional verbose logging | Zero cost when disabled | 0.29 ms + 18.7 KB per transition with five `Debug.Log` |
