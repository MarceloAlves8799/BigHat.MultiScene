# Arquitetura

[Índice](index.md) · [Primeiros passos](getting-started.md) · [Benchmarks](benchmarks.md)

Esta página explica cada arquivo do pacote, na ordem em que uma transição os usa. O código não tem comentários de propósito: este documento é a explicação dele.

## Estrutura do pacote

```
com.bighat.multiscene
├── package.json                      Manifesto: nome, Unity 6000.0, sem dependências, sample
├── Runtime/                          BigHat.MultiScene.asmdef (todas as plataformas)
│   ├── SceneReference.cs             Referência serializável a uma cena
│   ├── SceneGroup.cs                 ScriptableObject com as cenas de um grupo
│   ├── ISceneTransition.cs           Gancho opcional e aguardável para telas de loading
│   ├── MultiSceneManager.cs          API pública estática
│   ├── SceneGroupLoader.cs           Algoritmo de transição e estado
│   ├── SceneBootstrap.cs             Componente que carrega o grupo inicial
│   ├── PlayModeSceneRestorer.cs      Só no Editor: reabre as cenas que você editava
│   ├── Log.cs                        Política de mensagens no Console
│   └── AssemblyInfo.cs               Internals compartilhados com Editor, testes e benchmarks
├── Editor/                           BigHat.MultiScene.Editor.asmdef (só Editor)
│   ├── PlayModeBootstrapper.cs       Inicia o Play Mode pela cena Bootstrap
│   ├── MultiSceneUserSettings.cs     Configuração do Editor por usuário
│   ├── BuildSettingsUtility.cs       Acesso em cache à lista de cenas do Build Settings
│   ├── SceneReferenceUtility.cs      Mantém GUID e caminho de uma referência sincronizados
│   ├── SceneReferenceDrawer.cs       Campo de Inspector para SceneReference
│   ├── SceneGroupEditor.cs           Inspector do SceneGroup
│   └── SceneGroupPathUpdater.cs      Corrige caminhos após mover cenas e antes de builds
├── Tests/Runtime/                    Testes de Play Mode e suas cenas
└── Samples~/Basic/                   Sample importável
```

Pastas terminadas em `~` (`Samples~`, `Documentation~`) são ignoradas pelo importador do Unity. Por isso não custam nada nos projetos que instalam o pacote.

## Runtime

### `SceneReference`

Uma struct `[Serializable]` com duas strings serializadas:

- `guid`: o GUID do asset da cena. Ele nunca muda quando a cena é movida ou renomeada, por isso o Editor o usa para encontrar a cena de novo.
- `path`: o caminho da cena, por exemplo `Assets/Scenes/Level.unity`. É o valor usado em runtime.

API pública: `Path`, `IsValid` e um construtor que recebe um caminho, para grupos criados em runtime.

**Por que não usar uma referência de cena de terceiros.** O runtime só precisa do caminho, então a struct o guarda diretamente. Ler `Path` é um acesso a campo, sem alocação.

O Eflatun.SceneReference, usado antes, reconstrói essa informação em runtime:
- carrega um mapa JSON do `Resources` no startup e o lê com Newtonsoft.Json;
- calcula `Name` com `Path.GetFileNameWithoutExtension` a cada chamada, o que custa cerca de 1 µs e 84 bytes de lixo por chamada. Aqui são nanossegundos e zero bytes (veja [Benchmarks](benchmarks.md));
- não pode ser declarado como dependência de um pacote Git, porque o Package Manager não resolve dependências Git no `package.json`.

Manter o caminho correto é trabalho do Editor:
- o `SceneReferenceUtility` atualiza o caminho a partir do GUID sempre que o campo é desenhado;
- o `SceneGroupPathUpdater` atualiza todos os grupos quando uma cena é movida, e de novo antes de toda build.

### `SceneGroup`

Um `ScriptableObject` (`Create > BigHat > MultiScene > Scene Group`) com:

- `scenes`: array de `SceneReference`;
- `activeSceneIndex`: a cena que vira ativa depois do carregamento.

A leitura é feita por `Count`, pelo indexador e por `ActiveSceneIndex`. O indexador é usado no lugar de expor o array ou um `IReadOnlyList` porque não aloca, funciona dentro de métodos `async` (ao contrário de `Span`) e não deixa quem chama alterar o asset.

`SceneGroup.Create` monta grupos em runtime. Eles recebem a flag `HideAndDontSave`. Sem ela, um objeto criado em runtime que nada referencia na hierarquia poderia ser destruído pelo `Resources.UnloadUnusedAssets` no meio de uma transição.

`CreateOutsideBuild` (interno) cria o grupo usado para restaurar as cenas abertas no Editor. Ele permite carregar cenas que não estão no Build Settings.

**Por que assets e não um enum.** Um pacote instalado via Git é somente leitura, então o usuário não conseguiria adicionar valores a um enum que vem com ele. Assets também têm tipo, podem ser arrastados para qualquer campo e podem ser criados por designers sem código.

### `ISceneTransition`

```csharp
Awaitable BeginAsync(SceneGroup target);
Awaitable EndAsync(SceneGroup target);
```

Gancho opcional registrado em `MultiSceneManager.Transition`. `BeginAsync` roda antes de qualquer cena ser tocada, por exemplo para escurecer a tela. `EndAsync` roda depois que as novas cenas carregaram e todo `Start` executou, por exemplo para clarear a tela. O loader guarda a instância registrada durante toda a transição. Se ela for um `UnityEngine.Object` destruído, é ignorada.

### `MultiSceneManager`

A API pública. É uma classe estática para que qualquer script carregue grupos sem precisar de referência a um objeto gerenciador. Ela guarda um único `SceneGroupLoader` e repassa para ele:

- `LoadAsync`, `CurrentGroup`, `IsLoading`, `Progress`, `BootstrapScene`, `Transition`, `UnloadUnusedAssets`, `LoadingPriority`;
- os quatro eventos. Eles são declarados com acessores `add`/`remove` que se inscrevem direto na instância do loader.

`ResetState` roda em `RuntimeInitializeLoadType.SubsystemRegistration`, o primeiro momento de cada sessão de Play, e troca o loader por um novo. Trocar a instância limpa estado, opções e inscritos de eventos de uma vez. É isso que torna o pacote seguro com **Enter Play Mode Options** sem domain reload, em que campos estáticos manteriam valores da sessão anterior.

### `SceneGroupLoader`

O algoritmo de transição. É interno: a API pública é o `MultiSceneManager`.

#### Estado

- `operations`: uma `List` de structs `PendingOperation` (operação, tipo, caminho, cena). É alocada uma vez e reaproveitada em todas as transições.
- `scenesToUnload` e `retainedScenes`: listas reaproveitadas, preenchidas pelo `Prepare`.
- `loadingGroup`: o grupo sendo carregado, ou `null`. `IsLoading` é `loadingGroup != null`.
- `completedSteps` e `totalSteps`, usados para calcular o `Progress`.

Duas chaves internas, `UnloadBeforeLoad` e `QueueAllOperations`, existem só para a suíte de benchmarks reproduzir as alternativas medidas. As duas são `true` no pacote.

#### Cena Bootstrap

`BootstrapScene` retorna a primeira cena da hierarquia (`SceneManager.GetSceneAt(0)`) e guarda em cache. Ela só é capturada de novo se deixar de estar carregada. Essa cena nunca é descarregada. Em builds e no Play Mode, é a Bootstrap. No Test Runner, é a cena de teste, e por isso os testes usam o loader sem quebrar o runner.

#### `LoadAsync`

1. **Validação.** `null` lança `ArgumentNullException`, e chamar fora do Play Mode lança `InvalidOperationException`. Se outra transição está rodando, a chamada gera um warning e retorna.
2. **Cancelamento.** O token é o `Application.exitCancellationToken`, que o Unity cancela quando o Play Mode termina ou a aplicação fecha. Se quem chamou passou um token, os dois são ligados. Uma transição cancelada para em silêncio, sem `GroupLoaded`.
3. **Início.** `GroupLoadStarted` é disparado e depois o `ISceneTransition.BeginAsync` é aguardado. Em seguida, o `Application.backgroundLoadingPriority` recebe o valor de `LoadingPriority` (`High` por padrão). O valor anterior é guardado e restaurado assim que as cenas carregam, e também no bloco `finally`, se a transição falhar ou for cancelada.
4. **`Prepare`** decide o que fazer antes de mudar qualquer coisa:
   - Para cada cena do grupo, `SceneManager.GetSceneByPath` diz se ela já está carregada. Uma cena carregada é *mantida* (vai para `retainedScenes`), a não ser que `reload` seja `true`. Caso contrário, ela conta como um carregamento.
   - Toda cena carregada que não é o bootstrap nem foi mantida vai para `scenesToUnload`.
   - As cenas são comparadas com `==`, que compara o `Scene.handle` delas e não aloca nada. O handle em si nunca é guardado, porque o tipo dele depende da versão do Unity: `int` até a 6000.2, `SceneHandle` a partir da 6000.3. Comparar nomes, como as versões anteriores faziam, aloca uma string nova a cada `Scene.name` e quebra quando duas cenas em pastas diferentes têm o mesmo nome.
   - A busca nas listas usa o pequeno método `Contains` em vez de `List<Scene>.Contains`, que faria boxing de cada cena comparada e geraria lixo.
   - `totalSteps` = carregamentos + descarregamentos + um passo de liberação, se a memória for liberada.
5. **Cena ativa.** Se a cena ativa atual vai ser descarregada, o bootstrap vira a cena ativa antes. Assim, objetos criados durante a transição, por exemplo por handlers de `OnDisable` ou `OnDestroy` ou pela tela de loading, vão para uma cena que continua carregada. Quando a cena ativa é mantida, nada muda, e o `SceneManager.activeSceneChanged` não dispara à toa.
6. **Enfileirar tudo.** Todas as operações são iniciadas no mesmo frame, nesta ordem:
   1. `SceneManager.UnloadSceneAsync(scene, UnloadSceneOptions.UnloadAllEmbeddedSceneObjects)` para cada cena a descarregar;
   2. `Resources.UnloadUnusedAssets()`, se ativado e se algo foi descarregado;
   3. `SceneManager.LoadSceneAsync(path, LoadSceneMode.Additive)` para cada cena que falta, na ordem do grupo.

   O Unity executa operações assíncronas de cena e de assets numa única fila, na ordem em que foram iniciadas. Enfileirar tudo de uma vez mantém a ordem que economiza memória: conteúdo antigo sai, a memória é liberada e só então o conteúdo novo entra. Também elimina os frames que o loader esperaria entre as etapas. Medido: um frame a menos por transição, ou seja 10% em grupos pesados e 20% em grupos leves.

   Se nenhuma cena bootstrap estiver carregada (Play Mode iniciado direto numa fase, com o redirecionamento desligado), a ordem passa a ser carregar, descarregar e liberar, porque o Unity não consegue descarregar a última cena carregada.
7. **`WaitAsync`.** Uma vez por frame (`Awaitable.NextFrameAsync`), cada operação pendente é verificada:
   - Quando uma operação termina, sua posição é limpa e o evento dela é disparado: `SceneUnloaded(path)` para descarregamentos e `SceneLoaded(scene)` para carregamentos.
   - `Progress` = (passos concluídos + progresso das operações em andamento) / total de passos. É real e nunca diminui.

   Para o `SceneLoaded`, a `Scene` carregada é obtida com `SceneManager.GetSceneAt(sceneCount - 1)` logo após o `LoadSceneAsync`, porque o Unity adiciona a nova cena no fim da lista. Isso dá a instância exata, mesmo quando `reload` carrega uma segunda cópia de uma cena antes de a primeira sair. O caminho de uma cena descarregada só é lido se alguém escuta `SceneUnloaded`, então o evento não custa nada quando não é usado.
8. **Finalização.**
   - A prioridade de carregamento é restaurada, o `SetActiveScene` aplica a cena ativa do grupo e o `CurrentGroup` é atualizado.
   - Mais um frame é aguardado, para que todo `Start` dos novos objetos tenha rodado.
   - O `ISceneTransition.EndAsync` é aguardado.
   - O bloco `finally` limpa as listas reaproveitadas e o `IsLoading`, e então `GroupLoaded` é disparado. Como `IsLoading` já é `false`, um handler de `GroupLoaded` pode iniciar a próxima transição, por exemplo um grupo de splash que segue para o menu.

#### Alocações

O loader só aloca o que o Unity exige: os objetos `AsyncOperation` e duas máquinas de estado assíncronas (`LoadAsync` e `WaitAsync`). As listas são reaproveitadas e os eventos são disparados sem closures. Ler `Progress` ou `IsLoading` nunca aloca. Medido: cerca de 1,2 KB de lixo por transição, contando as alocações do próprio Unity, contra 1,8 KB da versão anterior e 4,5 KB da implementação de referência.

### `SceneBootstrap`

Componente para a cena Bootstrap, com três campos:

- `initialGroup`: o grupo carregado no início.
- `unloadUnusedAssets` e `loadingPriority`: aplicados ao `MultiSceneManager` no `Awake`.

O `Start` carrega o grupo inicial, a não ser que uma transição já esteja rodando ou um grupo já esteja carregado. Isso acontece quando o Editor está restaurando as cenas que você editava. Usar `Start` em vez de `Awake` deixa todos os outros objetos da Bootstrap terminarem `Awake` e `OnEnable` primeiro, como a tela de loading que se registra como `Transition`.

### `PlayModeSceneRestorer`

Compilado só no Editor (`#if UNITY_EDITOR`). Liga a parte de Editor (que registra as cenas abertas) ao runtime (que as carrega):

- `Store` e `Clear` guardam a lista de cenas no `SessionState`, que sobrevive ao domain reload feito ao entrar no Play Mode.
- `Restore` roda em `RuntimeInitializeLoadType.AfterSceneLoad`, logo após o `Awake` da Bootstrap e antes de qualquer `Start`. Ele lê e apaga a lista, cria um grupo com `SceneGroup.CreateOutsideBuild` e o carrega pelo `MultiSceneManager`. As cenas restauradas passam pelo mesmo pipeline de qualquer grupo: eventos, progresso, tela de loading e cena ativa.
- `LoadInPlayMode` usa o `EditorSceneManager.LoadSceneAsyncInPlayMode`, então as cenas restauradas não precisam estar no Build Settings.

### `Log`

Toda saída para o Console passa por esta classe:

- `Warning` e `Error` só são usados para configuração errada ou uso indevido.
- `Info` tem `[Conditional("BIGHAT_MULTISCENE_VERBOSE")]`. Sem esse define, o compilador remove as chamadas *e* a avaliação dos argumentos, inclusive strings interpoladas. Um `Debug.Log` num player de desenvolvimento Mono custa cerca de 0,06 ms e 3,7 KB de lixo por chamada (veja [Benchmarks](benchmarks.md)).

### `AssemblyInfo`

`InternalsVisibleTo` para `BigHat.MultiScene.Editor`, `BigHat.MultiScene.Tests` e `BigHat.MultiScene.Benchmarks`. O Editor precisa de `PlayModeSceneRestorer` e `Log`. Os testes e benchmarks precisam de `ResetState`, `Log` e das chaves internas.

## Editor

### `PlayModeBootstrapper`

Classe `[InitializeOnLoad]` que faz o Play Mode começar pela cena Bootstrap.

- **Cena inicial.** `RefreshStartScene` define o `EditorSceneManager.playModeStartScene` como a primeira cena ativa do Build Settings. Ele roda quando o Editor carrega, quando o Build Settings muda, quando a opção é alternada e logo antes de entrar em Play. Com o `playModeStartScene`, o Unity carrega essa cena *no lugar* das cenas abertas. Elas nunca rodam `Awake` e nunca carregam duas vezes.

  A abordagem anterior era um `RuntimeInitializeOnLoadMethod(BeforeSceneLoad)` que chamava `LoadSceneAsync(Bootstrap, Single)`. Esse método roda quando a primeira cena já está na memória, então a Bootstrap carregava duas vezes. Isso foi medido no log do Editor: 316 ms + 524 ms, mais um `UnloadUnusedAssets` extra. A implementação de referência define o `playModeStartScene` em runtime, o que só funciona a partir do segundo Play de cada sessão do Editor.
- **Ao entrar em Play** (`ExitingEditMode`):
  1. Se a cena ativa contém o objeto do Test Runner (`Code-based tests runner`), o redirecionamento é desligado nessa sessão, para que os testes de Play Mode funcionem.
  2. Se não existe bootstrap, o Play Mode começa normalmente e um warning é registrado uma vez por sessão do Editor.
  3. `SaveCurrentModifiedScenesIfUserWantsTo` pede para salvar as cenas modificadas, porque o Play Mode vai carregá-las do disco. **Cancel** aborta o Play Mode.
  4. As cenas carregadas além do bootstrap são guardadas, com o índice da cena ativa, via `PlayModeSceneRestorer.Store`.
- **De volta ao Edit Mode**, a lista guardada é limpa e a cena inicial é atualizada.
- **Itens de menu:** *Start Play Mode From Bootstrap* (liga/desliga) e *Set Active Scene As Bootstrap*.

### `MultiSceneUserSettings`

Um `ScriptableSingleton` salvo em `UserSettings/BigHat.MultiScene.asset`. Guarda a opção *Start Play Mode From Bootstrap* por usuário e por projeto. `UserSettings/` não vai para o controle de versão, então desligar o redirecionamento nunca afeta o time.

### `BuildSettingsUtility`

Encapsula o `EditorBuildSettings.scenes`, que aloca um array novo a cada leitura. O array fica em cache e é invalidado pelo `EditorBuildSettings.sceneListChanged`, então desenhar vários campos de cena no Inspector não aloca. Oferece `BootstrapPath` (primeira cena ativa), `GetState` (ausente, desativada ou ativa), `AddOrEnable` e `SetAsBootstrap`.

### `SceneReferenceUtility`

Usado pelo drawer e pelo atualizador de caminhos:

- `Refresh` resolve o GUID para o caminho atual e corrige o caminho guardado se a cena foi movida ou renomeada. Se só existe um caminho (referências criadas por código), ele recupera o GUID.
- `Assign` grava os dois valores a partir de um `SceneAsset`.

### `SceneReferenceDrawer`

O campo de Inspector de todo `SceneReference`. Mostra um campo de objeto para `SceneAsset`. Quando a cena falta no Build Settings ou está desativada nele, aparece ao lado um botão **Add** ou **Enable**. Cada repaint também atualiza o caminho a partir do GUID.

### `SceneGroupEditor`

O Inspector do `SceneGroup`:

- a lista de cenas (desenhada com o `SceneReferenceDrawer`) e um popup **Active Scene**;
- em Edit Mode, **Open Scenes**, que abre o bootstrap e o grupo com a cena ativa certa, e **Add Scenes To Build Settings**, mostrado só quando necessário;
- em Play Mode, **Load Group**, para testar transições sem código.

### `SceneGroupPathUpdater`

Dois callbacks do Unity numa classe:

- Como `AssetPostprocessor`, observa arquivos `.unity` movidos e agenda o `RefreshAll` com `EditorApplication.delayCall`, depois que a importação termina.
- Como `IPreprocessBuildWithReport`, roda o `RefreshAll` antes de toda build.

O `RefreshAll` encontra todo `SceneGroup` em `Assets`, atualiza cada referência pelo `SceneReferenceUtility` e salva só os grupos que mudaram.

## Testes

`Tests/Runtime` contém testes de Play Mode que usam três cenas com um componente `SceneProbe`, que conta `Awake` e `Start`. O `IPrebuildSetup` adiciona as cenas ao Build Settings para a execução, e o `IPostBuildCleanup` as remove depois. Eles cobrem:

- carregamento aditivo e cena ativa;
- cenas compartilhadas mantidas entre grupos, e `reload` recarregando sem duplicar;
- `GroupLoaded` disparando depois de todo `Start`;
- ordem e conteúdo do `SceneLoaded`;
- a ordem completa de eventos e ganchos de transição;
- o warning de load simultâneo;
- progresso monotônico;
- cancelamento;
- a cena bootstrap nunca sendo descarregada, nem recarregada quando um grupo a inclui.

Para rodá-los no seu projeto, adicione o pacote em `testables` no `Packages/manifest.json`:

```json
"testables": [ "com.bighat.multiscene" ]
```

## Decisões de design em resumo

Os números são medianas em Mono, salvo indicação.

| Decisão | Motivo | Evidência |
|---|---|---|
| `playModeStartScene` em vez de recarregar o bootstrap em runtime | Sem carga dupla e sem `Awake` da cena em edição | Log do Editor: 2 cargas → 1; player: `Awake` 2 → 1 |
| `Awaitable` do Unity em vez de UniTask | Mesma latência, menos alocação, sem dependência | 12,16 ms nos dois; 0,16 KB contra 1,31 KB por 300 frames |
| `SceneReference` próprio em vez do Eflatun | Acesso a campo em vez de busca em dicionário e alocação de string; sem JSON no startup; sem dependência | `Path` 2 ns contra 480 ns; `Name` 1,05 µs + 84 B |
| Diff entre grupos, `reload` opcional | Cenas compartilhadas não são recarregadas | 54,5 ms contra 60,6 ms por transição pesada |
| Descarregar, liberar e só então carregar | Conteúdo antigo e novo nunca juntos na memória | Pico de 209 MB contra 244 MB |
| Enfileirar todas as operações de uma vez | A fila do Unity mantém a ordem; nenhum frame perdido entre etapas | 10 frames contra 11 (pesado), 5 contra 6 (leve) |
| `UnloadUnusedAssets` ligado por padrão | Sem ele, os assets de cenas descarregadas nunca são liberados | Texturas: 22,7 MB contra 65,7 MB após três grupos |
| `backgroundLoadingPriority` em `High` durante as transições | Configuração mais rápida documentada para loading; restaurada logo depois | Mesma mediana do padrão do Unity; 85% contra 67% das transições pesadas em ≤ 10 frames; `Low` um frame mais lento |
| Log detalhado condicional | Custo zero quando desligado | 0,29 ms + 18,7 KB por transição com cinco `Debug.Log` |
