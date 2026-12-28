using ICloud.Shared;

namespace Reminders.Core;

public sealed class ICloudRegion
{
    public static ICloudRegion Worldwide { get; } = new("global", ICloudHosts.Worldwide, "USA");
    public static ICloudRegion MainlandChina { get; } = new("china", ICloudHosts.MainlandChina, "CHN");

    private ICloudRegion(string id, string domain, string accountCountry)
    {
        Id = id;
        Domain = domain;
        AccountCountry = accountCountry;
    }

    public string Id { get; }
    public string Domain { get; }
    public string Origin => "https://www." + Domain;
    public string RemindersUrl => Origin + "/reminders/";
    public string SetupHost => "setup." + Domain;
    internal string SetupEndpoint => "https://" + SetupHost + "/setup/ws/1";
    internal string AccountCountry { get; }

    public static ICloudRegion? Find(string? id) => id switch
    {
        "global" => Worldwide,
        "china" => MainlandChina,
        _ => null
    };

    public bool IsAppleHost(string host) => ICloudHosts.IsAppleHost(host, Domain);
    public bool IsAppleUri(Uri uri) => ICloudHosts.IsSecure(uri) && IsAppleHost(uri.Host);
    public bool IsSetupUri(Uri uri) => ICloudHosts.IsSecure(uri) && uri.Host == SetupHost;
    internal bool IsCloudKitUri(Uri uri) => ICloudHosts.IsSecure(uri) && ICloudHosts.IsDomain(uri.Host, Domain);
}
