# Getting started

[Index](index.md) · [Architecture](architecture.md) · [Benchmarks](benchmarks.md)

## Requirements

- Unity **6000.0** or newer.
- No other package is required. The Basic sample uses uGUI (`com.unity.ugui`), which every Unity 6 template already includes.

## Installation

1. Open **Window > Package Manager**.
2. Click **+ > Add package from git URL...**
3. Paste the URL and confirm:

```
https://github.com/MarceloAlves8799/BigHat.MultiScene.git#v1.0.1
```

The `#v1.0.1` suffix pins the version. Remove it to always follow the latest commit of the default branch.

## Core idea

The game is made of one **Bootstrap** scene and many content scenes:

- The **Bootstrap** scene is the first scene of the Build Settings (index 0). It is loaded once and never unloaded. It is the place for everything that must live for the whole session: services, audio, the loading screen, the `EventSystem`, persistent cameras.
- Content scenes are organised in **scene groups**. A group is a list of scenes that are loaded together, for example `Menu + Shared UI` or `Level 1 + Level 1 Lighting + HUD + Shared UI`.
- Loading a group unloads every content scene that the new group does not use, releases the memory they held, loads only the missing scenes and sets the group's active scene.

```
Bootstrap (always loaded)
├── Group "Menu":   Menu, SharedUI
└── Group "Level":  Level, HUD, SharedUI   ← SharedUI stays loaded when switching
```

## Setup in five steps

### 1. Bootstrap scene

Create a scene for the bootstrap (for example `Bootstrap.unity`), open it and run **Tools > BigHat > MultiScene > Set Active Scene As Bootstrap**. This puts it at index 0 of the Build Settings, which is the scene Unity starts every build with.

From now on, pressing **Play** in the Editor always starts from this scene, whatever scene you have open (see [Play Mode](#play-mode-in-the-editor)).

### 2. Scene groups

Create a group with **Assets > Create > BigHat > MultiScene > Scene Group**, then drag scenes into its list.

- **Active Scene** selects the scene that becomes the active scene after the group loads. The active scene owns the lighting settings (skybox, ambient, fog) and receives every object created with `Instantiate` without a parent.
- A scene that is missing or disabled in the Build Settings shows an **Add**/**Enable** button next to it, and the inspector offers **Add Scenes To Build Settings** for the whole group.
- **Open Scenes** opens the Bootstrap scene and every scene of the group in the Editor, with the right active scene, so you can edit the group as it will look in game.

### 3. Initial group

Add the **Scene Bootstrap** component (`Add Component > BigHat > MultiScene > Scene Bootstrap`) to any object of the Bootstrap scene and assign the **Initial Group**. It loads that group when the game starts.

The component also exposes two options, applied to `MultiSceneManager` in `Awake`:

- **Unload Unused Assets**, enabled by default (see [Memory](#memory)).
- **Loading Priority**, `High` by default (see [Loading priority](#loading-priority)).

### 4. Loading groups from code

```csharp
using BigHat.MultiScene;
using UnityEngine;

public sealed class MainMenu : MonoBehaviour
{
    [SerializeField] private SceneGroup level;

    public async void Play()
    {
        await MultiSceneManager.LoadAsync(level);
    }
}
```

`LoadAsync` returns a Unity `Awaitable`, so it can be awaited from `async` methods or yielded from coroutines (`yield return MultiSceneManager.LoadAsync(level);`).

Pass `reload: true` to unload and load again every scene of the group, including scenes that are already loaded:

```csharp
await MultiSceneManager.LoadAsync(level, reload: true);
```

Only one transition runs at a time. A `LoadAsync` call made while another group is loading is ignored and logs a single warning.

### 5. Loading screen

There are two ways to react to transitions, and both can be combined.

**Events and progress**, for instant UI:

```csharp
private void OnEnable()
{
    MultiSceneManager.GroupLoadStarted += Show;
    MultiSceneManager.GroupLoaded += Hide;
}

private void Update()
{
    if (MultiSceneManager.IsLoading)
    {
        bar.fillAmount = MultiSceneManager.Progress;
    }
}
```

**`ISceneTransition`**, for transitions that need time, such as fades. The loader awaits `BeginAsync` before it touches any scene and `EndAsync` after the new scenes are running:

```csharp
public sealed class Fade : MonoBehaviour, ISceneTransition
{
    private void OnEnable() => MultiSceneManager.Transition = this;

    public async Awaitable BeginAsync(SceneGroup target)
    {
        await FadeToBlackAsync();
    }

    public async Awaitable EndAsync(SceneGroup target)
    {
        await FadeFromBlackAsync();
    }
}
```

Keep the loading screen in the Bootstrap scene so it is never unloaded during a transition. The Basic sample contains a complete fading loading screen.

## Events

Every event fires only after the work it describes has finished.

| Event | When it fires |
|---|---|
| `GroupLoadStarted(SceneGroup)` | A transition starts, before `ISceneTransition.BeginAsync`. |
| `SceneUnloaded(string path)` | A scene has been completely unloaded. |
| `SceneLoaded(Scene)` | A scene has been loaded and activated: `Awake` and `OnEnable` of its objects have run. |
| `GroupLoaded(SceneGroup)` | Everything is done: all scenes are loaded, the active scene is set, every `Start` of the new objects has run and `ISceneTransition.EndAsync` has finished. `IsLoading` is already `false`, so a handler can start another transition. |

## Play Mode in the Editor

When you press **Play**:

1. The scenes you have open are recorded, and Unity starts Play Mode from the Bootstrap scene instead of them. The Bootstrap scene is loaded only once.
2. Right after the Bootstrap scene loads, the recorded scenes are loaded **additively**, and the scene that was active in the Editor becomes the active scene. They are loaded even if they are not in the Build Settings.
3. If only the Bootstrap scene was open, nothing is restored and **Scene Bootstrap** loads the initial group, exactly like a build.

If you load the first group from your own code instead of **Scene Bootstrap**, do it in `Start` and skip it when `MultiSceneManager.IsLoading` is already `true`: that means the Editor is restoring your scenes.

Because Play Mode now loads scenes from disk, Unity asks you to save modified scenes before entering Play Mode. Choosing **Cancel** stays in Edit Mode.

To edit and test a whole group, open it with the group's **Open Scenes** button and press Play: the Bootstrap scene loads first and the group's scenes are reopened on top of it.

The redirect can be turned off per user with **Tools > BigHat > MultiScene > Start Play Mode From Bootstrap**. The choice is stored in `UserSettings/`, so it is not shared through version control. Play Mode tests started from the Test Runner are never redirected.

## Memory

Unloading a scene in Unity does not release the textures, meshes and audio it used: they stay in memory until `Resources.UnloadUnusedAssets` runs or a scene is loaded in `Single` mode. An additive architecture never loads in `Single` mode, so without this step every group you visit stays in memory.

With **Unload Unused Assets** enabled (default), each transition that unloads scenes:

- unloads them with `UnloadSceneOptions.UnloadAllEmbeddedSceneObjects`;
- runs `Resources.UnloadUnusedAssets` once, after the unloads and before the new scenes load, so the old and new content are never in memory at the same time.

In the benchmarks this keeps texture memory at the size of the current group, while keeping unused assets almost triples it after three groups (see [Benchmarks](benchmarks.md)). Disable it only if your transitions must be as short as possible and you manage memory yourself:

```csharp
MultiSceneManager.UnloadUnusedAssets = false;
```

## Loading priority

`Application.backgroundLoadingPriority` limits how long Unity integrates loaded data on the main thread each frame. Unity's default is `BelowNormal`. During a transition the package sets it to `MultiSceneManager.LoadingPriority`, which is `High` by default, and restores the previous value as soon as the scenes are loaded. In the benchmarks `High` and Unity's default stayed within noise of each other, more heavy transitions finished one frame earlier with `High`, and `Low` was one frame slower. The setting has no effect in the Editor, only in players.

```csharp
MultiSceneManager.LoadingPriority = ThreadPriority.Normal;
```

## Scripting reference

| Member | Description |
|---|---|
| `MultiSceneManager.LoadAsync(SceneGroup group, bool reload = false, CancellationToken token = default)` | Loads a group. Cancelling the token, or leaving Play Mode, stops the transition without raising `GroupLoaded`. |
| `MultiSceneManager.CurrentGroup` | Group whose scenes are currently loaded. |
| `MultiSceneManager.IsLoading` | `true` while a transition runs. |
| `MultiSceneManager.Progress` | Real progress of the current transition, from 0 to 1. Reading it never allocates. |
| `MultiSceneManager.BootstrapScene` | The persistent scene (the first loaded scene). Useful with `SceneManager.MoveGameObjectToScene` to keep runtime objects alive across groups. |
| `MultiSceneManager.Transition` | Optional `ISceneTransition` awaited at the beginning and end of every transition. |
| `MultiSceneManager.UnloadUnusedAssets` | Releases unused assets once per transition. Default `true`. |
| `MultiSceneManager.LoadingPriority` | `Application.backgroundLoadingPriority` used while scenes load. Default `ThreadPriority.High`. |
| `SceneGroup.Create(string name, SceneReference[] scenes, int activeSceneIndex = 0)` | Creates a group at runtime, for procedural content or mods. |
| `new SceneReference(string path)` | Creates a scene reference from a scene path at runtime. |

## Console messages

The package is silent when everything is configured correctly. It only writes:

- a warning when `LoadAsync` is called during another transition;
- an error when a group contains an empty scene slot;
- a warning, once per Editor session, when the Build Settings have no enabled scene to start Play Mode from.

Unity's own errors still appear, for example when a group references a scene that is not in the Build Settings.

For debugging, add `BIGHAT_MULTISCENE_VERBOSE` to **Project Settings > Player > Scripting Define Symbols** to log the start, end and duration of every transition. Without the symbol these calls are removed by the compiler and cost nothing.

## Sample

Import **Basic Setup** from the package page in the Package Manager. It contains:

- `Bootstrap` with **Scene Bootstrap** and a fading loading screen that implements `ISceneTransition`;
- `Menu` and `Level` groups that share the `Shared` scene;
- a small on-screen menu (in `Shared`) to switch groups and to reload with `reload: true`. The timer it shows proves that `Shared` is not reloaded between groups.

After importing, open the sample's `Bootstrap` scene, run **Set Active Scene As Bootstrap**, click **Add Scenes To Build Settings** on both groups and press Play.
