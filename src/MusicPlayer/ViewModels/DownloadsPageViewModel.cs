using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using MusicPlayer.Infrastructure;
using MusicPlayer.Models;
using MusicPlayer.Services;

namespace MusicPlayer.ViewModels;

/// <summary>Para onde vão as músicas baixadas (além da biblioteca).</summary>
public sealed record DownloadTarget(string Label, Playlist? Playlist, bool NewFromLink = false)
{
    public override string ToString() => Label;
}

public sealed class DownloadsPageViewModel : PageViewModel
{
    private readonly Func<string> _getFolder;
    private readonly Action<string> _setFolder;

    public DownloadsPageViewModel(MainViewModel player, ToolManager tools, Downloader downloader,
        Func<string> getFolder, Action<string> setFolder) : base(player)
    {
        Tools = tools;
        Downloader = downloader;
        _getFolder = getFolder;
        _setFolder = setFolder;

        RebuildTargets();
        player.Playlists.Playlists.CollectionChanged += (_, _) => RebuildTargets();
        downloader.Jobs.CollectionChanged += (_, _) => { OnPropertyChanged(nameof(HasJobs)); CommandManager.InvalidateRequerySuggested(); };
        tools.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(ToolManager.IsReady) or nameof(ToolManager.IsBusy))
            {
                OnPropertyChanged(nameof(NeedsTools));
                CommandManager.InvalidateRequerySuggested();
            }
        };

        DownloadCommand = new RelayCommand(() => _ = DownloadAsync(),
            () => !IsReading && Tools.IsReady && !string.IsNullOrWhiteSpace(Link));
        InstallToolsCommand = new RelayCommand(async () =>
        {
            try { await Tools.InstallAsync(); } catch { /* a mensagem fica em Tools.Status */ }
        }, () => !Tools.IsBusy);
        UpdateToolsCommand = new RelayCommand(() => _ = Tools.UpdateYtDlpAsync(), () => Tools.IsReady && !Tools.IsBusy);
        ChangeFolderCommand = new RelayCommand(ChangeFolder);
        OpenFolderCommand = new RelayCommand(() =>
        {
            Directory.CreateDirectory(DownloadFolder);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{DownloadFolder}\"") { UseShellExecute = true });
        });
        CancelCommand = new RelayCommand(p => { if (p is DownloadJob j) Downloader.Cancel(j); });
        RetryCommand = new RelayCommand(p => { if (p is DownloadJob j) Downloader.Retry(j); });
        CancelAllCommand = new RelayCommand(Downloader.CancelAll, () => Downloader.Jobs.Any(j => j.CanCancel));
        ClearFinishedCommand = new RelayCommand(Downloader.ClearFinished,
            () => Downloader.Jobs.Any(j => j.State is DownloadState.Done or DownloadState.Canceled));
    }

    public override string Key => "downloads";

    public ToolManager Tools { get; }
    public Downloader Downloader { get; }
    public ObservableCollection<DownloadJob> Jobs => Downloader.Jobs;
    public bool HasJobs => Jobs.Count > 0;
    public bool NeedsTools => !Tools.IsReady;
    public string DownloadFolder => _getFolder();

    public ICommand DownloadCommand { get; }
    public ICommand InstallToolsCommand { get; }
    public ICommand UpdateToolsCommand { get; }
    public ICommand ChangeFolderCommand { get; }
    public ICommand OpenFolderCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand RetryCommand { get; }
    public ICommand CancelAllCommand { get; }
    public ICommand ClearFinishedCommand { get; }

    private string _link = "";
    public string Link
    {
        get => _link;
        set
        {
            if (!Set(ref _link, value)) return;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private bool _isReading;
    public bool IsReading
    {
        get => _isReading;
        private set
        {
            if (Set(ref _isReading, value)) CommandManager.InvalidateRequerySuggested();
        }
    }

    private string _message = "";
    public string Message
    {
        get => _message;
        private set => Set(ref _message, value);
    }

    public ObservableCollection<DownloadTarget> Targets { get; } = [];

    private DownloadTarget? _selectedTarget;
    public DownloadTarget? SelectedTarget
    {
        get => _selectedTarget;
        set => Set(ref _selectedTarget, value);
    }

    private async Task DownloadAsync()
    {
        var link = Link.Trim();
        IsReading = true;
        Message = "Lendo o link…";
        try
        {
            Playlist? created = null;
            var contents = await Downloader.ReadLinkAsync(link, name =>
            {
                var target = SelectedTarget ?? Targets[0];
                if (target.NewFromLink)
                {
                    if (name is null) return null; // uma música só: vai só para a biblioteca
                    created = Player.Playlists.Create(Player.Playlists.UniqueName(name));
                    return created;
                }
                return target.Playlist;
            });

            Downloader.Enqueue(contents.Jobs);
            var count = contents.Jobs.Count == 1 ? "1 música" : $"{contents.Jobs.Count} músicas";
            var where = contents.Jobs.FirstOrDefault()?.Playlist is { } p ? $" → playlist \"{p.Name}\"" : "";
            Message = $"{count} na fila de downloads{where}.";
            Link = "";
        }
        catch (Exception ex)
        {
            Message = $"Não deu para ler o link: {ex.Message}";
        }
        finally
        {
            IsReading = false;
        }
    }

    private void ChangeFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Pasta para as músicas baixadas",
            InitialDirectory = Directory.Exists(DownloadFolder) ? DownloadFolder : null,
        };
        if (dialog.ShowDialog() != true) return;
        _setFolder(dialog.FolderName);
        OnPropertyChanged(nameof(DownloadFolder));
    }

    private void RebuildTargets()
    {
        var previous = SelectedTarget;
        Targets.Clear();
        Targets.Add(new DownloadTarget("Nova playlist (nome do link)", null, NewFromLink: true));
        Targets.Add(new DownloadTarget("Só na biblioteca", null));
        foreach (var p in Player.Playlists.Playlists) Targets.Add(new DownloadTarget($"Playlist: {p.Name}", p));
        SelectedTarget = Targets.FirstOrDefault(t => previous is not null && t.Playlist == previous.Playlist && t.NewFromLink == previous.NewFromLink)
                         ?? Targets[0];
    }
}
