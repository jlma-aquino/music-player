using System.IO;
using System.Windows;
using Microsoft.VisualBasic.FileIO;
using MusicPlayer.Models;
using MusicPlayer.Services;

namespace MusicPlayer.ViewModels;

/// <summary>Arquivos no disco: pastas por playlist e exclusão de músicas.</summary>
public sealed partial class MainViewModel
{
    private readonly SemaphoreSlim _moveLock = new(1, 1);
    private bool _foldersOrganized;

    /// <summary>Pasta do download: a da playlist (com o nome que ela tem agora) ou a pasta principal.</summary>
    private string DownloadFolderFor(DownloadJob job) =>
        MusicFolders.For(_downloadFolder, job.Playlist is { } p && Playlists.Playlists.Contains(p) ? p.Name : null);

    /// <summary>
    /// Leva para a pasta da playlist as músicas dela que o app baixou e estão soltas na pasta de downloads.
    /// As que já estão na pasta de outra playlist ficam lá.
    /// </summary>
    private async Task<int> OrganizeAsync(Playlist playlist)
    {
        var root = _downloadFolder;
        var folder = MusicFolders.For(root, playlist.Name);
        var loose = playlist.Tracks.Where(t => MusicFolders.IsDirectlyIn(t.FilePath, root)).ToList();
        if (loose.Count == 0 || MusicFolders.SameFolder(folder, root)) return 0;

        var paths = loose.Select(t => t.FilePath).ToList();
        var owned = await Task.Run(() => paths.Where(MusicFolders.IsDownloadedByApp).ToHashSet(StringComparer.OrdinalIgnoreCase));
        return await MoveTracksAsync(loose.Where(t => owned.Contains(t.FilePath)).Select(t => (t, folder)).ToList());
    }

    /// <summary>Uma vez só: separa em pastas o que foi baixado antes de existirem as pastas por playlist.</summary>
    private async Task OrganizeOnceAsync()
    {
        if (_foldersOrganized) return;
        int moved = 0;
        foreach (var playlist in Playlists.Playlists.ToList()) moved += await OrganizeAsync(playlist);
        _foldersOrganized = true;
        Save();
        if (moved > 0) ShowStatus($"{Describe(moved)} organizada{(moved == 1 ? "" : "s")} em pastas por playlist.");
    }

    /// <summary>A pasta acompanha o novo nome: move o que o app baixou nela.</summary>
    private async Task RenameFolderAsync(Playlist playlist, string oldName)
    {
        var root = _downloadFolder;
        var from = MusicFolders.For(root, oldName);
        var to = MusicFolders.For(root, playlist.Name);
        if (MusicFolders.SameFolder(from, root) || MusicFolders.SameFolder(from, to)) return;

        // Outra playlist com o mesmo nome usa a mesma pasta: nesse caso só saem as músicas desta.
        bool shared = Playlists.Playlists.Any(p => p != playlist && MusicFolders.SameFolder(MusicFolders.For(root, p.Name), from));
        var files = await Task.Run(() => MusicFolders.DownloadedIn(from));
        var tracks = await TrackCache.ResolveAsync(files);
        if (shared) tracks = tracks.Where(playlist.Tracks.Contains).ToList();

        int moved = await MoveTracksAsync(tracks.Select(t => (t, to)).ToList());
        await Task.Run(() => MusicFolders.DeleteIfEmpty(from));
        if (moved < tracks.Count) ShowStatus("Algumas músicas não puderam mudar de pasta (arquivo em uso?). Elas continuam funcionando.");
    }

    /// <summary>Move os arquivos. Se a música atual estiver entre eles, solta o arquivo e volta ao mesmo ponto.</summary>
    private async Task<int> MoveTracksAsync(IReadOnlyList<(Track Track, string Folder)> moves)
    {
        if (moves.Count == 0) return 0;
        await _moveLock.WaitAsync();
        try
        {
            Track? released = null;
            bool wasPlaying = false;
            double position = 0;
            int moved = await Library.MoveFilesAsync(moves, () =>
            {
                if (CurrentTrack is null || !_engine.IsLoaded || moves.All(m => m.Track != CurrentTrack)) return;
                (released, wasPlaying, position) = (CurrentTrack, _engine.IsPlaying, _engine.CurrentTime.TotalSeconds);
                _engine.Close();
            });
            if (released is not null && CurrentTrack == released && !_engine.IsLoaded)
                await LoadTrackAsync(released, wasPlaying, position);
            if (moved > 0) Save(); // playlists e fila guardam caminhos: grava já, para não perder se o app cair
            return moved;
        }
        finally
        {
            _moveLock.Release();
        }
    }

    /// <summary>Apaga os arquivos (para a Lixeira), depois de confirmar. Devolve falso se a pessoa desistiu.</summary>
    public async Task<bool> DeleteFromComputerAsync(IReadOnlyList<Track> tracks)
    {
        if (tracks.Count == 0) return false;
        // Pendrive e pasta de rede não têm Lixeira.
        bool recycles = tracks.All(t => HasRecycleBin(t.FilePath));
        var what = tracks.Count == 1 ? $"\"{tracks[0].Title}\"" : $"{tracks.Count} músicas";
        var answer = MessageBox.Show(Application.Current.MainWindow,
            $"Excluir {what} do computador?\n\n" +
            (recycles ? "Os arquivos vão para a Lixeira" : "Os arquivos serão apagados DEFINITIVAMENTE (esta unidade não tem Lixeira)") +
            " e saem da biblioteca, das playlists e da fila.",
            "Excluir do computador", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return false;

        await _moveLock.WaitAsync(); // não apaga no meio de uma mudança de pasta
        try
        {
            if (CurrentTrack is not null && tracks.Contains(CurrentTrack)) StopAndUnload();
            var files = tracks.Select(t => (Track: t, Path: t.FilePath)).ToList();
            var gone = await Task.Run(() => files.Where(f => Recycle(f.Path)).Select(f => f.Track).ToHashSet());

            foreach (var playlist in Playlists.Playlists)
                foreach (var t in playlist.Tracks.Where(gone.Contains).ToList()) playlist.Tracks.Remove(t);
            RemoveFromQueue(Tracks.Where(gone.Contains).ToList());
            Library.OnDeleted(gone);
            Save();

            int failed = tracks.Count - gone.Count;
            ShowStatus(failed == 0
                ? $"{Describe(gone.Count)} excluída{(gone.Count == 1 ? "" : "s")} do computador."
                : $"{Describe(failed)} não {(failed == 1 ? "pôde ser excluída" : "puderam ser excluídas")} (arquivo em uso ou sem permissão).");
            return true;
        }
        finally
        {
            _moveLock.Release();
        }
    }

    private static bool HasRecycleBin(string path)
    {
        try { return new DriveInfo(Path.GetPathRoot(path)!).DriveType == DriveType.Fixed; }
        catch { return false; }
    }

    private static bool Recycle(string path)
    {
        try
        {
            if (File.Exists(path)) FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            return !File.Exists(path);
        }
        catch
        {
            return false;
        }
    }
}