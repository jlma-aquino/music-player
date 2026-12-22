# Player de Música para Windows — Viabilidade e Plano

> Trazido da conversa no Claude (chat) em 2026-11-05.
> Documento original: https://claude.ai/artifact/Dtpj3P8xUrvELS3ZGj9Mdk

Dá pra fazer, sim — e dá pra ficar bem leve.

## Tecnologia recomendada

**C# com .NET 9 + WPF usando o tema Fluent**, com a biblioteca **NAudio** para tocar o áudio.

- **Visual:** o .NET 9 já traz o tema Fluent do Windows 11 no WPF — mesma cara do Media Player do Windows sem imitar nada na mão.
- **Leveza:** tocando música, uso esperado de ~40–80 MB de RAM e < 1% de CPU (um app Electron costuma passar de 200 MB).
- **Integração com o Windows:** aparece no painel de mídia do Windows (o que surge ao mudar o volume) e as teclas de mídia do teclado funcionam.
- **Compilação:** só precisa do .NET SDK (gratuito). Não precisa de Visual Studio — basta `dotnet build`.

## Recursos e como funcionam

| Recurso | Como fica |
|---|---|
| Capa da música | Lida da arte embutida no arquivo (TagLib#). Se não tiver, usa a imagem da pasta. |
| Barra de tempo, pause, volume | Na barra inferior, igual ao Media Player |
| Shuffle e repetição (uma ou todas) | Botões na barra inferior |
| Pastas | Você adiciona pastas e o app monitora quando entram arquivos novos |
| Playlists | Criar, renomear, arrastar músicas, mesma música em várias listas |
| Equalizador | 10 bandas com presets (Rock, Pop, Grave+…). Processamento leve. |
| Formatos | MP3, FLAC, M4A, WAV, OGG |

## Downloads: YouTube sim, Spotify não

- **YouTube:** via **yt-dlp** + **ffmpeg**. Cola o link (música ou playlist inteira) e escolhe a playlist do app de destino. Baixa já com capa e nome embutidos. Aviso: os termos do YouTube não permitem baixar conteúdo protegido — fica por conta de quem usa.
- **Spotify:** baixar direto não é possível (áudio protegido por DRM). Dá pra ler os nomes das músicas de uma playlist do Spotify e procurar cada uma no YouTube (como o spotDL faz).

## Plano em fases

1. **Player básico:** tocar músicas, barra de controles, capa, volume, shuffle e repetição
2. **Biblioteca:** pastas e playlists
3. **Equalizador**
4. **Downloads:** YouTube e importação das playlists do Spotify

## Decisões

- **2026-11-05:** tecnologia confirmada: C# + WPF. Usando **.NET 10** (LTS) em vez do 9, que perde o suporte em nov/2026. O tema Fluent é o mesmo.

## Status

- [x] **Fase 1 — Player básico** (2026-11-05)
- [x] **Fase 2 — Biblioteca e playlists** (2026-11-05)
- [x] **Fase 3 — Equalizador** (2026-11-05)
- [x] **Fase 4 — Downloads** (2026-11-05)

### O que a fase 1 tem

- Fila de reprodução: botões Arquivos/Pasta (pasta inclui subpastas), arrastar e soltar, duplo clique ou Enter para tocar, Del ou menu de contexto para remover, Limpar
- Capa embutida (ou cover.jpg/folder.jpg da pasta), título, artista, álbum
- Barra inferior: tempo com arraste, anterior (depois de 3 s volta ao início), play/pause, próxima, shuffle, repetir (desligado → todas → uma), mudo e volume (roda do mouse também)
- Painel de mídia do Windows e teclas de mídia do teclado
- Atalhos: Espaço = tocar/pausar, Ctrl+O = abrir arquivos, Ctrl+←/→ = voltar/avançar 10 s
- Lembra fila, música, posição, volume, shuffle e repetição ao reabrir (`%APPDATA%\MusicPlayer\settings.json`)
- Tema claro/escuro segue o Windows (inclusive a barra de título)

### O que a fase 2 tem

- Menu lateral: Tocando agora, Músicas, Pastas e a lista de playlists (+ para criar)
- **Biblioteca (Músicas):** todas as músicas das pastas escolhidas, com pesquisa (Ctrl+F) por título/artista/álbum e ordenação clicando no cabeçalho. "Tocar tudo" e "Aleatório".
- **Pastas:** adicionar/tirar pastas (tirar não apaga arquivos). Com o app aberto, arquivos novos, apagados ou renomeados entram/saem sozinhos (FileSystemWatcher, com espera de 1,5 s para downloads terminarem). Ao abrir, confere as pastas e só relê o que mudou (tamanho/data). As tags ficam em cache em `library.json`. Pasta inacessível (HD desconectado) não apaga as músicas da biblioteca.
- **Playlists:** criar, renomear, excluir (com confirmação), tocar/aleatório. A mesma música pode estar em várias playlists. Salvas em `playlists.json`.
- **Botão direito em músicas:** Tocar, Tocar em seguida, Adicionar à fila, Adicionar à playlist (inclusive "Nova playlist…"), Remover, Mostrar no Explorador. Seleção múltipla com Ctrl/Shift.
- **Arrastar:** reordenar dentro da fila ou da playlist (linha mostra onde vai entrar); arrastar músicas para uma playlist ou para "Tocando agora" no menu lateral; arrastar arquivos do Explorador para a fila ou para uma playlist.
- Tocar a partir de Músicas ou de uma playlist troca a fila por aquela lista. "Salvar" na fila cria uma playlist com ela.
- Se uma música da fila não abre (ex.: arquivo apagado), pula para a próxima.

### O que a fase 3 tem

- Botão de equalizador na barra inferior (fica colorido quando está ligado e mexendo no som); abre um painel com:
  - 10 barras: 31, 62, 125, 250, 500 Hz, 1k, 2k, 4k, 8k, 16k — de −12 a +12 dB, passos de 0,5 dB; duplo clique zera a barra
  - Predefinições: Plano, Grave+, Grave forte, Rock, Pop, Eletrônica, Hip-hop / Funk, Vocal, Acústico, Clássica, Agudos+, Menos grave e Personalizado
  - Liga/desliga e Zerar
- Escolher uma predefinição ou mexer numa barra já liga o equalizador. Mexer numa barra vira "Personalizado", que fica guardado mesmo testando outras predefinições.
- Como funciona: 10 filtros biquad "peaking" (Q 1,41, uma oitava) por canal, entre o leitor do arquivo e o volume. Desligado ou plano = áudio passa direto. Para não distorcer, abaixa o volume geral pela metade do maior reforço e suaviza picos acima de 90%.
- Medido com tons de teste (mesmo código do app): desligado/plano = 0,0 dB; Grave+ deixa os graves ~7 dB acima dos médios; Agudos+ ~7,4 dB; corte de −12 dB em 1k = −12,0 dB exatos. Custo: ~0,6% de um núcleo.
- Salvo em settings.json (EqEnabled, EqPreset, EqCustomGains).

### O que a fase 4 tem

- Página **Downloads** no menu lateral: um campo para colar link do **YouTube** (vídeo, Shorts ou playlist) ou do **Spotify** (playlist, álbum ou música) e um destino: "Nova playlist (nome do link)", "Só na biblioteca" ou uma playlist existente.
- **Ferramentas** (botão "Baixar ferramentas" se faltar): yt-dlp, ffmpeg (build "shared" do yt-dlp/FFmpeg-Builds) e Deno — o yt-dlp exige um runtime JavaScript para o YouTube desde 2025. Baixadas dos releases oficiais no GitHub, conferidas pelo SHA-256 publicado, em `%LOCALAPPDATA%\MusicPlayer\tools` (~375 MB extraídos). Botão "Atualizar yt-dlp" (`yt-dlp -U`) para quando o YouTube mudar algo.
- **YouTube:** MP3 (VBR, ~250–270 kbps) com capa quadrada (miniatura cortada) e tags. O título do vídeo é limpo ("| NCS…", "(Official Video)" etc.) e separado em "Artista - Música". Arquivo: `Artista - Música.mp3`.
- **Spotify:** os nomes vêm da página pública de embed (`open.spotify.com/embed/...`, sem login nem chave de API). Cada música é procurada no YouTube Music (aba Músicas); entre os 5 primeiros resultados, escolhe o de duração mais próxima (±15 s). Título e artistas do Spotify são gravados nas tags.
- Fila de downloads com progresso, 3 ao mesmo tempo, cancelar (mata o yt-dlp e apaga temporários) e tentar de novo. A playlist fica na ordem original mesmo baixando em paralelo.
- A pasta de destino (padrão `Música\musics`, configurável) entra sozinha na biblioteca.

**Testado** (com músicas livres da NCS, para não baixar conteúdo protegido): instalação das ferramentas (15 s, SHA-256 ok); vídeo único (tags limpas, capa 480×480); playlist de 5 músicas (45 s, 3 em paralelo, ordem preservada); cancelar; erro de vídeo privado (mensagem clara); Spotify: leitura de playlist pública de 50 músicas (0,5 s) e busca das 3 primeiras — todas acharam a faixa oficial com a mesma duração; caminho completo Spotify → busca → download → tags com uma música NCS.

**Limitações conhecidas:**
- Spotify pelo embed: playlists muito grandes podem vir cortadas (o embed mostra uma quantidade limitada de faixas; não testado acima de 50). Playlists privadas não funcionam.
- Cada música leva ~15 s para "preparar" (yt-dlp abrindo + desafio JS do YouTube) mais o download e a conversão.
- Os termos do YouTube não permitem baixar conteúdo protegido sem autorização — o aviso aparece na página.

### Depois das fases

- **2026-11-05 — barra de tempo:** clicar num ponto da barra não pulava (o Slider tratava o clique sozinho). Agora qualquer mudança feita pelo usuário pula na hora; arrastar o botão pula ao soltar (eventos de arraste do Thumb). Atualizações internas (timer, troca de música) não contam como pulo.
- **2026-11-06 — tela cheia "Tocando agora" (estilo YouTube Music):** abre ao clicar na capa da barra inferior; fecha com a seta ⌄ ou Esc. Capa grande, título/artista, barra de tempo, botões grandes (play branco redondo; aleatório/repetir apagados quando desligados, com um ponto quando ligados), volume. Fundo em degradê com a cor principal da capa (`CoverArt.BackgroundColor`: cor viva mais frequente, escurecida para ~30% de luminosidade), trocando suave a cada música. Painel "A seguir" com a fila (lista compacta: título + artista) ao lado, só com a janela larga (≥ 1000 px); botão para esconder.

## Como compilar e rodar

**Para usar:** abra `app\MusicPlayer.exe`. É a versão completa ("self-contained", ~196 MB): o .NET vai junto na pasta, então não precisa instalar nada.

**Para compilar** é preciso o **.NET 10 SDK** (Windows x64), de https://dotnet.microsoft.com/download/dotnet/10.0. O `build.ps1` procura o SDK sozinho (Arquivos de Programas, pasta do usuário ou PATH):

```powershell
.\build.ps1 -Run       # compila e abre (Debug)
.\build.ps1 -Release   # gera de novo a versão completa em .\app
```

> Atenção: o app do Claude roda num pacote isolado do Windows (MSIX). O que ele grava em `AppData` (o SDK instalado em `%LOCALAPPDATA%\Microsoft\dotnet`, as ferramentas de download e as configurações dos testes) fica numa cópia particular, invisível fora do app. Por isso o `build.ps1` não achava o SDK no seu terminal. Na primeira vez que você abrir o player, a página Downloads vai pedir para baixar as ferramentas de novo (um clique).

## Estrutura

```
src/MusicPlayer/
  App.xaml(.cs)             tema Fluent (ThemeMode=System); carrega Styles.xaml
  Styles.xaml               estilos compartilhados (botão de ícone, textos)
  MainWindow.xaml(.cs)      menu lateral, área da página, barra inferior, atalhos, soltar no menu
  Views/                    páginas (NowPlaying, Library, Playlist, Folders), TrackList (lista
                            reutilizável: menu, arrastar, ordenar), InputDialog
  ViewModels/MainViewModel  player + fila + navegação + playlists, salvar/restaurar
  ViewModels/Pages          uma classe por página; TrackPageViewModel define o que cada lista permite
  Services/AudioEngine      NAudio: arquivo → equalizador → volume → saída
  Services/Equalizer        ajustes do EQ + EqualizerSampleProvider (filtros biquad)
  ViewModels/EqualizerVM    barras, predefinições, Personalizado
  Services/Library          pastas, cache library.json, FileSystemWatcher
  Services/PlaylistStore    playlists.json
  Services/TrackCache       um objeto Track por arquivo (destaque "tocando" em todas as listas)
  Services/ToolManager      baixa/confere yt-dlp, ffmpeg e Deno
  Services/Downloader       fila de downloads (yt-dlp), busca no YouTube Music, tags
  Services/SpotifyReader    lê nomes de playlist/álbum/música do Spotify (embed público)
  Services/ProcessRunner    roda programas sem janela lendo a saída em UTF-8
  ViewModels/DownloadsPage  página Downloads
  Services/MusicFolders     uma pasta por playlist (só mexe no que o app baixou, pelo campo "purl" das tags)
  ViewModels/MainViewModel.Files  organizar, renomear pasta, excluir para a Lixeira
  Services/AppUpdater       versão nova pelo GitHub: baixa, confere o SHA-256 e troca os arquivos
  ViewModels/UpdateVM       aviso de versão nova
  Services/MediaControls    painel de mídia do Windows / teclas de mídia
  Services/CoverArt         capa embutida ou da pasta
  Services/AppSettings      settings.json
  Models/Track, Playlist    metadados (TagLib#)
```

Dados do app ficam em `%APPDATA%\MusicPlayer\` (settings.json, library.json, playlists.json).

## Observações

- Uso de memória medido na fase 1 (build Debug): ~160–180 MB tocando, CPU ~0,1%. Ficou acima da estimativa de 40–80 MB do plano; dá para otimizar depois (build Release, carregar a capa menor).
- Só MP3 foi testado com arquivos reais. FLAC e M4A passam pelo Media Foundation do Windows, e OGG pelo NAudio.Vorbis, mas ainda não foram tocados aqui.
- `yt-dlp` e `ffmpeg` não estão instalados (só fazem falta na fase 4).
- Fase 2 testada com uma biblioteca de teste (6 músicas): carga do cache, arquivo copiado/apagado com o app aberto, playlists, menu do botão direito, arrastar para reordenar e para a playlist do menu, tocar a partir da playlist e gravação dos arquivos. Não testado: biblioteca grande (milhares de músicas) e renomear pastas inteiras.
- Lição: pincéis do tema Fluent não podem ser congelados (`Freeze`); uma exceção dentro de `DragOver` cancela o arrastar sem nenhum erro visível.
- Fase 3: o som do equalizador não foi ouvido, só medido. Vale ouvir com fone e ajustar as predefinições ao seu gosto.
- Testes de interface: usar só UI Automation e PrintWindow (capturam só as janelas do app). Nada de mouse, teclado ou captura de tela: o usuário pode estar usando o PC.

## Versão 0.6.0: igualar ao celular e publicar

- **Pastas por playlist:** `Música\musics\<playlist>\`. Na primeira abertura o app separa, uma única vez, as músicas que ele mesmo baixou. As outras ficam onde estão. Renomear a playlist renomeia a pasta (mesmo com a música tocando); excluir a playlist mantém a pasta.
- **Seleção múltipla:** caixinhas na lista e barra com as ações. O que foi marcado continua valendo mesmo se a pesquisa esconder.
- **Atualização pelo app:** as versões do PC saem com `.\release-pc.ps1 -Version x.y.z -Notes "..."`, com a tag `pc-vx.y.z` e **sem** virar a "latest" do GitHub, porque o app do celular usa a "latest" para achar o APK dele.
- **Testes:** `MUSICPLAYER_DATA` troca a pasta de dados, para testar sem tocar nas playlists e configurações de verdade.
