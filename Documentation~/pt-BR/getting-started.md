# Primeiros passos

[Índice](index.md) · [Arquitetura](architecture.md) · [Benchmarks](benchmarks.md)

## Requisitos

- Unity **6000.0** ou mais recente.
- Nenhum outro pacote é necessário. O sample Basic usa o uGUI (`com.unity.ugui`), que já vem em todos os templates do Unity 6.

## Instalação

1. Abra **Window > Package Manager**.
2. Clique em **+ > Add package from git URL...**
3. Cole a URL e confirme:

```
https://github.com/MarceloAlves8799/BigHat.MultiScene.git#v1.0.0
```

O sufixo `#v1.0.0` fixa a versão. Sem ele, o pacote acompanha sempre o último commit da branch padrão.

## Ideia central

O jogo é formado por uma cena **Bootstrap** e várias cenas de conteúdo:

- A **Bootstrap** é a primeira cena do Build Settings (índice 0). Ela é carregada uma vez e nunca é descarregada. É o lugar de tudo que precisa viver durante a sessão inteira: serviços, áudio, tela de loading, `EventSystem`, câmeras persistentes.
- As cenas de conteúdo são organizadas em **grupos de cenas**. Um grupo é uma lista de cenas carregadas juntas, por exemplo `Menu + UI Compartilhada` ou `Fase 1 + Iluminação da Fase 1 + HUD + UI Compartilhada`.
- Carregar um grupo descarrega toda cena de conteúdo que o novo grupo não usa e libera a memória que elas ocupavam. Depois carrega só as cenas que faltam e define a cena ativa do grupo.

```
Bootstrap (sempre carregada)
├── Grupo "Menu":   Menu, SharedUI
└── Grupo "Level":  Level, HUD, SharedUI   ← SharedUI continua carregada na troca
```

## Configuração em cinco passos

### 1. Cena Bootstrap

Crie uma cena para o bootstrap (por exemplo `Bootstrap.unity`), abra-a e use **Tools > BigHat > MultiScene > Set Active Scene As Bootstrap**. Isso a coloca no índice 0 do Build Settings, que é a cena com que o Unity inicia toda build.

A partir daí, apertar **Play** no Editor sempre começa por essa cena, qualquer que seja a cena aberta (veja [Play Mode](#play-mode-no-editor)).

### 2. Grupos de cenas

Crie um grupo em **Assets > Create > BigHat > MultiScene > Scene Group** e arraste as cenas para a lista.

- **Active Scene** escolhe a cena que vira a cena ativa depois que o grupo carrega. A cena ativa controla a iluminação (skybox, ambiente, fog) e recebe todo objeto criado com `Instantiate` sem pai.
- Uma cena que falta no Build Settings, ou que está desativada nele, mostra um botão **Add**/**Enable** ao lado. O inspector também oferece **Add Scenes To Build Settings** para o grupo inteiro.
- **Open Scenes** abre no Editor a Bootstrap e todas as cenas do grupo, com a cena ativa correta, para você editar o grupo como ele vai ficar no jogo.

### 3. Grupo inicial

Adicione o componente **Scene Bootstrap** (`Add Component > BigHat > MultiScene > Scene Bootstrap`) a qualquer objeto da cena Bootstrap e defina o **Initial Group**. Ele carrega esse grupo quando o jogo começa.

O componente também expõe duas opções, aplicadas ao `MultiSceneManager` no `Awake`:

- **Unload Unused Assets**, ligado por padrão (veja [Memória](#memória)).
- **Loading Priority**, `High` por padrão (veja [Prioridade de carregamento](#prioridade-de-carregamento)).

### 4. Carregando grupos por código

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

`LoadAsync` retorna um `Awaitable` do Unity. Ele pode ser aguardado em métodos `async` ou usado em corrotinas (`yield return MultiSceneManager.LoadAsync(level);`).

Passe `reload: true` para descarregar e carregar de novo todas as cenas do grupo, inclusive as que já estão carregadas:

```csharp
await MultiSceneManager.LoadAsync(level, reload: true);
```

Só uma transição roda por vez. Uma chamada a `LoadAsync` feita enquanto outro grupo carrega é ignorada e gera um único warning.

### 5. Tela de loading

Há duas formas de reagir às transições, e as duas podem ser combinadas.

**Eventos e progresso**, para UI instantânea:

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

**`ISceneTransition`**, para transições que levam tempo, como fades. O loader aguarda o `BeginAsync` antes de mexer em qualquer cena e o `EndAsync` depois que as novas cenas já estão rodando:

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

Mantenha a tela de loading na cena Bootstrap, para que ela nunca seja descarregada no meio de uma transição. O sample Basic traz uma tela de loading completa, com fade.

## Eventos

Cada evento dispara só depois que o trabalho que ele descreve terminou.

| Evento | Quando dispara |
|---|---|
| `GroupLoadStarted(SceneGroup)` | Uma transição começa, antes do `ISceneTransition.BeginAsync`. |
| `SceneUnloaded(string path)` | Uma cena foi completamente descarregada. |
| `SceneLoaded(Scene)` | Uma cena foi carregada e ativada: `Awake` e `OnEnable` dos objetos dela já rodaram. |
| `GroupLoaded(SceneGroup)` | Tudo terminou: todas as cenas estão carregadas, a cena ativa está definida, todo `Start` dos novos objetos rodou e o `ISceneTransition.EndAsync` terminou. `IsLoading` já é `false`, então um handler pode iniciar outra transição. |

## Play Mode no Editor

Quando você aperta **Play**:

1. As cenas abertas são registradas, e o Unity inicia o Play Mode pela cena Bootstrap no lugar delas. A Bootstrap é carregada uma única vez.
2. Logo depois que a Bootstrap carrega, as cenas registradas são carregadas de forma **aditiva**, e a cena que estava ativa no Editor vira a cena ativa. Elas carregam mesmo se não estiverem no Build Settings.
3. Se só a Bootstrap estava aberta, nada é restaurado e o **Scene Bootstrap** carrega o grupo inicial, exatamente como numa build.

Se você carrega o primeiro grupo pelo seu próprio código, em vez do **Scene Bootstrap**, faça isso no `Start` e pule a chamada quando `MultiSceneManager.IsLoading` já for `true`. Isso significa que o Editor está restaurando as suas cenas.

Como agora o Play Mode carrega as cenas do disco, o Unity pede para salvar as cenas modificadas antes de entrar em Play. Escolher **Cancel** mantém o Editor em Edit Mode.

Para editar e testar um grupo inteiro, abra-o com o botão **Open Scenes** do grupo e aperte Play. A Bootstrap carrega primeiro e as cenas do grupo são reabertas por cima dela.

O redirecionamento pode ser desligado por usuário em **Tools > BigHat > MultiScene > Start Play Mode From Bootstrap**. A escolha fica em `UserSettings/` e não vai para o controle de versão. Testes de Play Mode iniciados pelo Test Runner nunca são redirecionados.

## Memória

Descarregar uma cena no Unity não libera as texturas, meshes e áudios que ela usava. Eles ficam na memória até `Resources.UnloadUnusedAssets` rodar ou até uma cena ser carregada em modo `Single`. Uma arquitetura aditiva nunca carrega em modo `Single`. Sem esse passo, todo grupo visitado fica na memória.

Com **Unload Unused Assets** ligado (padrão), cada transição que descarrega cenas:

- descarrega com `UnloadSceneOptions.UnloadAllEmbeddedSceneObjects`;
- roda `Resources.UnloadUnusedAssets` uma vez, depois dos descarregamentos e antes das novas cenas. Assim o conteúdo antigo e o novo nunca ficam na memória ao mesmo tempo.

Nos benchmarks, isso mantém a memória de texturas no tamanho do grupo atual. Sem a liberação, ela quase triplica depois de três grupos (veja [Benchmarks](benchmarks.md)). Desligue só se as suas transições precisam ser as mais curtas possíveis e você gerencia a memória por conta própria:

```csharp
MultiSceneManager.UnloadUnusedAssets = false;
```

## Prioridade de carregamento

O `Application.backgroundLoadingPriority` limita quanto tempo por frame o Unity gasta integrando dados carregados no main thread. O padrão do Unity é `BelowNormal`. Durante uma transição, o pacote usa o valor de `MultiSceneManager.LoadingPriority`, que é `High` por padrão, e restaura o valor anterior assim que as cenas carregam. Nos benchmarks, `High` e o padrão do Unity ficaram dentro do ruído um do outro, mais transições pesadas terminaram um frame antes com `High`, e `Low` foi um frame mais lento. A configuração não tem efeito no Editor, só nos players.

```csharp
MultiSceneManager.LoadingPriority = ThreadPriority.Normal;
```

## Referência da API

| Membro | Descrição |
|---|---|
| `MultiSceneManager.LoadAsync(SceneGroup group, bool reload = false, CancellationToken token = default)` | Carrega um grupo. Cancelar o token, ou sair do Play Mode, interrompe a transição sem disparar `GroupLoaded`. |
| `MultiSceneManager.CurrentGroup` | Grupo cujas cenas estão carregadas. |
| `MultiSceneManager.IsLoading` | `true` enquanto uma transição roda. |
| `MultiSceneManager.Progress` | Progresso real da transição atual, de 0 a 1. Ler nunca aloca. |
| `MultiSceneManager.BootstrapScene` | A cena persistente (a primeira cena carregada). Útil com `SceneManager.MoveGameObjectToScene` para manter objetos criados em runtime vivos entre grupos. |
| `MultiSceneManager.Transition` | `ISceneTransition` opcional, aguardado no começo e no fim de toda transição. |
| `MultiSceneManager.UnloadUnusedAssets` | Libera assets não usados uma vez por transição. Padrão `true`. |
| `MultiSceneManager.LoadingPriority` | `Application.backgroundLoadingPriority` usado enquanto as cenas carregam. Padrão `ThreadPriority.High`. |
| `SceneGroup.Create(string name, SceneReference[] scenes, int activeSceneIndex = 0)` | Cria um grupo em runtime, para conteúdo procedural ou mods. |
| `new SceneReference(string path)` | Cria uma referência de cena a partir do caminho, em runtime. |

## Mensagens no Console

O pacote fica em silêncio quando tudo está configurado corretamente. Ele só escreve:

- um warning quando `LoadAsync` é chamado durante outra transição;
- um erro quando um grupo tem uma posição de cena vazia;
- um warning, uma vez por sessão do Editor, quando o Build Settings não tem cena ativa para iniciar o Play Mode.

Os erros do próprio Unity continuam aparecendo, por exemplo quando um grupo referencia uma cena que não está no Build Settings.

Para depurar, adicione `BIGHAT_MULTISCENE_VERBOSE` em **Project Settings > Player > Scripting Define Symbols**. Assim o início, o fim e a duração de cada transição vão para o log. Sem o símbolo, essas chamadas são removidas pelo compilador e não custam nada.

## Sample

Importe o **Basic Setup** na página do pacote no Package Manager. Ele contém:

- `Bootstrap`, com o **Scene Bootstrap** e uma tela de loading com fade que implementa `ISceneTransition`;
- os grupos `Menu` e `Level`, que compartilham a cena `Shared`;
- um pequeno menu na tela (em `Shared`) para trocar de grupo e recarregar com `reload: true`. O cronômetro mostrado prova que `Shared` não é recarregada entre grupos.

Depois de importar:
1. Abra a cena `Bootstrap` do sample.
2. Use **Set Active Scene As Bootstrap**.
3. Clique em **Add Scenes To Build Settings** nos dois grupos.
4. Aperte Play.
