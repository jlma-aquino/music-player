using System.Collections.ObjectModel;
using MusicPlayer.Models;

namespace MusicPlayer.Infrastructure;

public static class CollectionExtensions
{
    /// <summary>
    /// Coloca os itens na posição indicada. Os que já estão na lista são movidos (não duplicados).
    /// O índice se refere à lista antes da mudança, como numa operação de arrastar e soltar.
    /// </summary>
    public static void InsertOrMove<T>(this ObservableCollection<T> list, IEnumerable<T> items, int index) where T : class
    {
        var distinct = items.Distinct().ToList();
        index = Math.Clamp(index, 0, list.Count);
        foreach (var item in distinct)
        {
            int current = list.IndexOf(item);
            if (current < 0) continue;
            list.RemoveAt(current);
            if (current < index) index--;
        }
        foreach (var item in distinct) list.Insert(index++, item);
    }
}

public static class TrackSummary
{
    public static string Describe(IReadOnlyCollection<Track> tracks)
    {
        if (tracks.Count == 0) return "Nenhuma música";
        var total = TimeSpan.FromTicks(tracks.Sum(t => t.Duration.Ticks));
        var count = tracks.Count == 1 ? "1 música" : $"{tracks.Count} músicas";
        return total > TimeSpan.Zero ? $"{count} · {TimeFormat.Format(total)}" : count;
    }
}
