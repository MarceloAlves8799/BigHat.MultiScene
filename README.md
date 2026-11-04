# BigHat MultiScene

Additive multi-scene architecture for Unity 6. A persistent **Bootstrap** scene is always the entry point, in builds and when you press Play in the Editor. The rest of the game is loaded and unloaded additively, in **scene groups**.

[Leia em português](README.pt-BR.md)

## Features

- **Play from anywhere.** Pressing Play always starts from the Bootstrap scene, loaded once, and then reopens additively the scenes you were editing.
- **Scene groups as assets.** Drag them into any field. No enums, no strings.
- **Diff-based transitions.** Scenes shared by two groups stay loaded. Only what changes is unloaded and loaded.
- **Memory-aware.** Assets of unloaded scenes are released once per transition, before the new content loads.
- **Real progress and honest events.** Progress from 0 to 1 that never allocates, and events that fire only after the work has finished, including every `Start`.
- **Loading screens.** An optional awaitable hook for fades and loading screens.
- **Quiet.** Nothing is written to the Console unless something is misconfigured.
- **No dependencies.** Built on Unity 6 `Awaitable`, about 20 KB in a build.

## Requirements

Unity **6000.0** or newer.

## Installation

In **Window > Package Manager**, click **+ > Add package from git URL...** and paste:

```
https://github.com/MarceloAlves8799/BigHat.MultiScene.git#v1.0.0
```

## Quick start

1. Open your Bootstrap scene and run **Tools > BigHat > MultiScene > Set Active Scene As Bootstrap**.
2. Create scene groups with **Assets > Create > BigHat > MultiScene > Scene Group**.
3. Add the **Scene Bootstrap** component to the Bootstrap scene and assign the initial group.
4. Load groups from code:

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

Import the **Basic Setup** sample from the Package Manager for a complete example with a fading loading screen.

## Documentation

- [Getting started](Documentation~/en/getting-started.md)
- [Architecture](Documentation~/en/architecture.md): part-by-part explanation of the code
- [Benchmarks](Documentation~/en/benchmarks.md)

## Benchmarks at a glance

Development build, Mono, Windows, groups of about 30 MB each. Full methodology, IL2CPP results and raw data are in [Benchmarks](Documentation~/en/benchmarks.md).

| | This package | Previous version | Reference implementation |
|---|---|---|---|
| Bootstrap loads when pressing Play | 1 | 2 | 1 (from the 2nd Play) |
| Heavy transition | 54.5 ms | 36.6 ms ¹ | 212.2 ms |
| Texture memory after visiting three groups | 22.7 MB | 65.7 MB | 44.2 MB |
| Light transition (time / frames) | 24.2 ms / 5 | 18.2 ms / 4 ¹ | 212.2 ms / 36 |
| Garbage per light transition | 1.3 KB | 1.8 KB | 4.5 KB |
| Dependencies | none | UniTask, Eflatun.SceneReference, Newtonsoft.Json | Eflatun.SceneReference, Addressables |

¹ The previous version is faster only because it never releases the memory of unloaded scenes. With the same policy (`UnloadUnusedAssets = false`) the package takes 36.7 ms and 18.2 ms, while also keeping shared scenes, setting the active scene and waiting for every `Start`.

## License

[MIT](LICENSE.md) © Marcelo Alves
