using System.Net.Http;
using System.Net;
using System.Text.Json;

namespace ICloud.Shared;

// Reminders keeps its original vX.Y.Z tags and GitHub's "latest" slot.
// Notes has a separate version sequence in the same public repository.
internal static class WindowsReleases
{
    internal const string Repository = "Psavvas/Reminders-for-Windows";
    internal const string RemindersPrefix = "v";
    internal const string NotesPrefix = "notes-v";
    private const string Api = "https://api.github.com/repos/" + Repository + "/releases";

    internal static Version? StableVersion(JsonElement release, string prefix)
    {
        if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean()) return null;
        var tag = release.GetProperty("tag_name").GetString();
        if (tag is null || !tag.StartsWith(prefix, StringComparison.Ordinal)) return null;
        var number = tag[prefix.Length..];
        return Version.TryParse(number, out var version) && version.Build >= 0 && version.Revision < 0 &&
            version.ToString() == number ? version : null;
    }

    internal static async Task<JsonElement?> LatestAsync(HttpClient client, string prefix, CancellationToken token)
    {
        if (prefix == RemindersPrefix)
        {
            var latest = await ReadAsync(client, Api + "/latest", token);
            if (latest is null || StableVersion(latest.Value, prefix) != null) return latest;
            // Recover if another product was accidentally marked latest.
        }

        for (int page = 1; ; page++)
        {
            var list = await ReadAsync(client, $"{Api}?per_page=100&page={page}", token);
            if (list is null) return null;
            foreach (var release in list.Value.EnumerateArray())
                if (StableVersion(release, prefix) != null) return release;
            if (list.Value.GetArrayLength() < 100) return null;
        }
    }

    private static async Task<JsonElement?> ReadAsync(HttpClient client, string url, CancellationToken token)
    {
        using var response = await client.GetAsync(url, token);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(token), cancellationToken: token);
        return document.RootElement.Clone();
    }
}
