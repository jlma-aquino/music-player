using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MusicPlayer.Services;

public sealed record SpotifyTrack(string Title, string Artist, int DurationSeconds);

public sealed record SpotifyCollection(string Name, string Kind, IReadOnlyList<SpotifyTrack> Tracks);

/// <summary>
/// Lê os nomes das músicas de um link do Spotify (playlist, álbum ou música) pela página pública
/// de "embed", sem login nem chave de API. O áudio do Spotify tem DRM; cada música é procurada no YouTube.
/// </summary>
public static partial class SpotifyReader
{
    private static readonly HttpClient Http = CreateHttp();

    public static bool IsSpotifyLink(string text) => SpotifyLink().IsMatch(text.Trim());

    public static async Task<SpotifyCollection> ReadAsync(string link, CancellationToken ct = default)
    {
        var match = SpotifyLink().Match(link.Trim());
        if (!match.Success) throw new InvalidOperationException("isso não parece um link do Spotify.");
        string kind = match.Groups["kind"].Value.ToLowerInvariant();
        string id = match.Groups["id"].Value;

        string html = await Http.GetStringAsync($"https://open.spotify.com/embed/{kind}/{id}", ct);
        var data = NextData().Match(html);
        if (!data.Success) throw new InvalidOperationException("o Spotify não devolveu a lista (o link é público?).");

        using var doc = JsonDocument.Parse(data.Groups[1].Value);
        var entity = doc.RootElement.GetProperty("props").GetProperty("pageProps")
            .GetProperty("state").GetProperty("data").GetProperty("entity");

        string name = Text(entity, "name") ?? Text(entity, "title") ?? "Spotify";
        var tracks = new List<SpotifyTrack>();

        if (entity.TryGetProperty("trackList", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var t in list.EnumerateArray())
            {
                var title = Text(t, "title");
                if (string.IsNullOrWhiteSpace(title)) continue;
                tracks.Add(new SpotifyTrack(title.Trim(), Clean(Text(t, "subtitle")), Seconds(t)));
            }
        }
        else if (kind == "track")
        {
            var artists = entity.TryGetProperty("artists", out var a) && a.ValueKind == JsonValueKind.Array
                ? string.Join(", ", a.EnumerateArray().Select(x => Text(x, "name")).Where(x => !string.IsNullOrEmpty(x)))
                : "";
            tracks.Add(new SpotifyTrack(name, artists, Seconds(entity)));
        }

        if (tracks.Count == 0) throw new InvalidOperationException("não encontrei músicas nesse link.");
        return new SpotifyCollection(name, kind, tracks);
    }

    private static string? Text(JsonElement e, string property) =>
        e.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int Seconds(JsonElement e) =>
        e.TryGetProperty("duration", out var d) && d.TryGetInt64(out var ms) ? (int)(ms / 1000) : 0;

    /// <summary>O Spotify separa artistas com vírgula e espaço não separável.</summary>
    private static string Clean(string? s) => (s ?? "").Replace(' ', ' ').Trim();

    private static HttpClient CreateHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) MusicPlayer/0.4");
        return http;
    }

    [GeneratedRegex(@"(?:open\.spotify\.com/(?:intl-[a-z-]+/)?|spotify:)(?<kind>playlist|album|track)[/:](?<id>[A-Za-z0-9]{10,})", RegexOptions.IgnoreCase)]
    private static partial Regex SpotifyLink();

    [GeneratedRegex(@"<script id=""__NEXT_DATA__"" type=""application/json"">(.+?)</script>", RegexOptions.Singleline)]
    private static partial Regex NextData();
}
