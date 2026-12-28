namespace ICloud.Shared;

// Shared transport rules only. Clients own their account, cookies and API allowlists.
internal static class ICloudHosts
{
    public const string Worldwide = "icloud.com";
    public const string MainlandChina = "icloud.com.cn";

    public static bool IsSecure(Uri uri) =>
        uri.IsAbsoluteUri && uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && uri.UserInfo.Length == 0;

    public static bool IsDomain(string host, string domain) =>
        host.Equals(domain, StringComparison.OrdinalIgnoreCase) ||
        host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase);

    public static bool IsAppleHost(string host, string domain) =>
        IsDomain(host, "apple.com") || IsDomain(host, domain);
}
