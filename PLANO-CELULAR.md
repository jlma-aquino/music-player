# Music Player para Celular (Android) — Plano

> Criado em 2026-11-06. Versão para celular do player do PC ([PLANO.md](PLANO.md)), com as mesmas funções adaptadas para a tela do celular.

## Resumo

- **Plataforma:** Android. iPhone fica de fora: exigiria um Mac e uma conta paga de desenvolvedor da Apple.
- **Linguagem:** Kotlin, a oficial do Android. Do código do PC quase nada é reaproveitado diretamente (interface, áudio e integração com o Windows são específicos dele), mas as telas, a lógica e as decisões já testadas vêm todas junto.
- **Instalação:** por arquivo **APK**, direto no celular. A Play Store não aceita apps que baixam do YouTube; para uso pessoal isso não faz diferença.
- **Pasta do projeto:** `E:\Music Player\android`.

### Requisitos obrigatórios

1. **Tocar com a tela desligada** (e com outro app aberto), sem cortes, com controles na tela de bloqueio, na notificação e no fone Bluetooth.
2. **Leve e otimizado.** Metas, conferidas a cada fase:

| Medida | Meta |
|---|---|
| Tamanho do app sem downloads | ~10–15 MB |
| Tamanho com downloads (fase 4) | ~60–100 MB (Python, yt-dlp e ffmpeg embutidos) |
| Memória tocando | ~60–120 MB |
| Processador tocando com a tela desligada | ~1–2% |
| Abrir o app | menos de 1 s |
| Bateria | sem aparecer como "consumo alto" no Android |

Como chegar lá:
- O player roda num **serviço de mídia em primeiro plano** (Media3 MediaSessionService). É o mesmo mecanismo do Spotify e do YouTube Music: o Android não pausa nem fecha esse serviço quando a tela apaga, e a notificação de mídia mostra que ele está ativo.
- O ExoPlayer mantém o processador acordado só o necessário (*wake lock* de áudio), e só enquanto toca. Pausou, libera.
- Com o **equalizador desligado**, o áudio pode ir para o chip de som do celular (*audio offload*, quando o aparelho suporta) e o processador quase dorme: é o modo que menos gasta bateria. Com o equalizador ligado, o processador trata o som, ainda leve (os mesmos ~0,6% de um núcleo medidos no PC).
- O yt-dlp (downloads) só roda enquanto baixa. Fora isso, não gasta nada.
- A biblioteca é lida do índice do próprio Android (MediaStore), sem varrer arquivos.
- Teste específico em cada fase: tocar 30 min com a tela desligada e conferir no celular o consumo de bateria do app.

### Peças principais

| Parte | O que usar | Por quê |
|---|---|---|
| Telas | Jetpack Compose (Material 3) | Padrão atual do Android, ótimo para telas como a do YouTube Music |
| Áudio | Media3 / ExoPlayer | O mesmo motor de player usado pelo YouTube |
| Segundo plano | Media3 MediaSessionService | Toca com a tela desligada; controles na notificação, na tela de bloqueio, no fone Bluetooth e no carro |
| Biblioteca | MediaStore do Android | Lê as músicas que já estão no celular |
| Playlists e fila | Banco local (Room) | Rápido e não se perde |
| Cor da tela "Tocando agora" | Palette (AndroidX) | Tira a cor da capa, como no PC |
| Equalizador | Processador de áudio próprio no ExoPlayer | Os mesmos 10 filtros e predefinições do PC (o equalizador nativo do Android costuma ter só 5 bandas) |
| Downloads | yt-dlp dentro do app (biblioteca youtubedl-android) | O mesmo motor do PC; precisa de prova de conceito (ver Riscos) |

---

## Seu celular: Poco M7 4G (128 GB, 6 GB de RAM)

- Poco é marca da **Xiaomi**: o sistema é o **HyperOS** (Android por baixo). Confira a versão do Android em *Configurações › Sobre o telefone*; para conectar pelo Wi-Fi precisa ser 11 ou mais nova.
- **6 GB de RAM** sobram para o app (meta: ~60–120 MB tocando).
- **Atenção HyperOS:** é um dos sistemas que mais fecham apps em segundo plano. Depois de instalar o app, faça uma vez:
  1. *Configurações › Apps › Gerenciar apps › Music Player › Economia de bateria* → **Sem restrições**.
  2. Na mesma tela, ligue **Início automático**.
  3. Opcional: na tela de apps recentes, segure o card do Music Player e toque no **cadeado** (o HyperOS não fecha apps travados).

### Passo a passo do modo desenvolvedor no Poco M7 (HyperOS)

1. *Configurações › Sobre o telefone* → toque **7 vezes** em **"Versão do HyperOS"** (ou "Versão do SO"). Aparece "Você agora é um desenvolvedor".
2. *Configurações › Configurações adicionais › Opções do desenvolvedor*:
   - **Depuração USB** → ligar.
   - **Instalar via USB** → ligar. É o que deixa o PC instalar o app. O HyperOS exige **conta Mi logada** e às vezes **internet pelo chip** (dados móveis) só para liberar essa opção; depois pode voltar ao Wi-Fi.
   - **Depuração USB (configurações de segurança)** → só se você quiser que eu toque na tela pelo PC nos testes. Pode deixar desligado.
   - Para conectar sem cabo: **Depuração por Wi-Fi** → ligar (celular e PC na mesma rede).
3. Na primeira conexão, aceite **"Permitir depuração USB?"** (marque *Sempre permitir deste computador*).
4. A cada instalação, o HyperOS pode perguntar **"Instalar via USB?"** com um contador: toque em **Instalar**.

## O que VOCÊ precisa (qualquer Android)

### 1. Me dizer sobre o celular

Em **Configurações › Sobre o telefone**:

- **Marca e modelo** (ex.: Samsung Galaxy A54, Xiaomi Redmi Note 13, Motorola G84)
- **Versão do Android** (precisa ser **8.0 ou mais nova**; **11 ou mais nova** permite conectar pelo Wi-Fi, sem cabo)

A marca importa: cada uma esconde as opções de desenvolvedor num lugar diferente e algumas exigem passos extras.

### 2. Ativar o modo desenvolvedor no celular (uma vez só)

1. Abra **Configurações › Sobre o telefone** e toque **7 vezes** em **"Número da versão"** (ou "Número de compilação"). Aparece "Você agora é um desenvolvedor".
   - Samsung: fica em *Sobre o telefone › Informações do software*.
   - Xiaomi: toque 7 vezes em *Versão do MIUI* / *Versão do HyperOS*.
2. Volte e abra **Opções do desenvolvedor** (em *Sistema*, ou no fim das Configurações, depende da marca).
3. Ligue **"Depuração USB"**.
4. **Se for Xiaomi:** ligue também **"Instalar via USB"** e **"Depuração USB (configurações de segurança)"**. A Xiaomi exige uma conta Mi logada e, às vezes, chip no aparelho para liberar isso.

Isso não apaga nada e pode ser desligado depois.

### 3. Escolher como o celular conversa com o PC

| Opção | Precisa de | Prós e contras |
|---|---|---|
| **Wi-Fi (recomendado se o Android for 11+)** | Celular e PC na mesma rede | Sem cabo e sem driver. É preciso parear uma vez com um código de 6 dígitos (em *Opções do desenvolvedor › Depuração por Wi-Fi*). Desliga sozinho de vez em quando, e aí é só parear de novo. |
| **Cabo USB** | Um cabo **de dados** (alguns cabos só carregam) | Mais estável. Samsung precisa do "Samsung USB Driver" no PC; a maioria das outras marcas funciona sem driver extra. |

Na primeira conexão o celular pergunta **"Permitir depuração USB?"** e mostra a "impressão digital" do PC: marque *Sempre permitir* e toque em **Permitir**.

### 4. No dia a dia dos testes

- Deixar o celular **desbloqueado** quando eu for instalar uma versão nova.
- **Ouvir e usar**: som, fone/Bluetooth, tela de bloqueio, uso real. Isso eu não consigo fazer daqui.
- Se for Samsung ou Xiaomi: em *Bateria*, deixar o app **"Sem restrições"**, senão o sistema pode parar a música em segundo plano.
- Espaço livre no celular: ~150 MB para o app (mais as músicas baixadas).

---

## O que EU preciso instalar no PC

Tudo em **`E:\Android`**, por dois motivos:

- **Espaço:** o `C:` tem só **8 GB livres**. O `E:` tem 162 GB.
- **Isolamento do app do Claude:** o que eu instalo em `AppData` fica invisível para você (foi o problema do .NET). Em `E:` você enxerga tudo e pode compilar sem mim.

Tamanhos conferidos em 2026-11-06 nas fontes oficiais (repositório do Google e Adoptium):

| Ferramenta | Download | Para quê |
|---|---|---|
| JDK 21 (Eclipse Temurin, adoptium.net) | 196 MB | Compilar Kotlin/Android |
| Android SDK Command-line Tools (Google) | 148 MB | Gerenciador do SDK |
| Platform-Tools 37 (adb) | 8 MB | Conversar com o celular, instalar o APK |
| Build-Tools 37 | 58 MB | Montar e assinar o APK |
| Plataforma Android 16 (API 36) | 63 MB | Base para compilar |
| **Total das ferramentas** | **~475 MB** (~1,5 GB descompactado) | |
| Gradle + bibliotecas do projeto (primeira compilação) | ~1 GB | Compose, Media3 etc., baixados uma vez de servidores oficiais (Google Maven, Maven Central, gradle.org) |
| **Opcional:** Android Studio | ~1,3 GB + | Só se você quiser abrir o projeto num editor. Eu não preciso dele. |
| **Opcional:** emulador + imagem do Android | ~3–5 GB | Um celular simulado no PC (ver abaixo) |

Como fiz com o .NET, **peço sua permissão antes de baixar**, com nome, origem (sites oficiais: Google e Adoptium) e tamanho de cada item.

### Emulador (celular simulado no PC): opcional

- **Vantagem:** eu testo as telas sozinho, sem mexer no seu celular.
- **Custo:** o PC suporta (Ryzen 7 5700X, 16 GB, virtualização ligada na BIOS), mas o Windows precisa da **Plataforma do Hipervisor do Windows** ligada. Isso exige administrador e **reiniciar o PC**, e jogos com anti-cheat (como o **Valorant**, instalado aqui) podem reclamar com o hipervisor ligado.
- **Recomendação:** começar só com o **celular de verdade** e decidir sobre o emulador depois.

---

## Como os testes vão funcionar

1. Eu compilo o APK e instalo no celular pelo `adb` (o mesmo cabo ou Wi-Fi).
2. Eu abro o app e leio o **registro de erros** (logcat) para achar problemas.
3. **Prints da tela do celular** (`adb screencap`) e leitura dos elementos da tela, como fiz no PC com a automação: **só com a sua autorização**, e só com o app aberto na frente, porque o print pega tudo o que está na tela, inclusive notificações.
4. **Tocar na tela do celular pelo PC** (`adb input`): só se você liberar, e só quando você não estiver usando o celular.
5. Você confirma o que eu não consigo verificar: som, fone, tela de bloqueio, sensação de uso.

**Sem o PC:** o APK pode ser copiado para o celular e instalado direto, permitindo "instalar apps desconhecidos" para o gerenciador de arquivos.

---

## Andamento

**2026-11-06, Fase 0 em andamento:**
- [x] Ferramentas instaladas em `E:\Android` (2,8 GB; nada no `C:`), com licença do SDK aceita com autorização: JDK 21.0.13 (Temurin), Command-line Tools, adb 37.0.1, Build-Tools 37, plataformas Android 16 e 17.2, Gradle 9.9.0. Todos os downloads conferidos por checksum (SHA-256 ou SHA-1 oficiais).
- [x] Projeto criado em `android\` (Kotlin 2.4.21, Android Gradle Plugin 9.5.1, Compose BOM 2026.09). As bibliotecas atuais exigem **compilar contra o Android 17.2** (`compileSdk 37.2`); o app continua rodando do Android 8 em diante (`minSdk 26`).
- [x] App "Olá" compilado: APK de teste 11 MB; **APK otimizado 0,74 MB**.
- [x] Poco M7 conectado por Wi-Fi (pareado com código) e app "Olá" instalado e aberto pelo PC (2026-11-20). Celular lido pelo adb: **Android 16 (API 36), HyperOS 3.0, Snapdragon 685 (SM6225), arm64**.
  - Lição HyperOS: "Instalar via USB" vale também pelo Wi-Fi. Se a pergunta for recusada com "lembrar escolha", toda instalação passa a falhar com `INSTALL_FAILED_USER_RESTRICTED` sem perguntar; desligar e religar a opção zera isso. Alternativa sempre disponível: `adb push` do APK para `Download` e instalar pelo gerenciador de arquivos.
  - Conexão: `adb pair <ip-do-celular>:<porta de pareamento> <código>` uma vez; depois `adb connect <ip-do-celular>:<porta da tela principal>`. A porta muda quando a depuração por Wi-Fi é religada.
- [x] **Prova de conceito do download: FUNCIONA** (2026-11-20, no Poco M7, com a música livre "Janji - Heroes Tonight" da NCS):
  - youtubedl-android **0.18.1** já traz **QuickJS** e passa `--js-runtimes quickjs:…/libqjs.so` sozinho; o yt-dlp resolveu o desafio JavaScript do YouTube com ele (`Solving JS challenges using quickjs`). Era o maior risco do plano, e está resolvido. Plano B (baixar pelo PC) não é necessário.
  - O app atualiza o yt-dlp no próprio celular (`updateYoutubeDL`): foi para 2026.10.26, a mesma versão do PC.
  - Saída: MP3 de 6,7 MB, com tags e capa embutida (ffmpeg).
  - Tempo: **112 s na 1ª vez** (descompacta o Python e resolve o desafio pela 1ª vez) e **39 s nas seguintes** (~30 s preparando, ~9 s convertendo). No PC são ~15 s; 3 downloads em paralelo devem compensar.
  - App de teste com downloads: **52 MB** (Python, yt-dlp, ffmpeg, QuickJS; só arm64). Memória depois do download: ~68 MB.
  - Lição do R8 (otimizador da versão final): é preciso manter as classes do youtubedl-android, Jackson e Apache Commons Compress (`app/proguard-rules.pro`); sem isso o app quebra ao iniciar o Python (`ExceptionInInitializerError ... is not a concrete class`).

**Fase 0 concluída.**

**2026-11-20, Fase 1 (player, biblioteca, "Tocando agora", tela desligada):**
- [x] App 0.1.2 (APK otimizado **2,1 MB**) instalado no Poco M7: biblioteca pelo MediaStore (**45 músicas**, as mesmas do PC), pesquisa, mini player, tela "Tocando agora" com cor da capa (Palette), serviço de mídia (Media3) com notificação/tela de bloqueio/botões do fone, foco de áudio (ligações), pausa ao desconectar o fone, restauração da fila e "play no fone com o app fechado" (`onPlaybackResumption`).
- [x] **Teste de 15 min com a tela desligada** (2026-11-20, tela apagada o tempo todo): tocou sem parar passando por 3 músicas; **CPU do app 1,03%** de um núcleo; audioserver 0,78%; **memória 43 MB**; saída **audio offload** ativa (o chip de som decodifica o MP3). Todas as metas batidas.
- Problemas achados e corrigidos:
  - Áudios do WhatsApp apareciam como música → filtro por pasta (`RELATIVE_PATH` sem "WhatsApp") e `IS_RECORDING = 0`.
  - O leitor do HyperOS embaralha tags UTF-16 ("Carn鞴oro") → quando o nome vem com caracteres fora do lugar, o app relê o ID3 direto do arquivo (`Id3Reader`) e normaliza para NFC ("Jacare" + acento solto → "Jacaré").
  - HyperOS bloqueia `pm grant` e toques via adb (`INJECT_EVENTS`) sem "Depuração USB (configurações de segurança)"; controle de play/pausa/próxima pelo PC funciona com `cmd media_session dispatch` (é como o botão do fone).
- [x] Tela "Tocando agora" conferida por print: fundo na cor da capa, capa grande, botão play branco redondo, aleatório/repetir apagados quando desligados. Ajuste pendente: deixar a barra de tempo fina com bolinha (hoje usa o estilo novo, grosso, do Material 3) — entra na próxima versão.
- [ ] Testes que só o usuário faz: fone com fio/Bluetooth (desconectar pausa; botões do fone), ligação (pausa e volta), controles na tela de bloqueio/notificação.

**2026-11-20, Fase 2 (playlists e fila):**
- [x] App 0.2.1 (APK **2,2 MB**): abas **Músicas / Playlists** embaixo (mini player acima, como no YouTube Music); menu de cada música pelo **⋮** ou segurando (Tocar em seguida, Adicionar à fila, Adicionar à playlist com "Nova playlist…", Remover da playlist); playlists em `playlists.json` dentro do app (sem banco de dados), criar/renomear/excluir, página com Tocar/Aleatório e **reordenar segurando o ☰** (biblioteca Reorderable 3.1.0); fila **"A seguir"** na tela "Tocando agora" (botão ou arrastar para cima), na ordem real de reprodução, com ✕ para tirar e ☰ para reordenar (com o aleatório desligado); avisos curtos na parte de baixo.
- [x] Conferido por print no Poco M7: playlist "Teste" criada com 3 músicas pelo ⋮ e reordenada; fila "A seguir" com a atual destacada; barra de tempo agora fina com bolinha (ajuste pendente da Fase 1) e botão "A SEGUIR" na tela "Tocando agora".

**Fase 2 concluída.**

**2026-11-20, Fase 3 (equalizador):**
- [x] Filtro do app (`EqDsp`): mesma conta do PC (10 bandas, biquad peaking Q 1,41, reserva de volume, limitador suave). **Medido no PC com tons de teste** (`gradlew :app:testDebugUnitTest`): números idênticos aos do player do PC (Grave+ +4,1/+3,9/+2,5 nos graves; corte de −12,0 dB exato em 1 kHz; desligado = 0,0; pico limitado a 1,0).
- [x] Painel (botão de equalizador no canto da tela "Tocando agora"): liga/desliga, predefinições em "chips" (as mesmas do PC), 10 barras verticais (toque duplo zera), "Personalizado" guardado à parte, tudo salvo no celular.
- **Descoberta importante:** o filtro do app obriga a tirar o som do chip (offload), e aí o celular decodifica o MP3 no processador: **15,4%** de um núcleo tocando (8,2% só no decodificador `MediaCodec_loop`, 4,4% no player + filtro). Inaceitável para a meta de bateria.
- **Solução — dois modos:**
  - **Econômico (padrão):** o som continua no chip e quem equaliza é o **equalizador do próprio chip** (o Poco tem `offload_bundle` da Qualcomm no `/vendor/etc/audio_effects.xml`; o Android usa automaticamente no modo offload). A curva das 10 barras é convertida para os pontos do chip (`EqDsp.responseDb`, resposta somada dos filtros em cada frequência central). Medido: **0,6%** de um núcleo tocando com Grave+, saída AudioOffload, e o efeito "Equalizer" está na mesma sessão de áudio da música (1673). O som fica parecido, mas não idêntico ao do PC (menos pontos de ajuste).
  - **Preciso (opcional, chave no painel):** o filtro do app, idêntico ao PC; ~15% de um núcleo.
  - Celular sem equalizador no chip: o app usa o próprio filtro automaticamente.
- Pausado: 0,02% (nada roda à toa).
- [ ] Ouvir e comparar (econômico × preciso; ligado × desligado) — só o usuário.
- Defeito da Fase 1 achado e corrigido: a fila não voltava ao abrir o app (o ViewModel restaurava antes de guardar a conexão com o serviço). Agora volta pausada no ponto onde parou.
- Limitação conhecida: com o aleatório ligado, "Tocar em seguida" adiciona à fila mas a ordem continua sorteada (o Media3 não deixa a tela escolher a posição dentro do sorteio).

**2026-11-20, Fase 4 (downloads), v0.4.0 (APK 54 MB):**
- [x] Aba **Downloads**: colar link (botão "Colar"), destino "Nova playlist" / "Só biblioteca" / playlist existente, fila com progresso, cancelar, tentar de novo, limpar, "Atualizar yt-dlp" (o app também atualiza sozinho no máximo 1×/dia).
- [x] **Compartilhar** do YouTube/Spotify → Music Player: o app abre direto na aba Downloads com só o link (tira o texto em volta, ex.: "Olha essa: https://…").
- [x] Uma música (NCS): **~40 s** do toque até "Pronto" (contando a preparação da 1ª vez). MP3 em `Música/Music Player`, título/artista limpos ("Janji — Heroes Tonight (feat. Johnning)"), já na biblioteca.
- [x] Playlist do YouTube (5 músicas NCS) com "Nova playlist": **~70 s** no total, 3 de cada vez; criou a playlist "NCS X Aurorian Records 🌙" com as 5 **na ordem do YouTube**, mesmo terminando fora de ordem. Títulos "Artista - Nome | Gênero | NCS…" viraram só artista e nome.
- [x] Serviço em primeiro plano com notificação de progresso; para sozinho quando a fila acaba. Nenhum travamento.
- [x] Link do Spotify (leitura da página + busca no YouTube Music): testado pelo usuário em 2026-11-20 com links reais, baixou muitas músicas sem problemas.
- [ ] Cancelar no meio de um download — implementado, falta testar.

**2026-11-21, atualização pelo próprio app (0.5.x) e GitHub:**
- Repositório público: https://github.com/jlma-aquino/music-player (código do PC e do celular; README com instalação).
- O app consulta o GitHub Releases ao abrir (no máximo a cada 12 h), mostra "Versão nova" com as novidades, baixa com porcentagem e abre o instalador do Android. Botão "Procurar atualização" no fim da aba Downloads. "Depois" não volta a avisar aquela versão.
- [x] Testado no Poco: 0.5.0 → 0.5.1. Aviso apareceu ao abrir; download de 54 MB em < 1 min; na 1ª vez o Android pediu "Instalar apps desconhecidos" para o Music Player; depois o instalador; app voltou na 0.5.1 com biblioteca, fila e playlists intactas.
- Chave de assinatura em `android\signing` (fora do Git). **Guardar backup**: sem ela, uma versão nova só entra apagando o app.
- Publicar uma versão: `android\release.ps1 -Version 0.6.0 -Notes "..."` (muda o número, compila, commita, envia e cria a release).

**2026-12-03, versão 0.6.0 (pastas, seleção, ícone):**
- [x] Pastas por playlist: download com "Nova playlist"/playlist existente vai para `Música/Music Player/<playlist>/`; testado com a playlist NCS. Renomear a playlist moveu a pasta (a antiga fica vazia: o Android não deixa o app apagar pastas). Excluir a playlist mantém a pasta.
- Organização inicial (uma vez): músicas que o app baixou e estão soltas vão para a pasta da 1ª playlist que as contém. No Poco não havia nenhuma (já tinham sido apagadas).
- [x] Seleção múltipla (segurar uma música): tirar da playlist e apagar do celular (confirmação do Android) testados. Defeito achado e corrigido: marcadas escondidas pela pesquisa ficavam de fora das ações.
- [x] Ícone novo (degradê vermelho → roxo com duas colcheias): adaptável/temático no Android, `.ico` no app do PC.
- Requer Android 11+ para mover/apagar arquivos (no 8–10 as pastas valem só para downloads novos).

Para compilar sozinho: `android\build.ps1` (APK de teste), `-Release` (otimizado), `-Install` (instala no celular conectado).

## Fases

### Fase 0: Preparação (antes de escrever o app)

- Instalar as ferramentas em `E:\Android` (com sua permissão).
- Conectar o celular e instalar um app "Olá" de teste, para provar que a conexão PC ↔ celular funciona.
- **Prova de conceito do download:** um app mínimo que baixa **uma música livre (NCS)** do YouTube no celular. É o ponto mais incerto do plano, por isso vem primeiro (ver Riscos).
- **Fim da fase:** sabemos se o download no celular é viável, e o celular recebe apps do PC.

### Fase 1: Player, biblioteca e "Tocando agora"

- Lista de músicas do celular (MediaStore), com pesquisa.
- **Mini player** fixo embaixo (capa, título, play/pause, como no YouTube Music).
- **Tela "Tocando agora"** igual à do print: capa grande, fundo na cor da capa, barra de tempo, botões grandes, aleatório e repetir. Abre arrastando o mini player para cima e fecha arrastando para baixo.
- Toca em **segundo plano e com a tela desligada**, com controles na **notificação**, na **tela de bloqueio** e no **fone Bluetooth**.
- Pausa sozinho quando o fone é desconectado e quando chega uma ligação; volta depois da ligação.
- Lembra a música e a posição ao reabrir.
- **Teste de pronto:** 30 min tocando com a tela desligada, sem cortes, e o consumo de bateria e memória dentro das metas.

### Fase 2: Playlists e fila

- Criar, renomear e excluir playlists; a mesma música em várias.
- Fila "A seguir" puxando a tela "Tocando agora" para cima; segurar e arrastar para reordenar.
- "Tocar em seguida", "Adicionar à fila", "Adicionar à playlist" (toque longo numa música).

### Fase 3: Equalizador

- As **mesmas 10 bandas e predefinições do PC** (Grave+, Grave forte, Rock, Pop, Hip-hop / Funk…), com o mesmo filtro, agora dentro do ExoPlayer.
- Medido com tons de teste, como no PC.

### Fase 4: Downloads ✅

- Colar ou **compartilhar** um link do YouTube ou do Spotify direto para o app (pelo botão "Compartilhar" do YouTube/Spotify), o que é mais prático que no PC.
- Fila de downloads em segundo plano, com notificação de progresso.
- MP3 com capa e tags, salvo na pasta Música do celular e já na biblioteca.
- Spotify: o mesmo método do PC (lê os nomes pela página pública e procura cada música no YouTube Music).

---

## Riscos e limitações

| Risco | Detalhe | Plano B |
|---|---|---|
| ~~Download do YouTube no celular~~ | **Resolvido na Fase 0:** o youtubedl-android 0.18.1 já embute o QuickJS e o download funcionou no Poco M7. Resta a lentidão (~39 s por música). | Downloads em paralelo; se o YouTube quebrar algo, atualizar o yt-dlp pelo próprio app. |
| Tamanho do app | Com Python, yt-dlp e ffmpeg embutidos, o APK fica com ~60–100 MB. Sem downloads, ~10–15 MB. | Download como módulo opcional. |
| Bateria e segundo plano | Algumas marcas fecham apps em segundo plano. | Deixar o app "Sem restrições" na bateria. |
| Play Store | Não aceita apps que baixam do YouTube. | APK direto (uso pessoal). |
| Termos do YouTube | Os mesmos do PC: não permitem baixar conteúdo protegido sem autorização. | Aviso no app, como no PC. |

---

## Decisões pendentes (suas)

1. ~~Marca e modelo~~ → **Poco M7 4G, 128 GB, 6 GB RAM** (HyperOS). Falta confirmar a **versão do Android**.
2. **Conexão:** Wi-Fi (Android 11+) ou cabo USB.
3. **Emulador:** agora, depois ou nunca.
4. Confirmar **Kotlin / só Android**.
5. Ideia para depois: **sincronizar playlists entre PC e celular** (ex.: pela mesma rede Wi-Fi).
