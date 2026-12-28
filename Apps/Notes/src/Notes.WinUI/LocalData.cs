using System.Security.Cryptography;
using System.Text.Json;
using Notes.Core;

namespace Notes.Windows;

internal sealed class LocalData
{
    internal static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NotesForWindows");
    private static readonly string Settings = Path.Combine(Root, "settings.json");

    public bool AppleStyle { get; set; }
    public int Theme { get; set; }
    public bool EnableWrites { get; set; }
    public SortOrder Order { get; set; }
    public bool China { get; set; }
    public string? LastAccount { get; set; }

    public static LocalData Load() =>
        File.Exists(Settings) ? JsonSerializer.Deserialize<LocalData>(File.ReadAllBytes(Settings)) ?? new() : new();

    public void Save() => Replace(Settings, JsonSerializer.SerializeToUtf8Bytes(this));

    private static string Cache(string key)
    {
        string[] parts = key.Split('-');
        if (parts.Length != 2 || parts[0] is not ("cn" or "global") || !parts[1].All(char.IsAsciiDigit))
            throw new InvalidDataException();
        return Path.Combine(Root, key + ".bin");
    }

    public static Library LoadLibrary(string key)
    {
        var path = Cache(key);
        if (!File.Exists(path)) return new Library();
        var json = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
        return JsonSerializer.Deserialize<Library>(json) ?? throw new InvalidDataException();
    }

    public static void SaveLibrary(string key, Library library) => Replace(Cache(key),
        ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(library), null, DataProtectionScope.CurrentUser));

    public static void Forget(string key) => File.Delete(Cache(key));

    private static void Replace(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Root);
        File.WriteAllBytes(path + ".tmp", bytes);
        File.Move(path + ".tmp", path, true);
    }
}
