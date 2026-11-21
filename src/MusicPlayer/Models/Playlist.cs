using System.Collections.ObjectModel;
using MusicPlayer.Infrastructure;

namespace MusicPlayer.Models;

public sealed class Playlist : ObservableObject
{
    public Playlist(string id, string name)
    {
        Id = id;
        _name = name;
        Tracks.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(Summary));
            OnPropertyChanged(nameof(IsEmpty));
        };
    }

    public string Id { get; }

    private string _name;
    public string Name
    {
        get => _name;
        set => Set(ref _name, value);
    }

    public ObservableCollection<Track> Tracks { get; } = [];

    public bool IsEmpty => Tracks.Count == 0;
    public string Summary => TrackSummary.Describe(Tracks);
}
