using System.Collections;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Input;
using MusicPlayer.Infrastructure;
using MusicPlayer.Models;
using MusicPlayer.Services;

namespace MusicPlayer.ViewModels;

/// <summary>Item fixo do menu lateral.</summary>
public sealed record NavItem(string Glyph, string Title, PageViewModel Page);

public abstract class PageViewModel(MainViewModel player) : ObservableObject
{
    public MainViewModel Player { get; } = player;

    /// <summary>Identificador para lembrar a página aberta entre execuções.</summary>
    public abstract string Key { get; }
}

/// <summary>Página que mostra uma lista de músicas (fila, biblioteca ou playlist).</summary>
public abstract class TrackPageViewModel(MainViewModel player) : PageViewModel(player)
{
    public abstract IEnumerable ItemsSource { get; }

    /// <summary>As músicas na ordem em que aparecem (já filtradas/ordenadas).</summary>
    public abstract IReadOnlyList<Track> VisibleTracks { get; }

    public virtual bool IsQueue => false;

    /// <summary>Duplo clique / Enter.</summary>
    public virtual void Activate(Track track) => _ = Player.PlayCollectionAsync(VisibleTracks, track);

    public virtual bool CanRemove => false;
    public virtual string RemoveLabel => "Remover";
    public virtual void Remove(IReadOnlyList<Track> tracks) { }

    /// <summary>Aceita músicas arrastadas (reordenar, vindas de outra lista ou do Explorador).</summary>
    public virtual bool IsEditable => false;
    public virtual void Insert(IReadOnlyList<Track> tracks, int index) { }

    public virtual bool CanSort => false;
    public virtual void SortBy(string property) { }
}

public sealed class NowPlayingPageViewModel(MainViewModel player) : TrackPageViewModel(player)
{
    public override string Key => "queue";
    public override IEnumerable ItemsSource => Player.Tracks;
    public override IReadOnlyList<Track> VisibleTracks => Player.Tracks.ToList();
    public override bool IsQueue => true;
    public override void Activate(Track track) => _ = Player.PlayTrackAsync(track);
    public override bool CanRemove => true;
    public override string RemoveLabel => "Remover da fila";
    public override void Remove(IReadOnlyList<Track> tracks) => Player.RemoveFromQueue(tracks);
    public override bool IsEditable => true;
    public override void Insert(IReadOnlyList<Track> tracks, int index) => Player.InsertIntoQueue(tracks, index);
}

public sealed class LibraryPageViewModel : TrackPageViewModel
{
    private string? _sortProperty;
    private bool _sortDescending;

    public LibraryPageViewModel(MainViewModel player, Library library, FoldersPageViewModel folders) : base(player)
    {
        Library = library;
        View = new ListCollectionView(library.Tracks) { Filter = Matches };
        library.Tracks.CollectionChanged += (_, _) => RefreshSummary();
        library.Folders.CollectionChanged += (_, _) => RefreshSummary();
        library.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Library.IsScanning)) RefreshSummary();
        };

        PlayAllCommand = new RelayCommand(() => _ = Player.PlayCollectionAsync(VisibleTracks), () => !View.IsEmpty);
        ShuffleAllCommand = new RelayCommand(() => _ = Player.PlayCollectionAsync(VisibleTracks, shuffle: true), () => !View.IsEmpty);
        ManageFoldersCommand = new RelayCommand(() => Player.Navigate(folders));
        AddFolderCommand = folders.AddFolderCommand;
    }

    public Library Library { get; }
    public ListCollectionView View { get; }

    public ICommand PlayAllCommand { get; }
    public ICommand ShuffleAllCommand { get; }
    public ICommand ManageFoldersCommand { get; }
    public ICommand AddFolderCommand { get; }

    public override string Key => "library";
    public override IEnumerable ItemsSource => View;
    public override IReadOnlyList<Track> VisibleTracks => View.Cast<Track>().ToList();

    private string _searchText = "";
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (!Set(ref _searchText, value)) return;
            View.Refresh();
            RefreshSummary();
        }
    }

    public bool IsSearching => !string.IsNullOrWhiteSpace(SearchText);

    public string Summary => IsSearching
        ? $"{View.Count} de {Library.Tracks.Count} músicas"
        : TrackSummary.Describe(Library.Tracks);

    public bool ShowNoFolders => Library.Folders.Count == 0;
    public bool ShowNoResults => !ShowNoFolders && View.IsEmpty && (IsSearching || !Library.IsScanning);

    public override bool CanSort => true;

    /// <summary>Clique no cabeçalho: ordena; clicar de novo inverte.</summary>
    public override void SortBy(string property)
    {
        if (_sortProperty == property) _sortDescending = !_sortDescending;
        else (_sortProperty, _sortDescending) = (property, false);

        var direction = _sortDescending ? ListSortDirection.Descending : ListSortDirection.Ascending;
        using (View.DeferRefresh())
        {
            View.SortDescriptions.Clear();
            View.SortDescriptions.Add(new SortDescription(property, direction));
            if (property != nameof(Track.Album)) View.SortDescriptions.Add(new SortDescription(nameof(Track.Album), direction));
            if (property != nameof(Track.Title)) View.SortDescriptions.Add(new SortDescription(nameof(Track.Title), direction));
        }
    }

    private bool Matches(object item)
    {
        if (!IsSearching) return true;
        var t = (Track)item;
        var terms = SearchText.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return terms.All(term =>
            t.Title.Contains(term, StringComparison.CurrentCultureIgnoreCase) ||
            t.Artist.Contains(term, StringComparison.CurrentCultureIgnoreCase) ||
            t.Album.Contains(term, StringComparison.CurrentCultureIgnoreCase));
    }

    private void RefreshSummary()
    {
        CommandManager.InvalidateRequerySuggested(); // "Tocar tudo" depende de haver músicas
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(IsSearching));
        OnPropertyChanged(nameof(ShowNoFolders));
        OnPropertyChanged(nameof(ShowNoResults));
    }
}

public sealed class PlaylistPageViewModel : TrackPageViewModel
{
    public PlaylistPageViewModel(MainViewModel player, Playlist playlist) : base(player)
    {
        Playlist = playlist;
        playlist.Tracks.CollectionChanged += (_, _) => CommandManager.InvalidateRequerySuggested();
        PlayCommand = new RelayCommand(() => _ = Player.PlayCollectionAsync(VisibleTracks), () => !Playlist.IsEmpty);
        ShuffleCommand = new RelayCommand(() => _ = Player.PlayCollectionAsync(VisibleTracks, shuffle: true), () => !Playlist.IsEmpty);
        RenameCommand = new RelayCommand(() => Player.RenamePlaylist(Playlist));
        DeleteCommand = new RelayCommand(() => Player.DeletePlaylist(Playlist));
    }

    public Playlist Playlist { get; }

    public ICommand PlayCommand { get; }
    public ICommand ShuffleCommand { get; }
    public ICommand RenameCommand { get; }
    public ICommand DeleteCommand { get; }

    public override string Key => "playlist:" + Playlist.Id;
    public override IEnumerable ItemsSource => Playlist.Tracks;
    public override IReadOnlyList<Track> VisibleTracks => Playlist.Tracks.ToList();
    public override bool CanRemove => true;
    public override string RemoveLabel => "Remover da playlist";

    public override void Remove(IReadOnlyList<Track> tracks)
    {
        foreach (var t in tracks) Playlist.Tracks.Remove(t);
    }

    public override bool IsEditable => true;
    public override void Insert(IReadOnlyList<Track> tracks, int index) => Player.InsertIntoPlaylist(Playlist, tracks, index);
}

public sealed class FoldersPageViewModel : PageViewModel
{
    public FoldersPageViewModel(MainViewModel player, Library library) : base(player)
    {
        Library = library;
        library.Folders.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasNoFolders));

        AddFolderCommand = new RelayCommand(async () =>
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Adicionar pasta à biblioteca", Multiselect = true };
            if (dialog.ShowDialog() != true) return;
            foreach (var folder in dialog.FolderNames) await Library.AddFolderAsync(folder);
        });
        RemoveFolderCommand = new RelayCommand(p => { if (p is string folder) Library.RemoveFolder(folder); });
        RescanCommand = new RelayCommand(() => _ = Library.RescanAllAsync(), () => !Library.IsScanning);
    }

    public Library Library { get; }
    public ICommand AddFolderCommand { get; }
    public ICommand RemoveFolderCommand { get; }
    public ICommand RescanCommand { get; }

    public bool HasNoFolders => Library.Folders.Count == 0;
    public override string Key => "folders";
}
