# Music Player

Player de música para **Windows** e **Android**, feito para uso pessoal: biblioteca, playlists, fila, equalizador de 10 bandas e downloads de músicas pelo link do YouTube ou do Spotify.

## Android

**Instalar:** baixe o `.apk` da [última versão](../../releases/latest) no celular e abra o arquivo. O Android pede para permitir a instalação de "apps desconhecidos" pelo navegador ou gerenciador de arquivos. Depois disso o próprio app avisa quando sai versão nova e se atualiza: ele baixa e você confirma em "Instalar".

- Toca com a **tela desligada** gastando pouca bateria. O som sai pelo chip de áudio (offload), e o processador fica perto de 1%.
- **Equalizador** de 10 bandas com predefinições. O modo econômico usa o equalizador do chip, e o modo preciso usa o filtro do app, idêntico ao do PC.
- **Playlists** e fila "A seguir" com arrastar para reordenar.
- **Downloads:** cole um link ou use **Compartilhar → Music Player** no YouTube ou no Spotify. As músicas vão para `Música/Music Player`, com capa e nomes certos.
- Requisitos: Android 8.0 ou mais novo, celular de 64 bits (arm64).

## Windows

**Instalar:** baixe o [MusicPlayer-Windows.zip](../../releases/download/pc-v0.6.0/MusicPlayer-Windows.zip), extraia a pasta onde quiser (ex.: Documentos) e abra o `MusicPlayer.exe`. Não precisa instalar o .NET. Como o app não tem assinatura paga, o Windows pode mostrar "O Windows protegeu o computador": clique em **Mais informações → Executar assim mesmo**. Depois disso o próprio app avisa quando sai versão nova e se atualiza.

- **Biblioteca** que acompanha as pastas escolhidas, playlists, fila com arrastar e soltar, equalizador de 10 bandas e tela cheia "Tocando agora".
- **Seleção de várias músicas** pelas caixinhas (ou Ctrl/Shift): adicionar à playlist, remover ou excluir do computador (vão para a Lixeira).
- **Downloads:** cole um link do YouTube ou do Spotify. Cada playlist baixada fica na sua própria pasta. Na primeira vez a página Downloads pede para baixar as ferramentas (~150 MB).
- Requisitos: Windows 10 (1809) ou 11, 64 bits.
- Feito em C# / .NET 10 / WPF, com áudio pelo NAudio. Para compilar, rode `.\build.ps1` (ou `.\build.ps1 -Release` para gerar a versão completa na pasta `app\`).
## Compilar o Android

Precisa do JDK 21 e do Android SDK (compileSdk 37.2). Os caminhos estão em `android\build.ps1`, ajuste para os seus:

```powershell
cd android
.\build.ps1 -Release            # gera app\build\outputs\apk\release\app-release.apk
.\build.ps1 -Release -Install   # e instala no celular conectado pelo adb
```

Sem a pasta `android/signing` (que não vai para o Git), o APK sai assinado com a sua chave de teste. Ele funciona, mas não recebe as atualizações publicadas aqui, porque o Android só aceita atualizar um app assinado com a mesma chave.

## Aviso

Baixe só o que você tem direito de baixar: os termos do YouTube não permitem baixar conteúdo protegido sem autorização. Os downloads usam o [yt-dlp](https://github.com/yt-dlp/yt-dlp) (pelo [youtubedl-android](https://github.com/JunkFood02/youtubedl-android)) e o ffmpeg.

Os planos e o histórico de cada fase estão em [PLANO.md](PLANO.md) (Windows) e [PLANO-CELULAR.md](PLANO-CELULAR.md) (Android).
