# BigHat MultiScene

Arquitetura multi-cena aditiva para Unity 6. Uma cena **Bootstrap** persistente é sempre o ponto de entrada, nas builds e ao apertar Play no Editor. O resto do jogo é carregado e descarregado de forma aditiva, em **grupos de cenas**.

[English](../en/index.md)

## Páginas

- [Primeiros passos](getting-started.md): instalação, configuração, carregamento de grupos, telas de loading, eventos, Play Mode, memória, referência da API e sample.
- [Arquitetura](architecture.md): explicação parte por parte de cada arquivo e do algoritmo de transição, com o motivo de cada decisão.
- [Benchmarks](benchmarks.md): metodologia, resultados em Mono e IL2CPP e as decisões que eles sustentam.

## Em um minuto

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

1. Coloque a cena Bootstrap no índice 0 do Build Settings (**Tools > BigHat > MultiScene > Set Active Scene As Bootstrap**).
2. Crie grupos de cenas (**Create > BigHat > MultiScene > Scene Group**).
3. Adicione o **Scene Bootstrap** na cena Bootstrap e defina o grupo inicial.
4. Aperte Play a partir de qualquer cena.
