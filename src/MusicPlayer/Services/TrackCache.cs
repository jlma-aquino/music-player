using MusicPlayer.Models;

namespace MusicPlayer.Services;

/// <summary>
/// Um objeto Track por arquivo, compartilhado pelo app inteiro. Só deve ser usado na thread da interface;
/// a leitura das tags acontece em segundo plano.
/// </summary>
public static class TrackCache
{
    private static readonly Dictionary<string, Track> Map = new(StringComparer.OrdinalIgnoreCase);

    public static Track? Find(string path) => Map.GetValueOrDefault(path);

    public static Track AddOrUpdate(string path, TrackInfo info)
    {
        if (Map.TryGetValue(path, out var track))
        {
            track.Apply(info);
            return track;
        }
        track = new Track(path, info);
        Map[path] = track;
        return track;
    }

    /// <summary>O arquivo mudou de lugar: o objeto continua o mesmo, então playlists, fila e destaque seguem valendo.</summary>
    public static void Move(Track track, string newPath)
    {
        Map.Remove(track.FilePath);
        track.FilePath = newPath;
        Map[newPath] = track;
    }

    public static void Forget(Track track) => Map.Remove(track.FilePath);

    /// <summary>Devolve as músicas na mesma ordem dos caminhos, lendo as tags só das que ainda não conhece.</summary>
    public static async Task<List<Track>> ResolveAsync(IEnumerable<string> paths)
    {
        var list = paths.ToList();
        var unknown = list.Where(p => !Map.ContainsKey(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (unknown.Count > 0)
        {
            var infos = await Task.Run(() => ReadMany(unknown));
            foreach (var (path, info) in infos) AddOrUpdate(path, info);
        }
        return list.Select(p => Map[p]).ToList();
    }

    /// <summary>Lê as tags de vários arquivos em paralelo (seguro em qualquer thread).</summary>
    public static List<(string Path, TrackInfo Info)> ReadMany(IReadOnlyList<string> paths, IProgress<int>? progress = null)
    {
        int done = 0;
        return paths
            .AsParallel().AsOrdered()
            .WithDegreeOfParallelism(Math.Clamp(Environment.ProcessorCount, 1, 4))
            .Select(p =>
            {
                var info = TrackInfo.Read(p);
                int n = Interlocked.Increment(ref done);
                if (n % 25 == 0) progress?.Report(n);
                return (p, info);
            })
            .ToList();
    }
}
