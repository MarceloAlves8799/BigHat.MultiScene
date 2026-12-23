# Benchmarks

[Índice](index.md) · [Primeiros passos](getting-started.md) · [Arquitetura](architecture.md)

Toda decisão em [Arquitetura](architecture.md#decisões-de-design-em-resumo) foi tomada a partir das medições desta página. Elas comparam o pacote com as duas implementações que ele substitui:

- **Versão anterior**: o protótipo original do BigHat (UniTask, Eflatun.SceneReference, cenas comparadas por nome, sem `UnloadUnusedAssets`).
- **Implementação de referência**: o gerenciamento de cenas do repositório *Unity Inventory System*, do Git Amend, sem o caminho de Addressables (polling com `Task.Delay(100)`, LINQ, Eflatun.SceneReference).

A suíte de benchmarks fica no projeto de desenvolvimento, não no pacote, então não acrescenta nada aos projetos que o instalam. Veja [Como reproduzir](#como-reproduzir).

## Ambiente

| | |
|---|---|
| Unity | 6000.3.11f1 |
| Build | Windows 64-bit, build de **desenvolvimento** (necessária para os contadores do Profiler), Mono e IL2CPP |
| Máquina | AMD Ryzen 9 5950X (16 núcleos), NVIDIA GeForce RTX 3070 Ti, 32 GB de RAM, Windows 11 |
| Monitor | 164 Hz com VSync, então um frame dura cerca de 6,1 ms |

## Conteúdo

Gerado por `Tools > BigHat > MultiScene > Benchmarks > Generate Content` e `Generate Extra Content`:

| Cena | Conteúdo | Objetivo |
|---|---|---|
| `Heavy_A`, `Heavy_B`, `Heavy_C` | 4 texturas 2048² BC3 com mipmaps, 4 meshes de 40.401 vértices, 3.000 GameObjects com `MeshFilter` + `MeshRenderer` (um em cada seis com script). Cerca de 22,7 MB de texturas e 6,8 MB de meshes cada. | Fase realista |
| `Shared` | 200 objetos e uma textura 512² | Cena compartilhada por todos os grupos pesados |
| `Dense_A`, `Dense_B` | 20.000 GameObjects com um script que roda `Awake` | Estresse da integração no main thread |
| `Tiny`, `Tiny_B` | Um GameObject | Isola o custo do próprio framework |

Grupos: `Bench_A/B/C` = cena pesada + `Shared`; `Dense_A/B`; `Tiny_A/B`.

## Método

- Cada suíte roda num processo de player próprio. Todo cenário começa com um ciclo de aquecimento que não é medido, assim o cache de arquivos do sistema operacional fica quente e todos os cenários partem do mesmo estado.
- Um cenário faz 12 transições em ciclo (A → B → C → A …), e cada suíte roda duas vezes, o que dá 24 amostras por cenário. As tabelas mostram a mediana e o percentil 95.
- **Tempo**: `Stopwatch` da chamada de `LoadAsync` até ela terminar. No pacote, isso inclui o frame que garante que todo `Start` rodou.
- **Frames**: frames ocupados pela transição.
- **Maior frame**: o frame mais longo durante a transição.
- **GC**: soma do contador `GC Allocated In Frame` do Profiler nos frames da transição.
- **Memória**: pico de `Total Used Memory` durante a transição; `Texture Memory` e `Mesh Memory` depois dela.
- Entre cenários, todas as cenas de conteúdo são descarregadas e `Resources.UnloadUnusedAssets` e `GC.Collect` rodam, para a memória partir da mesma base.

## Resultados

Os valores são medianas, no formato **Mono / IL2CPP**. As transições pesadas alternam entre `Bench_A`, `Bench_B` e `Bench_C`, que compartilham a cena `Shared`. As tabelas completas estão em [Dados brutos](#dados-brutos).

### 1. Entrada no Play Mode: `playModeStartScene` contra recarregar o bootstrap

| | Pacote | Versão anterior |
|---|---|---|
| Chamadas de `Awake` do bootstrap no início (player) | **1** | 2 |
| Tempo do início do processo até o `Start` do bootstrap | 2.682 / 2.550 ms | 2.690 / 2.548 ms |
| Editor: cargas da Bootstrap ao apertar Play | **1** (288 ms) | 2 (316 ms + 524 ms), mais um `UnloadUnusedAssets` extra |

A versão anterior chama `LoadSceneAsync(Bootstrap, Single)` no `BeforeSceneLoad`, quando a primeira cena já está na memória. O bootstrap deste teste é pequeno, então num player a segunda carga não custa tempo mensurável. O que importa é que todo `Awake` e `OnEnable` da primeira cena roda duas vezes. No Editor, a cena que você estava editando é carregada inteira, inicializada e destruída. Os números do Editor vêm do log do Editor do projeto original.

**Decisão:** `EditorSceneManager.playModeStartScene`, definido por uma classe de Editor `[InitializeOnLoad]`. Não custa nada nas builds.

### 2. Motor assíncrono

Esperando o carregamento de uma cena pequena:

| Motor | Tempo | Frames | Lixo por espera |
|---|---|---|---|
| `Awaitable` do Unity | 12,16 / 12,18 ms | 3 | **0,13 KB** |
| UniTask | 12,16 / 12,15 ms | 3 | 0,19 / 0,20 KB |
| Corrotina | 12,15 / 12,16 ms | 3 | 0,23 KB |
| `Task.Delay(100)` (referência) | 103,07 / 103,10 ms | 18 | 1,32 KB |

Esperando 300 frames seguidos:

| Motor | Lixo em 300 esperas |
|---|---|
| `Awaitable` do Unity | **0,16 KB** |
| Corrotina | 0,92 / 0,89 KB |
| UniTask | 1,31 / 1,37 KB |
| `Task.Yield` | 1,59 / 1,50 KB |

**Decisão:** `Awaitable`. Tem a mesma latência do UniTask e é o que menos aloca, além de eliminar uma dependência que um pacote Git não consegue declarar. O polling com `Task.Delay(100)` acrescenta até 100 ms toda vez que espera.

### 3. Referência de cena

Por operação, em 100.000 operações:

| Operação | Tempo | Lixo |
|---|---|---|
| Eflatun `Name` | 1,05 / 0,64 µs | 84 / 92 B |
| Eflatun `Path` | 0,48 / 0,32 µs | 0 B |
| Eflatun `BuildIndex` | 0,98 / 0,87 µs | 0 B |
| `SceneReference.Path` do pacote | **2 ns / < 1 ns** | **0 B** |
| `Scene.name` do Unity | 0,16 / 0,10 µs | 40 / 44 B |
| `Scene.handle` do Unity | < 1 ns | 0 B |

No startup, o Eflatun também carrega e lê o seu mapa JSON: 0,05 ms e 16 KB para um projeto com 17 cenas, e isso cresce com o número de cenas. Numa build Mono, as dependências antigas acrescentam cerca de 1,3 MB de código gerenciado (Newtonsoft.Json 676 KB, UniTask 609 KB, Eflatun 30 KB). O pacote inteiro tem 20 KB.

**Decisão:** um `SceneReference` próprio que guarda o caminho, e `==` entre cenas, que compara o `Scene.handle`, para identificar cenas carregadas.

### 4. Cenas compartilhadas: diff contra recarregar tudo

| Modo | Tempo | Frames |
|---|---|---|
| Diff (`reload: false`, padrão) | **54,53 / 54,53 ms** | 10 |
| Recarregar tudo (`reload: true`) | 60,60 / 60,61 ms | 11 |

A cena compartilhada deste teste é pequena (200 objetos), e mesmo assim mantê-la carregada economiza 10%. O ganho cresce com o tamanho das cenas compartilhadas.

**Decisão:** diff por padrão, recarga completa sob demanda.

### 5. Liberação de memória

Depois de uma transição pesada:

| | Pacote | Pacote sem `UnloadUnusedAssets` | Versão anterior | Referência |
|---|---|---|---|---|
| Memória de texturas | **22,7 MB** | 65,7 MB | 65,7 MB | 44,2 MB |
| Memória de meshes | **6,8 MB** | 20,3 MB | 20,3 MB | 13,6 MB |
| Pico de memória usada | **209 / 229 MB** | 270 / 290 MB | 268 / 287 MB | 244 / 263 MB |
| Tempo da transição | 54,5 / 54,5 ms | 36,7 / 30,3 ms | 36,6 / 36,6 ms | 212,2 / 212,2 ms |

Liberar a memória custa de 18 a 24 ms (3 a 4 frames) por transição pesada, e só o grupo atual fica na memória. Aqui a versão anterior é mais rápida apenas porque nunca libera nada: depois de três grupos, ela guarda as texturas e meshes de todos eles. A implementação de referência libera memória, mas mantém a cena ativa do grupo anterior carregada até a próxima transição.

**Decisão:** `UnloadSceneOptions.UnloadAllEmbeddedSceneObjects` mais um `Resources.UnloadUnusedAssets` por transição, ligado por padrão e opcional.

### 6. Prioridade de carregamento

| `backgroundLoadingPriority` | Grupos pesados | Grupos densos (20.000 objetos) |
|---|---|---|
| Low | 57,84 / 60,58 ms | 132,4 / 125,8 ms |
| BelowNormal (padrão do Unity) | 54,55 / 54,55 ms | 133,1 / 131,3 ms |
| Normal | 54,53 / 54,53 ms | 139,1 / 125,4 ms |
| High (padrão do pacote) | 54,53 / 54,53 ms | 142,3 / 125,7 ms |

`Low` é um frame mais lento nos grupos pesados. `BelowNormal`, `Normal` e `High` ficam dentro do ruído entre execuções no carregamento de cenas, tanto no tempo quanto no maior frame. Somando as duas últimas rodadas completas (96 transições pesadas cada), `High` terminou em 10 frames ou menos em 85% das vezes, contra 67% do `BelowNormal`. O Unity documenta `High` como a configuração mais rápida enquanto uma tela de loading está visível, e o pacote restaura o valor anterior assim que as cenas carregam.

**Decisão:** `High` durante as transições por padrão, configurável por `MultiSceneManager.LoadingPriority`.

`QualitySettings.asyncUploadTimeSlice` também foi medido, com 2, 4, 8 e 16 ms, e não fez diferença (54,5 ms em todos os casos). Por isso o pacote não mexe nele.

### 7. Ordem e enfileiramento das operações

| | Tempo | Frames | Pico de memória usada |
|---|---|---|---|
| Descarregar, liberar e carregar, tudo enfileirado de uma vez (padrão) | **54,53 / 54,53 ms** | 10 | **209 / 229 MB** |
| Mesma ordem, esperando entre etapas | 60,57 / 60,59 ms | 11 | 209 / 229 MB |
| Carregar antes de descarregar | 46,13 / 45,61 ms | 8 | 244 / 264 MB |
| Grupos leves, enfileirados de uma vez | **24,23 / 24,24 ms** | 5 | |
| Grupos leves, esperando entre etapas | 30,30 / 30,30 ms | 6 | |

O Unity executa as operações assíncronas de cena e de assets numa única fila, na ordem em que foram iniciadas. Enfileirar tudo de uma vez mantém a ordem que economiza memória e economiza um frame. Carregar antes é 8 ms mais rápido, mas o grupo antigo e o novo dividem a memória, o que soma 35 MB ao pico.

**Decisão:** descarregar, liberar e só então carregar, tudo enfileirado no mesmo frame.

### 8. Saída no Console

| | Tempo por transição | Lixo por transição |
|---|---|---|
| Cinco `Debug.Log` (versão anterior) | 0,29 / 0,22 ms | 18,7 / 24,3 KB |
| Cinco `Log.Info` condicionais com o define desligado | 0 | 0 |

**Decisão:** silencioso por padrão, log detalhado só com `BIGHAT_MULTISCENE_VERBOSE`.

### Overhead do framework

Grupos mínimos, com uma cena vazia cada, isolam o custo do framework:

| | Tempo | Frames | Lixo |
|---|---|---|---|
| Pacote | 24,23 / 24,24 ms | 5 | **1,29 / 1,32 KB** |
| Pacote sem `UnloadUnusedAssets` | 18,17 / 18,17 ms | 4 | 1,24 / 1,26 KB |
| Versão anterior | 18,19 / 18,18 ms | 4 | 1,83 / 1,88 KB |
| Implementação de referência | 212,19 / 212,20 ms | 36 | 4,49 / 4,57 KB |

Fazendo o mesmo trabalho (sem liberar memória), o pacote usa a mesma quantidade de frames da versão anterior, mesmo esperando todo `Start`, disparando seus eventos e calculando o progresso. E aloca um terço a menos.

## Dados brutos

As tabelas completas, geradas por `BenchmarkTools/report.ps1` a partir dos resultados brutos (`Builds/Benchmarks/results-*.jsonl`), estão na [versão em inglês desta página](../en/benchmarks.md#raw-data). Os números são os mesmos; só os rótulos estão em inglês.

## Como reproduzir

A suíte fica no projeto de desenvolvimento (`D:\Unity\BigHat.MultiScene`):

| Caminho | Conteúdo |
|---|---|
| `Assets/Benchmarks/Runtime` | `BenchmarkRunner` (suítes), `FrameSampler` (contadores do Profiler), registros |
| `Assets/Benchmarks/Editor` | Gerador de conteúdo e builder do player |
| `Assets/Benchmarks/Legacy` | A versão anterior e a implementação de referência, usadas como base de comparação |
| `BenchmarkTools` | `run-benchmarks.ps1`, `aggregate.ps1`, `report.ps1` |

1. **Tools > BigHat > MultiScene > Benchmarks > Generate Content** e depois **Generate Extra Content**.
2. **Tools > BigHat > MultiScene > Benchmarks > Build Mono** (e **Build IL2CPP**).
3. Rode `BenchmarkTools\run-benchmarks.ps1 -Backend Mono` (ou `IL2CPP`). Janelas do player abrem e fecham durante a execução.
4. Rode `BenchmarkTools\report.ps1 -Backend mono` para imprimir as tabelas.

Resultados limitados por frame dependem da taxa de atualização do monitor. Com VSync, cada etapa de uma transição termina numa fronteira de frame, então diferenças menores que um frame aparecem como mudança na contagem de frames.
