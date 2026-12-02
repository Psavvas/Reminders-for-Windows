using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Reminders.Core;
using Reminders.Windows.Services;

internal static class ICloudRegionChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        const string account = "test@example.com";
        var china = ICloudRegion.MainlandChina;
        var global = ICloudRegion.Worldwide;
        var shard = "https://p01-ckdatabasews." + china.Domain;
        var dataPath = "/database/1/com.apple.reminders/production/private/records/query";
        check(china.RemindersUrl == "https://www.icloud.com.cn/reminders/", "mainland browser entry point");
        check(global.RemindersUrl == "https://www.icloud.com/reminders/", "worldwide browser entry point");
        check(AppleSignInPolicy.IsPopupUri("https://idmsa.apple.com/appleauth/auth", china), "mainland shares Apple authentication");
        check(AppleSignInPolicy.IsRemindersResponse(new Uri(shard + dataPath), 200, china) &&
            !AppleSignInPolicy.IsRemindersResponse(new Uri(shard + dataPath), 200, global), "localized CloudKit response can trigger only its regional handoff");
        check(AppleSignInPolicy.Stage(new Uri(china.SetupEndpoint + "/validate"), china) == "account" &&
            AppleSignInPolicy.Stage(new Uri(china.SetupEndpoint + "/validate"), global) is null, "account response detection stays in the selected region");
        foreach (var address in new[] { "https://icloud.com.cn.example.org", "https://fakeicloud.com.cn",
            "https://www.icloud.com", "https://user@setup.icloud.com.cn", "https://setup.icloud.com.cn:444", "http://setup.icloud.com.cn" })
            check(!china.IsAppleUri(new Uri(address)), "mainland sign-in rejects off-region and unsafe URLs: " + address);

        using (var native = new AppleAuth(handlerFactory: () => new ScriptHandler(request =>
        {
            check(request.RequestUri!.Host == "idmsa.apple.com" && request.RequestUri.AbsolutePath.EndsWith("/authorize/signin"),
                "native mainland sign-in starts with Apple's shared authentication endpoint");
            check(Uri.UnescapeDataString(request.RequestUri.Query).Contains("redirect_uri=" + china.Origin) &&
                request.Headers.GetValues("Origin").Single() == china.Origin &&
                request.Headers.GetValues("x-apple-oauth-redirect-uri").Single() == china.Origin, "native OAuth origin and both redirect values use mainland China");
            return Task.FromResult(Reply(new JsonObject(), HttpStatusCode.ServiceUnavailable));
        }), region: china))
        {
            try { await native.SignIn(account, "password", false, default); check(false, "mock bootstrap must stop"); }
            catch (CoreException error) { check(error.Code == "NETWORK", "mock bootstrap stopped before contacting Apple"); }
        }

        using (var native = new AppleAuth(J.Node(new { session_token = "native-token" }).AsObject(),
            () => new ScriptHandler(async request =>
            {
                check(request.RequestUri!.Host == china.SetupHost && request.RequestUri.AbsolutePath == "/setup/ws/1/accountLogin",
                    "native session restoration uses the mainland account endpoint");
                var body = J.Parse(await request.Content!.ReadAsStringAsync());
                check(body.Text("accountCountryCode") == "CHN" && request.Headers.Referrer?.Host == "www.icloud.com.cn",
                    "mainland account login supplies its country fallback and referer");
                return Reply(J.Node(new { dsInfo = new { appleId = account, dsid = "1" }, hsaTrustedBrowser = true }));
            }), china))
            check(await native.Resume(default), "mock mainland account login succeeds without new credentials");

        var state = J.Node(new { browser_cookie_session = true, cookies = new[] {
            new { name = "auth", value = "cn-cookie", domain = ".icloud.com.cn" },
            new { name = "auth", value = "worldwide-cookie", domain = ".icloud.com" },
            new { name = "auth", value = "lookalike-cookie", domain = ".fakeicloud.com.cn" }
        } }).AsObject();
        var vault = new MemorySecrets();
        var secrets = new SecretStore(vault);
        secrets.Session(account, """{"session_token":"global-token"}""");
        var paths = new List<string>();
        var serviceUrl = shard;
        HttpMessageHandler Handler() => new ScriptHandler(request =>
        {
            var uri = request.RequestUri!;
            paths.Add(uri.AbsolutePath);
            check(request.Headers.GetValues("Origin").Single() == china.Origin, "validation and sync use the mainland origin");
            if (uri.AbsolutePath == "/setup/ws/1/validate")
            {
                check(uri.Host == china.SetupHost, "cookie validation uses the mainland setup server");
                return Task.FromResult(Reply(J.Node(new
                {
                    dsInfo = new { dsid = "1", appleId = account, hsaVersion = 2 },
                    webservices = new { ckdatabasews = new { url = serviceUrl } }
                })));
            }
            check(uri.Host == new Uri(shard).Host && uri.AbsolutePath == dataPath, "CloudKit uses the mainland shard from the validated account");
            return Task.FromResult(Reply(J.Node(new { records = Array.Empty<object>() })));
        });

        using (var browser = new ICloudClient("", secrets, Handler))
            check((await browser.ImportBrowserSession(account, state, default, region: china)).Text("icloud_region") == "china",
                "browser handoff activates the requested region");
        var saved = J.Parse(secrets.ForRegion(china).Session(account));
        check(saved.Array("cookies").Count == 1 && saved.Array("cookies")[0].Text("value") == "cn-cookie",
            "only cookies for the mainland profile are persisted");
        using (var restarted = new ICloudClient(account, secrets, Handler, china))
            check(await restarted.Restore(default), "mainland session resumes from its own credential entries");
        check(paths.SequenceEqual(new[] { "/setup/ws/1/validate", dataPath, "/setup/ws/1/validate", dataPath }),
            "browser import and restore validate then probe CloudKit");
        check(J.Parse(secrets.Session(account)).Text("session_token") == "global-token",
            "mainland import leaves the same account's worldwide credentials untouched");

        paths.Clear();
        serviceUrl = "https://p01-ckdatabasews.icloud.com";
        using (var browser = new ICloudClient("", secrets, Handler))
        {
            try { await browser.ImportBrowserSession(account, state, default, region: china); check(false, "cross-region shard must fail"); }
            catch (CoreException error)
            {
                check(error.GetPresentation()?.Key == "ErrorUnsafeICloudServiceUrl" && paths.SequenceEqual(new[] { "/setup/ws/1/validate" }),
                    "off-region service URL is rejected before the CloudKit request");
            }
        }

        var root = Path.Combine(Path.GetTempPath(), "reminders-region-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var cache = new Cache(Path.Combine(root, "cache.db")))
            {
                cache.SetMeta("apple_id", account);
                cache.Upsert(J.Node(new { id = "pending", list_id = "list", title = "Pending" }), true);
                cache.Enqueue("pending", "update", J.Node(new { title = "Pending" }), "old");
            }
            var before = paths.Count;
            await using (var service = new ReminderService(root, vault, Handler))
            {
                try
                {
                    await service.CallAsync("login", JsonSerializer.SerializeToElement(new { apple_id = account, password = "password", icloud_region = "china" }));
                    check(false, "switching region with queued changes must fail");
                }
                catch (CoreException error)
                {
                    check(error.GetPresentation()?.Key == "ErrorSwitchICloudRegion" && paths.Count == before,
                        "switching regions checks the existing outbox even for the same Apple Account");
                }
                check((await service.CallAsync("auth_status", default)).Text("icloud_region") == "global",
                    "legacy accounts without region metadata default to worldwide");
            }
            using (var retained = new Cache(Path.Combine(root, "cache.db")))
            {
                check(retained.Pending(1).Count == 1 && retained.Meta("icloud_region") is null, "blocked switch preserves legacy account data");
                retained.Clear(discardPending: true);
                retained.SaveAccount(account, china, "ErrorSwitchAccountNeedsSync");
            }
            await using var reopened = new ReminderService(root, vault, Handler);
            check((await reopened.CallAsync("auth_status", default)).Text("icloud_region") == "china",
                "restart keeps the region committed alongside the account");
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(root, true); }

        using (var client = new ICloudClient(account, secrets, Handler, china)) client.SignOut();
        check(secrets.ForRegion(china).Session(account) is null && secrets.Session(account) is not null,
            "sign-out clears only the matching region's session");
    }

    private static HttpResponseMessage Reply(JsonNode value, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(value.ToJsonString()) };
}
