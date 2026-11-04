# BigHat MultiScene

Additive multi-scene architecture for Unity 6. A persistent **Bootstrap** scene is always the entry point, in builds and when you press Play in the Editor. The rest of the game is loaded and unloaded additively, in **scene groups**.

[Português](../pt-BR/index.md)

## Pages

- [Getting started](getting-started.md): installation, setup, loading groups, loading screens, events, Play Mode, memory, API reference, sample.
- [Architecture](architecture.md): part-by-part explanation of every file and of the transition algorithm, with the reasons behind each decision.
- [Benchmarks](benchmarks.md): methodology, results in Mono and IL2CPP, and the decisions they support.

## In one minute

```csharp
using BigHat.MultiScene;
using UnityEngine;

public sealed class LevelSelect : MonoBehaviour
{
    [SerializeField] private SceneGroup level;

    public async void Play()
    {
        await MultiSceneManager.LoadAsync(level);
    }
}
```

1. Put your Bootstrap scene at index 0 of the Build Settings (**Tools > BigHat > MultiScene > Set Active Scene As Bootstrap**).
2. Create scene groups (**Create > BigHat > MultiScene > Scene Group**).
3. Add **Scene Bootstrap** to the Bootstrap scene and assign the initial group.
4. Press Play from any scene.
