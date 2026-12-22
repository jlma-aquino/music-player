using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MusicPlayer.Infrastructure;
using MusicPlayer.Models;
using MusicPlayer.Services;
using MusicPlayer.Views;

namespace MusicPlayer.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private const string AppName = "Music Player";

    // Glifos da fonte Segoe MDL2 Assets / Segoe Fluent Icons.
    private const string GlyphPlay = "", GlyphPause = "";
    private const string GlyphRepeatAll = "", GlyphRepeatOne = "";
    private const string GlyphMute = "", GlyphVol0 = "", GlyphVol1 = "", GlyphVol2 = "", GlyphVol3 = "";

    private readonly AudioEngine _engine = new();
    private readonly MediaControls? _media;
    private readonly DispatcherTimer _timer;
    private readonly DispatcherTimer _statusTimer;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly Random _random = new();
    private readonly Dictionary<string, PlaylistPageViewModel> _playlistPages = [];

    /// <summary>Ordem de reprodução quando o shuffle está ligado (a fila visível não muda).</summary>
    private List<Track> _shuffleOrder = [];

    /// <summary>Fila de reprodução.</summary>
    public ObservableCollection<Track> Tracks { get; } = [];
    public Library Library { get; } = new();
    public PlaylistStore Playlists { get; } = new();
    public EqualizerViewModel Equalizer { get; }
    public ToolManager Tools { get; } = new();
    public Downloader Downloader { get; }
    public UpdateViewModel Updates { get; }

    private string _downloadFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "musics");

    public MainViewModel()
    {
        _engine.TrackEnded += (_, _) => _dispatcher.BeginInvoke(OnTrackEnded);
        _engine.PlaybackError += (_, ex) => _dispatcher.BeginInvoke(() =>
        {
            ShowStatus($"Erro na reprodução: {ex.Message}");
            RefreshPlayState();
        });

        try
        {
            _media = new MediaControls();
            _media.ButtonPressed += b => _dispatcher.BeginInvoke(() => OnMediaButton(b));
        }
        catch
        {
            _media = null; // sem painel de mídia do Windows; o resto funciona normalmente
        }

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _timer.Tick += (_, _) => RefreshPosition();
        _timer.Start();

        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        _statusTimer.Tick += (_, _) => { _statusTimer.Stop(); Status = ""; };

        Tracks.CollectionChanged += OnTracksChanged;
        Equalizer = new EqualizerViewModel(_engine.Equalizer);
        Downloader = new Downloader(Tools, DownloadFolderFor, OnDownloadCompletedAsync);

        Updates = new UpdateViewModel(() => Downloader.Jobs.Any(j => j.CanCancel));

        NowPlayingPage = new NowPlayingPageViewModel(this);
        FoldersPage = new FoldersPageViewModel(this, Library);
        LibraryPage = new LibraryPageViewModel(this, Library, FoldersPage);
        DownloadsPage = new DownloadsPageViewModel(this, Tools, Downloader, () => _downloadFolder, f => _downloadFolder = f);
        NavItems =
        [
            new NavItem("", "Tocando agora", NowPlayingPage),
            new NavItem("", "Músicas", LibraryPage),
            new NavItem("", "Pastas", FoldersPage),
            new NavItem("", "Downloads", DownloadsPage),
        ];
        _selectedNav = NavItems[0];
        _currentPage = NowPlayingPage;

        PlayPauseCommand = new RelayCommand(PlayPause);
        NextCommand = new RelayCommand(() => _ = NextAsync(), () => Tracks.Count > 0);
        PreviousCommand = new RelayCommand(() => _ = PreviousAsync(), () => Tracks.Count > 0);
        ToggleShuffleCommand = new RelayCommand(() => IsShuffle = !IsShuffle);
        CycleRepeatCommand = new RelayCommand(() => Repeat = Repeat switch
        {
            RepeatMode.Off => RepeatMode.All,
            RepeatMode.All => RepeatMode.One,
            _ => RepeatMode.Off,
        });
        ToggleMuteCommand = new RelayCommand(() => IsMuted = !IsMuted);
        OpenFilesCommand = new RelayCommand(OpenFiles);
        OpenFolderCommand = new RelayCommand(OpenFolder);
        ClearQueueCommand = new RelayCommand(ClearQueue, () => Tracks.Count > 0);
        SaveQueueAsPlaylistCommand = new RelayCommand(SaveQueueAsPlaylist, () => Tracks.Count > 0);
        NewPlaylistCommand = new RelayCommand(() => NewPlaylistFrom([]));
        PlayPlaylistCommand = new RelayCommand(p => { if (p is Playlist pl) _ = PlayCollectionAsync(pl.Tracks.ToList()); });
        RenamePlaylistCommand = new RelayCommand(p => { if (p is Playlist pl) RenamePlaylist(pl); });
        DeletePlaylistCommand = new RelayCommand(p => { if (p is Playlist pl) DeletePlaylist(pl); });
    }

    #region Comandos

    public ICommand PlayPauseCommand { get; }
    public ICommand NextCommand { get; }
    public ICommand PreviousCommand { get; }
    public ICommand ToggleShuffleCommand { get; }
    public ICommand CycleRepeatCommand { get; }
    public ICommand ToggleMuteCommand { get; }
    public ICommand OpenFilesCommand { get; }
    public ICommand OpenFolderCommand { get; }
    public ICommand ClearQueueCommand { get; }
    public ICommand SaveQueueAsPlaylistCommand { get; }
    public ICommand NewPlaylistCommand { get; }
    public ICommand PlayPlaylistCommand { get; }
    public ICommand RenamePlaylistCommand { get; }
    public ICommand DeletePlaylistCommand { get; }

    #endregion

    #region Navegação

    public NowPlayingPageViewModel NowPlayingPage { get; }
    public LibraryPageViewModel LibraryPage { get; }
    public FoldersPageViewModel FoldersPage { get; }
    public DownloadsPageViewModel DownloadsPage { get; }
    public IReadOnlyList<NavItem> NavItems { get; }

    private PageViewModel _currentPage;
    public PageViewModel CurrentPage
    {
        get => _currentPage;
        private set => Set(ref _currentPage, value);
    }

    private NavItem? _selectedNav;
    /// <summary>Item fixo selecionado no menu (Tocando agora, Músicas, Pastas).</summary>
    public NavItem? SelectedNav
    {
        get => _selectedNav;
        set
        {
            if (!Set(ref _selectedNav, value) || value is null) return;
            SelectedPlaylist = null;
            CurrentPage = value.Page;
        }
    }

    private Playlist? _selectedPlaylist;
    /// <summary>Playlist selecionada no menu.</summary>
    public Playlist? SelectedPlaylist
    {
        get => _selectedPlaylist;
        set
        {
            if (!Set(ref _selectedPlaylist, value) || value is null) return;
            SelectedNav = null;
            CurrentPage = PageFor(value);
        }
    }

    public void Navigate(PageViewModel page)
    {
        if (page is PlaylistPageViewModel pp) SelectedPlaylist = pp.Playlist;
        else if (NavItems.FirstOrDefault(n => n.Page == page) is { } nav) SelectedNav = nav;
    }

    private PlaylistPageViewModel PageFor(Playlist playlist)
    {
        if (!_playlistPages.TryGetValue(playlist.Id, out var page))
            _playlistPages[playlist.Id] = page = new PlaylistPageViewModel(this, playlist);
        return page;
    }

    private PageViewModel? PageForKey(string key)
    {
        if (key.StartsWith("playlist:"))
        {
            var id = key["playlist:".Length..];
            return Playlists.Playlists.FirstOrDefault(p => p.Id == id) is { } pl ? PageFor(pl) : null;
        }
        return NavItems.FirstOrDefault(n => n.Page.Key == key)?.Page;
    }

    #endregion

    #region Propriedades do player

    private Track? _currentTrack;
    public Track? CurrentTrack
    {
        get => _currentTrack;
        private set
        {
            if (_currentTrack == value) return;
            if (_currentTrack is not null) _currentTrack.IsCurrent = false;
            _currentTrack = value;
            if (value is not null) value.IsCurrent = true;
            OnPropertyChanged();
            OnPropertyChanged(nameof(NowTitle));
            OnPropertyChanged(nameof(NowArtist));
            OnPropertyChanged(nameof(NowAlbum));
            OnPropertyChanged(nameof(WindowTitle));
            OnPropertyChanged(nameof(HasTrack));
        }
    }

    public bool HasTrack => CurrentTrack is not null;
    public string NowTitle => CurrentTrack?.Title ?? "Nada tocando";
    public string NowArtist => CurrentTrack?.ArtistDisplay ?? "";
    public string NowAlbum => CurrentTrack?.Album ?? "";
    public string WindowTitle => CurrentTrack is null ? AppName : $"{CurrentTrack.Title} — {AppName}";

    private ImageSource? _coverImage;
    public ImageSource? CoverImage
    {
        get => _coverImage;
        private set
        {
            if (Set(ref _coverImage, value)) OnPropertyChanged(nameof(HasCover));
        }
    }
    public bool HasCover => CoverImage is not null;

    private Color _coverColor = CoverArt.DefaultBackground;
    /// <summary>Cor de fundo da tela cheia, tirada da capa.</summary>
    public Color CoverColor
    {
        get => _coverColor;
        private set => Set(ref _coverColor, value);
    }

    private bool _isPlaying;
    public bool IsPlaying
    {
        get => _isPlaying;
        private set
        {
            if (!Set(ref _isPlaying, value)) return;
            OnPropertyChanged(nameof(PlayPauseGlyph));
            OnPropertyChanged(nameof(PlayPauseTip));
        }
    }
    public string PlayPauseGlyph => IsPlaying ? GlyphPause : GlyphPlay;
    public string PlayPauseTip => IsPlaying ? "Pausar (Espaço)" : "Tocar (Espaço)";

    private double _position;
    private bool _positionFromEngine;

    /// <summary>
    /// Posição em segundos, ligada à barra de tempo. Quando quem muda é o usuário (clique na barra,
    /// teclado, acessibilidade), pula na hora; durante o arraste do botão, só pula ao soltar.
    /// </summary>
    public double Position
    {
        get => _position;
        set
        {
            if (!Set(ref _position, value)) return;
            OnPropertyChanged(nameof(PositionText));
            if (!_positionFromEngine && !IsSeeking) SeekTo(value);
        }
    }

    /// <summary>Atualiza a barra com a posição real do áudio (não é um pedido para pular).</summary>
    private void SetPositionFromEngine(double seconds) => SetTimeline(Duration, seconds);

    /// <summary>
    /// Troca duração e posição juntas sem disparar um pulo. Ao trocar a duração, a barra pode
    /// ajustar o próprio valor ao novo máximo e devolvê-lo para Position — isso não é o usuário.
    /// </summary>
    private void SetTimeline(double duration, double position)
    {
        _positionFromEngine = true;
        try
        {
            Position = 0;
            Duration = duration;
            Position = position;
        }
        finally
        {
            _positionFromEngine = false;
        }
    }
    public string PositionText => TimeFormat.Format(Position);

    private double _duration;
    public double Duration
    {
        get => _duration;
        private set
        {
            if (Set(ref _duration, value)) OnPropertyChanged(nameof(DurationText));
        }
    }
    public string DurationText => TimeFormat.Format(Duration);

    /// <summary>Verdadeiro enquanto o usuário arrasta a barra de tempo.</summary>
    public bool IsSeeking { get; private set; }

    private double _volume = 70;
    /// <summary>0 a 100.</summary>
    public double Volume
    {
        get => _volume;
        set
        {
            value = Math.Clamp(value, 0, 100);
            if (!Set(ref _volume, value)) return;
            if (value > 0 && IsMuted) IsMuted = false;
            ApplyVolume();
            OnPropertyChanged(nameof(VolumeGlyph));
            OnPropertyChanged(nameof(VolumeText));
        }
    }
    public string VolumeText => $"{Math.Round(Volume)}";

    private bool _isMuted;
    public bool IsMuted
    {
        get => _isMuted;
        set
        {
            if (!Set(ref _isMuted, value)) return;
            ApplyVolume();
            OnPropertyChanged(nameof(VolumeGlyph));
        }
    }
    public string VolumeGlyph =>
        IsMuted ? GlyphMute :
        Volume <= 0 ? GlyphVol0 :
        Volume < 34 ? GlyphVol1 :
        Volume < 67 ? GlyphVol2 : GlyphVol3;

    private bool _isShuffle;
    public bool IsShuffle
    {
        get => _isShuffle;
        set => SetShuffle(value, null);
    }
    public string ShuffleTip => IsShuffle ? "Ordem aleatória: ligada" : "Ordem aleatória: desligada";

    private RepeatMode _repeat;
    public RepeatMode Repeat
    {
        get => _repeat;
        set
        {
            if (!Set(ref _repeat, value)) return;
            OnPropertyChanged(nameof(RepeatGlyph));
            OnPropertyChanged(nameof(IsRepeatActive));
            OnPropertyChanged(nameof(RepeatTip));
        }
    }
    public string RepeatGlyph => Repeat == RepeatMode.One ? GlyphRepeatOne : GlyphRepeatAll;
    public bool IsRepeatActive => Repeat != RepeatMode.Off;
    public string RepeatTip => Repeat switch
    {
        RepeatMode.All => "Repetir: todas",
        RepeatMode.One => "Repetir: uma",
        _ => "Repetir: desligado",
    };

    private string _status = "";
    /// <summary>Mensagem curta no rodapé; some sozinha depois de alguns segundos.</summary>
    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    public void ShowStatus(string message)
    {
        Status = message;
        _statusTimer.Stop();
        if (message.Length > 0) _statusTimer.Start();
    }

    public bool IsQueueEmpty => Tracks.Count == 0;
    public string QueueSummary => Tracks.Count == 0 ? "" : TrackSummary.Describe(Tracks);

    #endregion

    #region Reprodução

    public void PlayPause()
    {
        if (CurrentTrack is null || !_engine.IsLoaded)
        {
            var first = CurrentTrack ?? (IsShuffle ? _shuffleOrder.FirstOrDefault() : Tracks.FirstOrDefault());
            if (first is not null) _ = LoadTrackAsync(first, autoPlay: true);
            return;
        }

        if (_engine.IsPlaying)
        {
            _engine.Pause();
        }
        else
        {
            if (_engine.TotalTime - _engine.CurrentTime < TimeSpan.FromMilliseconds(300))
                _engine.Seek(TimeSpan.Zero);
            _engine.Play();
        }
        RefreshPlayState();
        RefreshPosition();
    }

    /// <summary>Toca uma música que já está na fila.</summary>
    public Task PlayTrackAsync(Track track) => LoadTrackAsync(track, autoPlay: true);

    /// <summary>Substitui a fila por estas músicas e começa a tocar (da escolhida, ou da primeira/aleatória).</summary>
    public async Task PlayCollectionAsync(IReadOnlyList<Track> tracks, Track? start = null, bool shuffle = false)
    {
        if (tracks.Count == 0) return;

        Tracks.Clear();
        foreach (var t in tracks.Distinct()) Tracks.Add(t);

        if (shuffle || IsShuffle)
        {
            start ??= Tracks[_random.Next(Tracks.Count)];
            SetShuffle(true, start);
        }
        start ??= Tracks[0];
        await LoadTrackAsync(start, autoPlay: true);
    }

    public async Task NextAsync()
    {
        var next = Neighbor(+1, wrap: true);
        if (next is not null) await LoadTrackAsync(next, autoPlay: IsPlaying || CurrentTrack is null);
    }

    public async Task PreviousAsync()
    {
        // Como no Media Player: depois de 3 s, "anterior" volta ao começo da música atual.
        if (CurrentTrack is not null && _engine.CurrentTime > TimeSpan.FromSeconds(3))
        {
            SeekTo(0);
            return;
        }
        var previous = Neighbor(-1, wrap: true);
        if (previous is not null) await LoadTrackAsync(previous, autoPlay: IsPlaying || CurrentTrack is null);
    }

    public void BeginSeek() => IsSeeking = true;

    public void EndSeek(double seconds)
    {
        SeekTo(seconds);
        IsSeeking = false;
    }

    public void SeekTo(double seconds)
    {
        if (!_engine.IsLoaded) return;
        _engine.Seek(TimeSpan.FromSeconds(seconds));
        SetPositionFromEngine(_engine.CurrentTime.TotalSeconds);
    }

    /// <summary>Pula alguns segundos para frente (positivo) ou para trás (negativo).</summary>
    public void SeekBy(double seconds) => SeekTo(_engine.CurrentTime.TotalSeconds + seconds);

    /// <returns>Falso se o arquivo não pôde ser aberto.</returns>
    private async Task<bool> LoadTrackAsync(Track track, bool autoPlay, double startAt = 0)
    {
        try
        {
            _engine.Load(track.FilePath);
        }
        catch (Exception ex)
        {
            _engine.Close();
            CurrentTrack = track;
            CoverImage = null;
            CoverColor = CoverArt.DefaultBackground;
            SetTimeline(0, 0);
            RefreshPlayState();
            var reason = File.Exists(track.FilePath) ? ex.Message : "o arquivo não existe mais";
            ShowStatus($"Não foi possível abrir \"{Path.GetFileName(track.FilePath)}\": {reason}");
            return false;
        }

        CurrentTrack = track;
        var total = _engine.TotalTime.TotalSeconds;
        if (startAt > 0 && startAt < total - 1) _engine.Seek(TimeSpan.FromSeconds(startAt));
        SetTimeline(total, _engine.CurrentTime.TotalSeconds);
        if (autoPlay) _engine.Play();
        RefreshPlayState();

        var (cover, color) = await Task.Run(() =>
        {
            var bytes = CoverArt.Load(track.FilePath);
            return (bytes, CoverArt.BackgroundColor(bytes));
        });
        if (CurrentTrack != track) return true; // o usuário já trocou de música
        CoverImage = CoverArt.ToImage(cover, 800); // 800 px: nítida também na tela cheia
        CoverColor = color;
        if (_media is not null)
        {
            try { await _media.UpdateTrackAsync(track, cover); } catch { }
        }
        return true;
    }

    private async void OnTrackEnded()
    {
        if (CurrentTrack is null) return;

        if (Repeat == RepeatMode.One)
        {
            _engine.Seek(TimeSpan.Zero);
            _engine.Play();
            RefreshPlayState();
            return;
        }

        // Pula arquivos que não abrem (ex.: apagados), sem ficar em loop.
        bool wrap = Repeat == RepeatMode.All;
        for (int attempt = 0; attempt < Tracks.Count; attempt++)
        {
            var next = Neighbor(+1, wrap);
            if (next is null) break;
            if (await LoadTrackAsync(next, autoPlay: true)) return;
        }

        // Fim da fila: volta ao início da última música, pausado.
        if (_engine.IsLoaded) _engine.Seek(TimeSpan.Zero);
        RefreshPlayState();
        RefreshPosition();
    }

    /// <summary>Próxima (+1) ou anterior (-1) na ordem atual de reprodução.</summary>
    private Track? Neighbor(int direction, bool wrap)
    {
        IList<Track> order = IsShuffle ? _shuffleOrder : Tracks;
        if (order.Count == 0) return null;
        if (CurrentTrack is null) return direction > 0 ? order[0] : order[^1];

        int index = order.IndexOf(CurrentTrack);
        if (index < 0) return order[0];

        int target = index + direction;
        if (target >= 0 && target < order.Count) return order[target];
        if (!wrap) return null;
        return direction > 0 ? order[0] : order[^1];
    }

    private void SetShuffle(bool value, Track? first)
    {
        if (value) BuildShuffleOrder(first ?? CurrentTrack);
        else _shuffleOrder = [];
        if (!Set(ref _isShuffle, value, nameof(IsShuffle))) return;
        OnPropertyChanged(nameof(ShuffleTip));
    }

    private void BuildShuffleOrder(Track? first)
    {
        var list = Tracks.ToList();
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = _random.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
        // A música inicial vira a primeira, para o aleatório seguir a partir dela.
        if (first is not null && list.Remove(first)) list.Insert(0, first);
        _shuffleOrder = list;
    }

    private void AddToShuffleOrder(Track track)
    {
        // Entra em posição aleatória depois da música atual.
        int start = CurrentTrack is null ? 0 : _shuffleOrder.IndexOf(CurrentTrack) + 1;
        _shuffleOrder.Insert(_random.Next(start, _shuffleOrder.Count + 1), track);
    }

    private void ApplyVolume()
    {
        // Curva quadrática: o meio da barra soa como "metade do volume" para o ouvido.
        var linear = IsMuted ? 0 : Volume / 100.0;
        _engine.Volume = (float)(linear * linear);
    }

    private void RefreshPlayState()
    {
        IsPlaying = _engine.IsPlaying;
        _media?.SetPlaying(_engine.IsLoaded ? IsPlaying : null);
    }

    private void RefreshPosition()
    {
        if (!IsSeeking && _engine.IsLoaded) SetPositionFromEngine(_engine.CurrentTime.TotalSeconds);
        if (IsPlaying != _engine.IsPlaying) RefreshPlayState();
    }

    private void OnMediaButton(MediaButton button)
    {
        switch (button)
        {
            case MediaButton.Play when !IsPlaying:
            case MediaButton.Pause when IsPlaying:
                PlayPause();
                break;
            case MediaButton.Stop:
                if (IsPlaying) PlayPause();
                SeekTo(0);
                break;
            case MediaButton.Next:
                _ = NextAsync();
                break;
            case MediaButton.Previous:
                _ = PreviousAsync();
                break;
        }
    }

    #endregion

    #region Fila

    private void OpenFiles()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Adicionar músicas à fila",
            Multiselect = true,
            Filter = "Arquivos de áudio|" + string.Join(";", Track.SupportedExtensions.Select(e => "*" + e)) +
                     "|Todos os arquivos|*.*",
        };
        if (dialog.ShowDialog() == true) _ = AddPathsAsync(dialog.FileNames);
    }

    private void OpenFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Adicionar pasta à fila", Multiselect = true };
        if (dialog.ShowDialog() == true) _ = AddPathsAsync(dialog.FolderNames);
    }

    /// <summary>Adiciona arquivos e pastas (com subpastas) à fila. Começa a tocar se nada estiver carregado.</summary>
    public async Task AddPathsAsync(IEnumerable<string> paths, bool autoPlay = true)
    {
        var input = paths.ToList();
        ShowStatus("Procurando músicas…");
        var files = await Task.Run(() => AudioFiles.Expand(input));
        var tracks = await TrackCache.ResolveAsync(files);
        var added = AddToQueueCore(tracks);

        ShowStatus(tracks.Count == 0 ? "Nenhuma música compatível encontrada (MP3, FLAC, M4A, WAV, OGG)." : "");
        if (autoPlay && CurrentTrack is null && added.Count > 0) await LoadTrackAsync(added[0], autoPlay: true);
    }

    public void AddToQueue(IReadOnlyList<Track> tracks)
    {
        var added = AddToQueueCore(tracks);
        ShowStatus(added.Count switch
        {
            0 => "Essas músicas já estão na fila.",
            1 => "1 música adicionada à fila.",
            var n => $"{n} músicas adicionadas à fila.",
        });
    }

    private List<Track> AddToQueueCore(IEnumerable<Track> tracks)
    {
        var existing = Tracks.ToHashSet();
        var added = tracks.Where(existing.Add).ToList();
        foreach (var t in added)
        {
            Tracks.Add(t);
            if (IsShuffle) AddToShuffleOrder(t);
        }
        return added;
    }

    /// <summary>Coloca as músicas logo depois da atual (inclusive no modo aleatório).</summary>
    public void PlayNext(IReadOnlyList<Track> tracks)
    {
        var list = tracks.Where(t => t != CurrentTrack).Distinct().ToList();
        if (list.Count == 0) return;

        int index = CurrentTrack is null ? 0 : Tracks.IndexOf(CurrentTrack) + 1;
        Tracks.InsertOrMove(list, index);
        if (IsShuffle)
        {
            foreach (var t in list) _shuffleOrder.Remove(t);
            int shuffleIndex = CurrentTrack is null ? 0 : _shuffleOrder.IndexOf(CurrentTrack) + 1;
            _shuffleOrder.InsertRange(shuffleIndex, list);
        }
        ShowStatus(list.Count == 1 ? $"\"{list[0].Title}\" vai tocar em seguida." : $"{list.Count} músicas vão tocar em seguida.");
    }

    /// <summary>Arrastar e soltar na fila: insere na posição (ou reordena as que já estão).</summary>
    public void InsertIntoQueue(IReadOnlyList<Track> tracks, int index)
    {
        var existing = Tracks.ToHashSet();
        var newOnes = tracks.Where(t => !existing.Contains(t)).Distinct().ToList();
        Tracks.InsertOrMove(tracks, index);
        if (IsShuffle) foreach (var t in newOnes) AddToShuffleOrder(t);
        if (CurrentTrack is null && newOnes.Count > 0) _ = LoadTrackAsync(newOnes[0], autoPlay: true);
    }

    public void RemoveFromQueue(IReadOnlyList<Track> tracks)
    {
        foreach (var t in tracks.ToList()) RemoveTrack(t);
    }

    public void RemoveTrack(Track track)
    {
        if (track == CurrentTrack) StopAndUnload();
        _shuffleOrder.Remove(track);
        Tracks.Remove(track);
    }

    private void ClearQueue()
    {
        StopAndUnload();
        _shuffleOrder = [];
        Tracks.Clear();
    }

    private void StopAndUnload()
    {
        _engine.Close();
        CurrentTrack = null;
        CoverImage = null;
        CoverColor = CoverArt.DefaultBackground;
        SetTimeline(0, 0);
        RefreshPlayState();
        _ = _media?.UpdateTrackAsync(null, null);
    }

    private void OnTracksChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        CommandManager.InvalidateRequerySuggested(); // Próxima/Anterior/Limpar dependem da fila
        OnPropertyChanged(nameof(IsQueueEmpty));
        OnPropertyChanged(nameof(QueueSummary));
    }

    public void ShowInExplorer(Track track)
    {
        if (!File.Exists(track.FilePath))
        {
            ShowStatus("O arquivo não existe mais.");
            return;
        }
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{track.FilePath}\"") { UseShellExecute = true });
    }

    #endregion

    #region Playlists

    /// <summary>Cria uma playlist (vazia ou com estas músicas), pedindo o nome. Devolve falso se a pessoa cancelou.</summary>
    public bool NewPlaylistFrom(IReadOnlyList<Track> tracks)
    {
        var name = InputDialog.Ask("Nova playlist", "Nome da playlist:", Playlists.UniqueName("Nova playlist"));
        if (string.IsNullOrWhiteSpace(name)) return false;
        var playlist = Playlists.Create(name, tracks);
        _ = OrganizeAsync(playlist);
        if (tracks.Count == 0) Navigate(PageFor(playlist));
        else ShowStatus($"Playlist \"{name}\" criada com {Describe(tracks.Count)}.");
        return true;
    }

    private void SaveQueueAsPlaylist()
    {
        var name = InputDialog.Ask("Salvar fila como playlist", "Nome da playlist:",
            Playlists.UniqueName($"Fila de {DateTime.Now:dd/MM}"));
        if (string.IsNullOrWhiteSpace(name)) return;
        _ = OrganizeAsync(Playlists.Create(name, Tracks));
        ShowStatus($"Playlist \"{name}\" criada com {Describe(Tracks.Count)}.");
    }

    public void AddToPlaylist(Playlist playlist, IReadOnlyList<Track> tracks)
    {
        var existing = playlist.Tracks.ToHashSet();
        var added = tracks.Where(existing.Add).ToList();
        foreach (var t in added) playlist.Tracks.Add(t);
        _ = OrganizeAsync(playlist);
        ShowStatus(added.Count == 0
            ? $"Essas músicas já estão em \"{playlist.Name}\"."
            : $"{Describe(added.Count)} adicionada{(added.Count == 1 ? "" : "s")} a \"{playlist.Name}\".");
    }

    /// <summary>Músicas arrastadas para dentro da playlist.</summary>
    public void InsertIntoPlaylist(Playlist playlist, IReadOnlyList<Track> tracks, int index)
    {
        playlist.Tracks.InsertOrMove(tracks, index);
        _ = OrganizeAsync(playlist);
    }

    public void RenamePlaylist(Playlist playlist)
    {
        var name = InputDialog.Ask("Renomear playlist", "Novo nome:", playlist.Name);
        if (string.IsNullOrWhiteSpace(name) || name == playlist.Name) return;
        var oldName = playlist.Name;
        playlist.Name = name;
        _ = RenameFolderAsync(playlist, oldName);
    }

    public void DeletePlaylist(Playlist playlist)
    {
        var answer = MessageBox.Show(Application.Current.MainWindow,
            $"Excluir a playlist \"{playlist.Name}\"?\n\nAs músicas não são apagadas do computador.",
            "Excluir playlist", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return;

        if (CurrentPage is PlaylistPageViewModel pp && pp.Playlist == playlist) Navigate(LibraryPage);
        Playlists.Delete(playlist);
        _playlistPages.Remove(playlist.Id);
    }

    private static string Describe(int count) => count == 1 ? "1 música" : $"{count} músicas";

    #endregion

    #region Downloads

    /// <summary>Música baixada: garante que a pasta está na biblioteca e coloca na playlist escolhida.</summary>
    private async Task OnDownloadCompletedAsync(DownloadJob job)
    {
        var path = job.FilePath!;
        // A biblioteca acompanha a pasta principal; as das playlists ficam dentro dela.
        if (!Library.IsInFolders(path))
        {
            var folder = Path.GetDirectoryName(path)!;
            bool insideRoot = path.StartsWith(Path.TrimEndingDirectorySeparator(_downloadFolder) + "\\", StringComparison.OrdinalIgnoreCase);
            await Library.AddFolderAsync(insideRoot ? _downloadFolder : folder);
        }

        var track = (await TrackCache.ResolveAsync([path]))[0];
        job.Track = track;
        if (job.Playlist is not { } playlist || !Playlists.Playlists.Contains(playlist) || playlist.Tracks.Contains(track))
            return;

        // Downloads em paralelo terminam fora de ordem: entra antes da primeira música do mesmo
        // link que vem depois dela na lista original (assim a playlist fica na ordem do Spotify/YouTube).
        var later = Downloader.Jobs
            .Where(j => j.Batch == job.Batch && j.SourceIndex > job.SourceIndex && j.State == DownloadState.Done)
            .Select(j => j.Track)
            .OfType<Track>()
            .ToHashSet();
        int index = playlist.Tracks.Count;
        for (int i = 0; i < playlist.Tracks.Count; i++)
        {
            if (later.Contains(playlist.Tracks[i])) { index = i; break; }
        }
        playlist.Tracks.Insert(index, track);

        // Playlist renomeada durante o download: o arquivo saiu na pasta antiga.
        var target = MusicFolders.For(_downloadFolder, playlist.Name);
        if (!MusicFolders.IsDirectlyIn(track.FilePath, target))
        {
            var oldFolder = Path.GetDirectoryName(track.FilePath)!;
            await MoveTracksAsync([(track, target)]);
            if (!MusicFolders.SameFolder(oldFolder, _downloadFolder)) MusicFolders.DeleteIfEmpty(oldFolder);
        }
    }

    #endregion

    #region Salvar e restaurar

    public async Task RestoreAsync()
    {
        var s = AppSettings.Load();
        Volume = s.Volume;
        IsMuted = s.Muted;
        ApplyVolume();
        Repeat = s.Repeat;
        Equalizer.Restore(s.EqEnabled, s.EqPreset, s.EqCustomGains);
        if (!string.IsNullOrWhiteSpace(s.DownloadFolder)) _downloadFolder = s.DownloadFolder;
        _foldersOrganized = s.FoldersOrganized;
        Updates.Restore(s.LastUpdateCheckUtc, s.DismissedVersion);

        Library.LoadCache();
        await Playlists.LoadAsync();

        var queue = await TrackCache.ResolveAsync(s.Queue.Where(File.Exists));
        AddToQueueCore(queue);
        SetShuffle(s.Shuffle, null);

        if (s.CurrentIndex >= 0 && s.CurrentIndex < s.Queue.Count &&
            Tracks.FirstOrDefault(t => t.FilePath.Equals(s.Queue[s.CurrentIndex], StringComparison.OrdinalIgnoreCase)) is { } track)
        {
            if (IsShuffle) BuildShuffleOrder(track);
            await LoadTrackAsync(track, autoPlay: false, startAt: s.PositionSeconds);
        }

        if (PageForKey(s.Page) is { } page) Navigate(page);

        await OrganizeOnceAsync();
        await Library.StartAsync();
        await Updates.CheckOnStartAsync();
    }

    public void Save()
    {
        var eq = Equalizer.Snapshot();
        new AppSettings
        {
            Volume = Volume,
            Muted = IsMuted,
            Shuffle = IsShuffle,
            Repeat = Repeat,
            Queue = Tracks.Select(t => t.FilePath).ToList(),
            CurrentIndex = CurrentTrack is null ? -1 : Tracks.IndexOf(CurrentTrack),
            PositionSeconds = _engine.IsLoaded ? _engine.CurrentTime.TotalSeconds : 0,
            Page = CurrentPage.Key,
            EqEnabled = eq.Enabled,
            EqPreset = eq.Preset,
            EqCustomGains = eq.CustomGains,
            DownloadFolder = _downloadFolder,
            FoldersOrganized = _foldersOrganized,
            LastUpdateCheckUtc = Updates.LastCheckUtc,
            DismissedVersion = Updates.DismissedVersion,
        }.Save();
        Playlists.Save();
    }

    #endregion

    public void Dispose()
    {
        _timer.Stop();
        _statusTimer.Stop();
        Downloader.CancelAll(); // encerra o yt-dlp se estiver baixando
        _engine.Dispose();
        _media?.Dispose();
        Library.Dispose();
    }
}
