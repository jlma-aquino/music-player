using System.Windows;
using System.Windows.Input;
using MusicPlayer.Infrastructure;
using MusicPlayer.Services;

namespace MusicPlayer.ViewModels;

/// <summary>Aviso de versão nova: procura ao abrir (no máximo a cada 12 h) ou quando a pessoa pede.</summary>
public sealed class UpdateViewModel : ObservableObject
{
    private static readonly TimeSpan CheckEvery = TimeSpan.FromHours(12);
    private readonly Func<bool> _isDownloadingMusic;
    private AppRelease? _release;

    public UpdateViewModel(Func<bool> isDownloadingMusic)
    {
        _isDownloadingMusic = isDownloadingMusic;
        CheckCommand = new RelayCommand(() => _ = CheckAsync(manual: true), () => !IsBusy);
        UpdateCommand = new RelayCommand(() => _ = UpdateAsync(), () => !IsBusy);
        LaterCommand = new RelayCommand(() =>
        {
            DismissedVersion = _release?.Version.ToString() ?? "";
            IsAvailable = false;
        }, () => !IsBusy);
    }

    public ICommand CheckCommand { get; }
    public ICommand UpdateCommand { get; }
    public ICommand LaterCommand { get; }

    public string VersionText => $"Music Player {AppUpdater.CurrentVersion}";
    public DateTime LastCheckUtc { get; private set; }
    public string DismissedVersion { get; private set; } = "";

    private bool _isAvailable;
    /// <summary>Mostra o aviso no alto da janela.</summary>
    public bool IsAvailable
    {
        get => _isAvailable;
        private set => Set(ref _isAvailable, value);
    }

    private bool _isBusy;
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (Set(ref _isBusy, value)) CommandManager.InvalidateRequerySuggested();
        }
    }

    private bool _isDownloading;
    public bool IsDownloading
    {
        get => _isDownloading;
        private set => Set(ref _isDownloading, value);
    }

    private double _progress;
    public double Progress
    {
        get => _progress;
        private set => Set(ref _progress, value);
    }

    private string _message = "";
    /// <summary>Resultado da procura, ao lado do botão em Downloads.</summary>
    public string Message
    {
        get => _message;
        private set => Set(ref _message, value);
    }

    private string _bannerStatus = "";
    public string BannerStatus
    {
        get => _bannerStatus;
        private set => Set(ref _bannerStatus, value);
    }

    public string Title => _release is null ? "" : $"Versão nova: {_release.Version}";
    public string Notes => _release?.Notes ?? "";

    public void Restore(DateTime lastCheckUtc, string dismissedVersion)
    {
        LastCheckUtc = lastCheckUtc;
        DismissedVersion = dismissedVersion;
    }

    public async Task CheckOnStartAsync()
    {
        _ = Task.Run(async () =>
        {
            await Task.Delay(5000); // depois de atualizar, o instalador ainda pode estar fechando
            if (!IsDownloading) AppUpdater.Cleanup();
        });
        if (DateTime.UtcNow - LastCheckUtc >= CheckEvery) await CheckAsync(manual: false);
    }

    private async Task CheckAsync(bool manual)
    {
        if (IsBusy) return;
        IsBusy = true;
        if (manual) Message = "Procurando…";
        try
        {
            var latest = await AppUpdater.FetchLatestAsync();
            LastCheckUtc = DateTime.UtcNow;
            if (latest is null || latest.Version <= AppUpdater.CurrentVersion)
            {
                if (manual) Message = "Você já está na versão mais nova.";
                return;
            }
            Message = $"Versão {latest.Version} disponível.";
            if (!manual && latest.Version.ToString() == DismissedVersion) return;
            _release = latest;
            BannerStatus = "";
            OnPropertyChanged(nameof(Title));
            OnPropertyChanged(nameof(Notes));
            IsAvailable = true;
        }
        catch
        {
            if (manual) Message = "Não deu para procurar atualização. Confira a internet.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task UpdateAsync()
    {
        if (_release is null || IsBusy) return;
        if (_isDownloadingMusic())
        {
            BannerStatus = "Espere os downloads de músicas terminarem: o app precisa fechar para atualizar.";
            return;
        }
        IsBusy = true;
        IsDownloading = true;
        Progress = 0;
        BannerStatus = "Baixando…";
        try
        {
            var exe = await AppUpdater.DownloadAsync(_release, new Progress<double>(p =>
            {
                Progress = p;
                if (IsDownloading) BannerStatus = p >= 100 ? "Preparando…" : $"Baixando… {p:0}%";
            }));
            if (_isDownloadingMusic())
            {
                BannerStatus = "Espere os downloads de músicas terminarem e clique em Atualizar de novo.";
                return;
            }
            AppUpdater.StartApply(exe);
            Application.Current.MainWindow.Close(); // salva tudo; a versão nova abre em seguida
        }
        catch (Exception ex)
        {
            BannerStatus = $"Não deu para atualizar: {ex.Message}";
        }
        finally
        {
            IsDownloading = false;
            IsBusy = false;
        }
    }
}