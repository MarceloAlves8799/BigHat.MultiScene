# BigHat MultiScene

Arquitetura multi-cena aditiva para Unity 6. Uma cena **Bootstrap** persistente é sempre o ponto de entrada, nas builds e ao apertar Play no Editor. O resto do jogo é carregado e descarregado de forma aditiva, em **grupos de cenas**.

[Read in English](README.md)

## Recursos

- **Play de qualquer lugar.** Apertar Play sempre começa pela cena Bootstrap, carregada uma única vez, e depois reabre de forma aditiva as cenas que você estava editando.
- **Grupos de cenas como assets.** Arraste-os para qualquer campo. Sem enums e sem strings.
- **Transições por diferença.** Cenas compartilhadas entre dois grupos continuam carregadas. Só o que muda é descarregado e carregado.
- **Cuidado com a memória.** Os assets das cenas descarregadas são liberados uma vez por transição, antes do conteúdo novo carregar.
- **Progresso real e eventos confiáveis.** Progresso de 0 a 1 que nunca aloca, e eventos que só disparam quando o trabalho terminou, inclusive todo `Start`.
- **Telas de loading.** Um gancho aguardável opcional para fades e telas de loading.
- **Silencioso.** Nada é escrito no Console, a não ser que algo esteja mal configurado.
- **Sem dependências.** Construído sobre o `Awaitable` do Unity 6, com cerca de 20 KB numa build.

## Requisitos

Unity **6000.0** ou mais recente.

## Instalação

Em **Window > Package Manager**, clique em **+ > Add package from git URL...** e cole:

```
https://github.com/MarceloAlves8799/BigHat.MultiScene.git#v1.0.1
```

## Início rápido

1. Abra a sua cena Bootstrap e use **Tools > BigHat > MultiScene > Set Active Scene As Bootstrap**.
2. Crie grupos de cenas em **Assets > Create > BigHat > MultiScene > Scene Group**.
3. Adicione o componente **Scene Bootstrap** na cena Bootstrap e defina o grupo inicial.
4. Carregue grupos por código:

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

Importe o sample **Basic Setup** pelo Package Manager para ter um exemplo completo, com tela de loading com fade.

## Documentação

- [Primeiros passos](Documentation~/pt-BR/getting-started.md)
- [Arquitetura](Documentation~/pt-BR/architecture.md): explicação do código parte por parte
- [Benchmarks](Documentation~/pt-BR/benchmarks.md)

## Benchmarks em resumo

Build de desenvolvimento, Mono, Windows, grupos de cerca de 30 MB cada. A metodologia completa, os resultados em IL2CPP e os dados brutos estão em [Benchmarks](Documentation~/pt-BR/benchmarks.md).

| | Este pacote | Versão anterior | Implementação de referência |
|---|---|---|---|
| Cargas da Bootstrap ao apertar Play | 1 | 2 | 1 (a partir do 2º Play) |
| Transição pesada | 54,5 ms | 36,6 ms ¹ | 212,2 ms |
| Memória de texturas após visitar três grupos | 22,7 MB | 65,7 MB | 44,2 MB |
| Transição leve (tempo / frames) | 24,2 ms / 5 | 18,2 ms / 4 ¹ | 212,2 ms / 36 |
| Lixo por transição leve | 1,3 KB | 1,8 KB | 4,5 KB |
| Dependências | nenhuma | UniTask, Eflatun.SceneReference, Newtonsoft.Json | Eflatun.SceneReference, Addressables |

¹ A versão anterior só é mais rápida porque nunca libera a memória das cenas descarregadas. Com a mesma política (`UnloadUnusedAssets = false`), o pacote leva 36,7 ms e 18,2 ms, e ainda mantém as cenas compartilhadas, define a cena ativa e espera todo `Start`.

## Licença

[MIT](LICENSE.md) © Marcelo Alves
