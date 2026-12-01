namespace Reminders.Windows.Services;

internal static class UiLanguages
{
    internal static IReadOnlyList<(string Tag, string Name)> Options { get; } =
    [
        ("en-US", "English"),
        ("zh-CN", "简体中文"),
        ("hi-IN", "हिन्दी"),
        ("es-ES", "Español"),
        ("ar", "العربية"),
        ("fr-FR", "Français"),
        ("bn-BD", "বাংলা"),
        ("pt-BR", "Português"),
        ("id-ID", "Bahasa Indonesia"),
        ("ur-PK", "اردو")
    ];

    internal static string Normalize(string? tag) => Options
        .FirstOrDefault(option => string.Equals(option.Tag, tag, StringComparison.OrdinalIgnoreCase)).Tag ?? "";
}
