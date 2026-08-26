using System.Net;
using System.Security.Cryptography;
using System.Text;
using DesktopFolders.Update;

namespace DesktopFolders.Update.Tests;

internal static class Harness
{
    private static readonly string HarnessRoot = Path.Combine(
        Path.GetTempPath(),
        "DesktopFolders.Update.Tests",
        Guid.NewGuid().ToString("N"));

    private static async Task<int> Main()
    {
        var tests = new (string, Func<Task>)[]
        {
            ("SemVer precedence", Versions), ("strict manifest", Manifests), ("host allowlist", Hosts),
            ("build default targets production repository", BuildDefault),
            ("unconfigured makes no request", Unconfigured), ("release filtering", Filtering),
            ("malformed and bounded response", BadResponse), ("duplicate release assets are rejected", DuplicateAssets),
            ("redirect and timeout policy", NetworkPolicy), ("transport faults are normalized", TransportFaults),
            ("release URLs are bound to the configured repository", RepositoryBinding),
            ("verified exact installer", GoodDownload), ("declined update is offered after restart", DeclineRestart),
            ("accepted installer records replay high-water mark", Acceptance),
            ("acceptance rejects stale pending installers", StalePendingAcceptance),
            ("missing pending installer is untrusted", MissingPendingInstaller),
            ("changed pending installer is untrusted", ChangedPendingInstaller),
            ("hash size and byte-limit rejection", BadDownload), ("installer read faults are normalized and cleaned", InstallerReadFaults),
            ("downgrade replay state", Replay), ("response body timeout", BodyTimeout),
            ("JSON state round-trip is strict and monotonic", StatePersistence), ("production and test storage roots stay confined", StorageRoots),
            ("CreateNew and safe cleanup", Cleanup)
        };
        var failed = 0;
        try
        {
            foreach (var (name, run) in tests)
            {
                try { await run(); Console.WriteLine($"PASS {name}"); }
                catch (Exception exception) { failed++; Console.Error.WriteLine($"FAIL {name}: {exception}"); }
            }
        }
        finally
        {
            if (Directory.Exists(HarnessRoot)) Directory.Delete(HarnessRoot, recursive: true);
        }
        Console.WriteLine($"{tests.Length - failed}/{tests.Length} tests passed.");
        return failed == 0 ? 0 : 1;
    }

    private static Task Versions()
    {
        var ordered = new[] { "1.0.0-alpha", "1.0.0-alpha.1", "1.0.0-beta", "1.0.0-beta.2", "1.0.0-beta.11", "1.0.0-rc.1", "1.0.0", "2.0.0" }.Select(SemanticVersion.Parse).ToArray();
        for (var i = 1; i < ordered.Length; i++) Assert(ordered[i - 1] < ordered[i], "SemVer ordering failed.");
        Assert(SemanticVersion.Parse("1.0.0+a") == SemanticVersion.Parse("1.0.0+b"), "Build metadata affected precedence.");
        Assert(!SemanticVersion.TryParse("1.01.0", out _), "Leading zero accepted.");
        return Task.CompletedTask;
    }

    private static Task BuildDefault()
    {
        var configuration = UpdateRepositoryConfiguration.BuildDefault;
        Assert(configuration.Owner == "Commando501", "Default update owner is not the production repository owner.");
        Assert(configuration.Repository == "WindowsDesktopFolderSystem", "Default update repository is not the production repository.");
        Assert(configuration.IsConfigured, "Default update repository configuration is not enabled.");
        return Task.CompletedTask;
    }

    private static Task Manifests()
    {
        var valid = Manifest("1.2.3", "installer.exe", Hash(Bytes("payload")), 7);
        Assert(ReleaseManifest.Parse(valid).Version == SemanticVersion.Parse("1.2.3"), "Valid manifest changed.");
        foreach (var bad in new[] { valid.Replace("\"schemaVersion\":1,", ""), valid.Replace("\"schemaVersion\":1", "\"schemaVersion\":2"), valid.Replace("\"schemaVersion\":1", "\"schemaVersion\":1,\"extra\":true"), Manifest("1.2.3", "../x.exe", "abc", 0), valid.Replace("download-then-prompt", "launch-now"), "{bad" })
            Throws<UpdateProtocolException>(() => ReleaseManifest.Parse(bad));
        Throws<UpdateProtocolException>(() => ReleaseManifest.Parse(valid.Replace("\"required\":false,", "")));
        Throws<UpdateProtocolException>(() => ReleaseManifest.Parse(valid.Replace("\"required\":false", "\"required\":false,\"extra\":true")));
        Throws<UpdateProtocolException>(() => ReleaseManifest.Parse(valid.Replace("\"signingRequired\":false", "\"signingRequired\":true")));
        var requiredUnsigned = valid
            .Replace("\"signingRequired\":false", "\"signingRequired\":true")
            .Replace("\"required\":false", "\"required\":true");
        Throws<UpdateProtocolException>(() => ReleaseManifest.Parse(requiredUnsigned));
        Throws<UpdateProtocolException>(() => ReleaseManifest.Parse(
            valid.Replace("\"status\":\"unsigned\"", "\"status\":\"valid\"")));
        var signed = valid
            .Replace("\"status\":\"unsigned\"", "\"status\":\"valid\"")
            .Replace("\"subject\":null", "\"subject\":\"CN=Desktop Folders\"")
            .Replace("\"thumbprint\":null", $"\"thumbprint\":\"{new string('a', 40)}\"");
        Assert(ReleaseManifest.Parse(signed).Version == SemanticVersion.Parse("1.2.3"), "Valid signing metadata was rejected.");
        return Task.CompletedTask;
    }

    private static Task Hosts()
    {
        foreach (var host in new[] { "api.github.com", "github.com", "objects.githubusercontent.com", "github-releases.githubusercontent.com", "release-assets.githubusercontent.com" }) GitHubHostPolicy.EnsureAllowed(new Uri("https://" + host + "/file"));
        foreach (var uri in new[] { "http://github.com/file", "https://github.com.evil.test/file", "https://raw.githubusercontent.com/file", "https://u@github.com/file", "https://github.com:444/file" }) Throws<UpdateSecurityException>(() => GitHubHostPolicy.EnsureAllowed(new Uri(uri)));
        return Task.CompletedTask;
    }

    private static async Task Unconfigured()
    {
        var handler = new Handler(_ => throw new Exception("request")); using var client = Client(new("OWNER", "REPOSITORY"), handler);
        var result = await client.CheckForUpdateAsync(SemanticVersion.Parse("1.0.0"));
        Assert(result.Status == UpdateCheckStatus.Unconfigured && handler.Count == 0, "Placeholder was not disabled.");
    }

    private static async Task Filtering()
    {
        var filtered = new Handler(_ => Json("[" + Release(3, "v3.0.0", true, false, 9) + "," + Release(2, "v2.0.0-beta.1", false, true, 9) + "]"));
        using (var client = Client(Config(), filtered)) Assert((await client.CheckForUpdateAsync(SemanticVersion.Parse("1.0.0"))).Status == UpdateCheckStatus.NoUpdate, "Filtered release offered.");
        var bytes = Bytes("installer"); using var opted = Client(Config(), CheckHandler(2, "2.0.0-beta.1", bytes, true));
        Assert((await opted.CheckForUpdateAsync(SemanticVersion.Parse("1.0.0"), true)).Status == UpdateCheckStatus.UpdateAvailable, "Prerelease opt-in failed.");
    }

    private static async Task BadResponse()
    {
        foreach (var body in new[] { "{bad", "{}", "[{\"id\":1}]" }) { using var client = Client(Config(), new Handler(_ => Json(body))); await ThrowsAsync<UpdateProtocolException>(() => client.CheckForUpdateAsync(SemanticVersion.Parse("1.0.0"))); }
        using var bounded = Client(Config(), new Handler(_ => Json(new string(' ', 65) + "[]")), new() { MaxApiResponseBytes = 64 });
        await ThrowsAsync<UpdateProtocolException>(() => bounded.CheckForUpdateAsync(SemanticVersion.Parse("1.0.0")));
    }

    private static async Task DuplicateAssets()
    {
        const string duplicateManifest =
            "{\"name\":\"release-manifest.json\",\"size\":512,"
            + "\"browser_download_url\":\"https://github.com/acme/desktop-folders/releases/download/v2.0.0/manifest-copy.json\"},";
        var manifestRelease = Release(2, "v2.0.0", false, false, 9)
            .Replace("\"assets\":[", "\"assets\":[" + duplicateManifest, StringComparison.Ordinal);
        using (var client = Client(Config(), new Handler(_ => Json("[" + manifestRelease + "]"))))
        {
            await ThrowsAsync<UpdateProtocolException>(
                () => client.CheckForUpdateAsync(SemanticVersion.Parse("1.0.0")));
        }

        const string duplicateInstaller =
            "{\"name\":\"installer.exe\",\"size\":9,"
            + "\"browser_download_url\":\"https://github.com/acme/desktop-folders/releases/download/v2.0.0/installer-copy.exe\"},";
        var installerRelease = Release(2, "v2.0.0", false, false, 9)
            .Replace("\"assets\":[", "\"assets\":[" + duplicateInstaller, StringComparison.Ordinal);
        var handler = new Handler(request =>
            request.RequestUri!.AbsolutePath.EndsWith("/releases", StringComparison.Ordinal)
                ? Json("[" + installerRelease + "]")
                : Json(Manifest("2.0.0", "installer.exe", Hash(Bytes("installer")), 9)));
        using var duplicateInstallerClient = Client(Config(), handler);
        await ThrowsAsync<UpdateProtocolException>(
            () => duplicateInstallerClient.CheckForUpdateAsync(SemanticVersion.Parse("1.0.0")));
    }

    private static async Task NetworkPolicy()
    {
        var evil = new Handler(_ => Redirect("https://evil.test/file")); using (var client = Client(Config(), evil)) await ThrowsAsync<UpdateSecurityException>(() => client.CheckForUpdateAsync(SemanticVersion.Parse("1.0.0"))); Assert(evil.Count == 1, "Evil redirect followed.");
        var loop = new Handler(_ => Redirect("https://api.github.com/next")); using (var client = Client(Config(), loop, new() { MaxRedirects = 2 })) await ThrowsAsync<UpdateNetworkException>(() => client.CheckForUpdateAsync(SemanticVersion.Parse("1.0.0"))); Assert(loop.Count == 3, "Redirect limit failed.");
        var slow = new Handler(async (_, ct) => { await Task.Delay(10_000, ct); return Json("[]"); }); using var timeout = Client(Config(), slow, new() { RequestTimeout = TimeSpan.FromMilliseconds(30) });
        await ThrowsAsync<UpdateNetworkException>(() => timeout.CheckForUpdateAsync(SemanticVersion.Parse("1.0.0")));
    }

    private static async Task TransportFaults()
    {
        using (var sending = Client(Config(), new Handler(_ => throw new HttpRequestException("offline"))))
        {
            await ThrowsAsync<UpdateNetworkException>(() => sending.CheckForUpdateAsync(SemanticVersion.Parse("1.0.0")));
        }

        using var reading = Client(Config(), new Handler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new ThrowingStream()) }));
        await ThrowsAsync<UpdateNetworkException>(() => reading.CheckForUpdateAsync(SemanticVersion.Parse("1.0.0")));
    }

    private static async Task RepositoryBinding()
    {
        var crossRepositoryPage = Release(70, "v2.0.0", false, false, 9)
            .Replace("https://github.com/acme/desktop-folders/releases/tag/v2.0.0", "https://github.com/other/repository/releases/tag/v2.0.0", StringComparison.Ordinal);
        using (var pageClient = Client(Config(), new Handler(_ => Json("[" + crossRepositoryPage + "]"))))
        {
            await ThrowsAsync<UpdateSecurityException>(() => pageClient.CheckForUpdateAsync(SemanticVersion.Parse("1.0.0")));
        }

        var crossRepositoryAsset = Release(71, "v2.0.0", false, false, 9)
            .Replace("https://github.com/acme/desktop-folders/releases/download/", "https://github.com/other/repository/releases/download/", StringComparison.Ordinal);
        var assetHandler = new Handler(request => request.RequestUri!.AbsolutePath.EndsWith("release-manifest.json", StringComparison.Ordinal)
            ? Json(Manifest("2.0.0", "installer.exe", Hash(Bytes("installer")), 9))
            : Json("[" + crossRepositoryAsset + "]"));
        using var assetClient = Client(Config(), assetHandler);
        await ThrowsAsync<UpdateSecurityException>(() => assetClient.CheckForUpdateAsync(SemanticVersion.Parse("1.0.0")));
    }

    private static async Task GoodDownload()
    {
        var bytes = Bytes("trusted installer"); var store = new MemoryStore(); using var client = Client(Config(), FullHandler(21, "2.0.0", bytes, bytes), store: store);
        await Temp(async root => { var candidate = (await client.CheckForUpdateAsync(SemanticVersion.Parse("1.0.0"))).Candidate!; var result = await client.DownloadAndVerifyAsync(candidate, root); Assert((await File.ReadAllBytesAsync(result.InstallerPath)).SequenceEqual(bytes), "Bytes changed."); Assert(Path.GetDirectoryName(result.InstallerPath) == Path.GetFullPath(root), "Path escaped root."); });
    }

    private static async Task DeclineRestart()
    {
        var bytes = Bytes("installer pending confirmation");
        await Temp(async root =>
        {
            var statePath = Path.Combine(root, "state.json");
            using (var firstClient = Client(Config(), FullHandler(60, "2.0.0", bytes, bytes), store: new JsonFileUpdateStateStore(statePath)))
            {
                var candidate = (await firstClient.CheckForUpdateAsync(SemanticVersion.Parse("1.0.0"))).Candidate!;
                await firstClient.DownloadAndVerifyAsync(candidate, root);
            }

            using var restartedClient = Client(Config(), CheckHandler(60, "2.0.0", bytes), store: new JsonFileUpdateStateStore(statePath));
            var restartedCheck = await restartedClient.CheckForUpdateAsync(SemanticVersion.Parse("1.0.0"));
            Assert(restartedCheck.Status == UpdateCheckStatus.UpdateAvailable, "Declined verified release was suppressed after restart.");
        });
    }

    private static async Task Acceptance()
    {
        var bytes = Bytes("accepted installer");
        var store = new MemoryStore();
        using var client = Client(Config(), FullHandler(61, "2.0.0", bytes, bytes), store: store);
        await Temp(async root =>
        {
            var candidate = (await client.CheckForUpdateAsync(SemanticVersion.Parse("1.0.0"))).Candidate!;
            var pending = await client.DownloadAndVerifyAsync(candidate, root);
            await client.AcceptVerifiedInstallerAsync(pending);
            Assert(store.State == new UpdateAcceptanceState(SemanticVersion.Parse("2.0.0"), 61), "Acceptance high-water mark was not persisted.");
        });
    }

    private static async Task StalePendingAcceptance()
    {
        var cases = new[]
        {
            (PendingVersion: "2.0.0", PendingId: 71L, AcceptedVersion: "3.0.0", AcceptedId: 70L),
            (PendingVersion: "4.0.0", PendingId: 70L, AcceptedVersion: "3.0.0", AcceptedId: 70L)
        };

        foreach (var value in cases)
        {
            var bytes = Bytes("stale pending " + value.PendingVersion);
            var store = new MemoryStore();
            using var client = Client(Config(), FullHandler(value.PendingId, value.PendingVersion, bytes, bytes), store: store);
            await Temp(async root =>
            {
                var candidate = (await client.CheckForUpdateAsync(SemanticVersion.Parse("1.0.0"))).Candidate!;
                var pending = await client.DownloadAndVerifyAsync(candidate, root);
                var accepted = new UpdateAcceptanceState(SemanticVersion.Parse(value.AcceptedVersion), value.AcceptedId);
                await store.SaveAsync(accepted);
                await ThrowsAsync<UpdateSecurityException>(() => client.AcceptVerifiedInstallerAsync(pending));
                Assert(store.State == accepted, "Stale pending installer replaced the accepted high-water mark.");
            });
        }
    }

    private static async Task MissingPendingInstaller()
    {
        var bytes = Bytes("missing pending installer");
        var store = new MemoryStore();
        using var client = Client(Config(), FullHandler(62, "2.0.0", bytes, bytes), store: store);
        await Temp(async root =>
        {
            var candidate = (await client.CheckForUpdateAsync(SemanticVersion.Parse("1.0.0"))).Candidate!;
            var pending = await client.DownloadAndVerifyAsync(candidate, root);
            File.Delete(pending.InstallerPath);
            await ThrowsAsync<UpdateSecurityException>(() => client.AcceptVerifiedInstallerAsync(pending));
            Assert(store.State is null, "Missing pending installer advanced the acceptance state.");
        });
    }

    private static async Task ChangedPendingInstaller()
    {
        var bytes = Bytes("original");
        var store = new MemoryStore();
        using var client = Client(Config(), FullHandler(63, "2.0.0", bytes, bytes), store: store);
        await Temp(async root =>
        {
            var candidate = (await client.CheckForUpdateAsync(SemanticVersion.Parse("1.0.0"))).Candidate!;
            var pending = await client.DownloadAndVerifyAsync(candidate, root);
            await File.WriteAllBytesAsync(pending.InstallerPath, Bytes("tampered"));
            await ThrowsAsync<UpdateSecurityException>(() => client.AcceptVerifiedInstallerAsync(pending));
            Assert(store.State is null, "Changed pending installer advanced the acceptance state.");
        });
    }

    private static async Task BadDownload()
    {
        var declared = Bytes("declared bytes");
        foreach (var downloaded in new[] { Bytes("tampered data"), Bytes("short") }) { using var client = Client(Config(), FullHandler(22, "2.0.0", declared, downloaded)); await Temp(async root => { var candidate = (await client.CheckForUpdateAsync(SemanticVersion.Parse("1.0.0"))).Candidate!; await ThrowsAsync<UpdateSecurityException>(() => client.DownloadAndVerifyAsync(candidate, root)); Assert(!Directory.EnumerateFiles(root).Any(), "Bad partial remained."); }); }
        var handler = CheckHandler(23, "2.0.0", Bytes("123456789")); using var limited = Client(Config(), handler, new() { MaxDownloadBytes = 8 });
        await Temp(async root => { var candidate = (await limited.CheckForUpdateAsync(SemanticVersion.Parse("1.0.0"))).Candidate!; await ThrowsAsync<UpdateSecurityException>(() => limited.DownloadAndVerifyAsync(candidate, root)); Assert(handler.Count == 2, "Oversize download requested."); });
    }

    private static async Task InstallerReadFaults()
    {
        var bytes = Bytes("installer");
        var check = CheckHandler(24, "2.0.0", bytes);
        var handler = new Handler((request, cancellationToken) => request.RequestUri!.AbsolutePath.EndsWith("installer.exe", StringComparison.Ordinal)
            ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new IOExceptionStream()) })
            : check.SendTest(request, cancellationToken));
        using var client = Client(Config(), handler);
        await Temp(async root =>
        {
            var candidate = (await client.CheckForUpdateAsync(SemanticVersion.Parse("1.0.0"))).Candidate!;
            await ThrowsAsync<UpdateNetworkException>(() => client.DownloadAndVerifyAsync(candidate, root));
            Assert(!Directory.EnumerateFiles(root).Any(), "I/O failed installer partial remained.");
        });
    }

    private static Task Replay()
    {
        var state = new UpdateAcceptanceState(SemanticVersion.Parse("2.0.0"), 100);
        Assert(UpdateAcceptancePolicy.IsRejected(SemanticVersion.Parse("1.9.9"), 101, state), "Downgrade accepted."); Assert(UpdateAcceptancePolicy.IsRejected(SemanticVersion.Parse("2.0.0"), 101, state), "Same version accepted."); Assert(UpdateAcceptancePolicy.IsRejected(SemanticVersion.Parse("2.1.0"), 100, state), "ID replay accepted."); Assert(!UpdateAcceptancePolicy.IsRejected(SemanticVersion.Parse("2.1.0"), 101, state), "New release rejected.");
        return Task.CompletedTask;
    }

    private static async Task BodyTimeout()
    {
        var slowContent = new StreamContent(new SlowStream());
        var handler = new Handler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = slowContent });
        using var client = Client(Config(), handler, new() { RequestTimeout = TimeSpan.FromMilliseconds(30) });
        await ThrowsAsync<UpdateNetworkException>(() => client.CheckForUpdateAsync(SemanticVersion.Parse("1.0.0")));

        var bytes = Bytes("installer"); var check = CheckHandler(50, "2.0.0", bytes);
        var downloadHandler = new Handler((request, ct) => request.RequestUri!.AbsolutePath.EndsWith("installer.exe")
            ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new SlowStream()) })
            : check.SendTest(request, ct));
        using var downloadClient = Client(Config(), downloadHandler, new() { RequestTimeout = TimeSpan.FromMilliseconds(30) });
        await Temp(async root =>
        {
            var candidate = (await downloadClient.CheckForUpdateAsync(SemanticVersion.Parse("1.0.0"))).Candidate!;
            await ThrowsAsync<UpdateNetworkException>(() => downloadClient.DownloadAndVerifyAsync(candidate, root));
            Assert(!Directory.EnumerateFiles(root).Any(), "Timed-out partial remained.");
        });
    }

    private static async Task StatePersistence()
    {
        await Temp(async root =>
        {
            var store = new JsonFileUpdateStateStore(Path.Combine(root, "state.json"));
            var newest = new UpdateAcceptanceState(SemanticVersion.Parse("3.0.0"), 300);
            await store.SaveAsync(newest);
            await store.SaveAsync(new(SemanticVersion.Parse("2.0.0"), 200));
            Assert(await store.LoadAsync() == newest, "State store overwrote its high-water mark.");
            var path = Path.Combine(root, "state.json");
            await File.WriteAllTextAsync(path, (await File.ReadAllTextAsync(path)).Replace("{", "{\"extra\":true,", StringComparison.Ordinal));
            await ThrowsAsync<UpdateProtocolException>(async () => { await store.LoadAsync(); });
        });
    }

    private static async Task StorageRoots()
    {
        Throws<ArgumentException>(() => UpdateClient.CreateForLocalAppData(Config(), "DesktopFolders.Update.Tests-sibling"));
        var bytes = Bytes("installer"); using var client = Client(Config(), FullHandler(40, "2.0.0", bytes, bytes));
        var candidate = (await client.CheckForUpdateAsync(SemanticVersion.Parse("1.0.0"))).Candidate!;
        var liveProductRoot = Path.GetFullPath(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DesktopFolders"));
        Assert(
            !HarnessRoot.Equals(liveProductRoot, StringComparison.OrdinalIgnoreCase)
            && !HarnessRoot.StartsWith(liveProductRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase),
            "The Update harness root overlaps the live DesktopFolders profile.");

        var sibling = Path.Combine(
            Path.GetDirectoryName(HarnessRoot)!,
            "DesktopFolders.Update.Tests-sibling-" + Guid.NewGuid().ToString("N"));
        await ThrowsAsync<UpdateSecurityException>(() => client.DownloadAndVerifyAsync(candidate, sibling));
        Assert(!Directory.Exists(sibling), "Rejected sibling test root was created.");
    }

    private static async Task Cleanup()
    {
        var bytes = Bytes("installer"); using var client = Client(Config(), FullHandler(41, "2.0.0", bytes, bytes), new() { StaleFileAge = TimeSpan.FromDays(1) }, new StatelessStore());
        await Temp(async root => { var stale = Path.Combine(root, "DesktopFolders-update-stale.download"); var keep = Path.Combine(root, "keep.txt"); await File.WriteAllTextAsync(stale, "old"); await File.WriteAllTextAsync(keep, "old"); File.SetLastWriteTimeUtc(stale, DateTime.UtcNow.AddDays(-2)); File.SetLastWriteTimeUtc(keep, DateTime.UtcNow.AddDays(-2)); var candidate = (await client.CheckForUpdateAsync(SemanticVersion.Parse("1.0.0"))).Candidate!; var a = await client.DownloadAndVerifyAsync(candidate, root); var b = await client.DownloadAndVerifyAsync(candidate, root); Assert(a.InstallerPath != b.InstallerPath, "Path reused."); Assert(!File.Exists(stale) && File.Exists(keep), "Unsafe cleanup."); });
    }

    private static UpdateClient Client(UpdateRepositoryConfiguration c, Handler h, UpdateClientOptions? o = null, IUpdateStateStore? store = null) =>
        new(c, store ?? new MemoryStore(), h, new UpdateStorageBoundary(HarnessRoot), o);
    private static UpdateRepositoryConfiguration Config() => new("acme", "desktop-folders");
    private static Handler CheckHandler(long id, string version, byte[] bytes, bool prerelease = false) { var release = Release(id, "v" + version, false, prerelease, bytes.Length); var manifest = Manifest(version, "installer.exe", Hash(bytes), bytes.Length); return new Handler(r => r.RequestUri!.AbsolutePath.EndsWith("release-manifest.json") ? Json(manifest) : Json("[" + release + "]")); }
    private static Handler FullHandler(long id, string version, byte[] declared, byte[] downloaded) { var check = CheckHandler(id, version, declared); return new Handler((r, ct) => r.RequestUri!.AbsolutePath.EndsWith("installer.exe") ? Task.FromResult(Binary(downloaded)) : check.SendTest(r, ct)); }
    private static string Release(long id, string tag, bool draft, bool prerelease, int size) => $"{{\"id\":{id},\"tag_name\":\"{tag}\",\"html_url\":\"https://github.com/acme/desktop-folders/releases/tag/{tag}\",\"draft\":{draft.ToString().ToLowerInvariant()},\"prerelease\":{prerelease.ToString().ToLowerInvariant()},\"assets\":[{{\"name\":\"release-manifest.json\",\"size\":512,\"browser_download_url\":\"https://github.com/acme/desktop-folders/releases/download/{tag}/release-manifest.json\"}},{{\"name\":\"installer.exe\",\"size\":{size},\"browser_download_url\":\"https://github.com/acme/desktop-folders/releases/download/{tag}/installer.exe\"}}]}}";
    private static string Manifest(string version, string name, string hash, long size) => $"{{\"schemaVersion\":1,\"version\":\"{version}\",\"releaseUrl\":\"https://github.com/acme/desktop-folders/releases/tag/v{version}\",\"installerAssetName\":\"{name}\",\"sha256\":\"{hash}\",\"sizeBytes\":{size},\"updateBehavior\":\"download-then-prompt\",\"signingRequired\":false,\"signing\":{{\"required\":false,\"status\":\"unsigned\",\"subject\":null,\"thumbprint\":null}}}}";
    private static byte[] Bytes(string value) => Encoding.UTF8.GetBytes(value); private static string Hash(byte[] value) => Convert.ToHexString(SHA256.HashData(value)).ToLowerInvariant();
    private static HttpResponseMessage Json(string value) => new(HttpStatusCode.OK) { Content = new StringContent(value, Encoding.UTF8, "application/json") }; private static HttpResponseMessage Binary(byte[] value) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(value) }; private static HttpResponseMessage Redirect(string value) => new(HttpStatusCode.Found) { Headers = { Location = new Uri(value) } };
    private static async Task Temp(Func<string, Task> action) { var root = Path.Combine(HarnessRoot, Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root); try { await action(root); } finally { Directory.Delete(root, true); } }
    private static void Assert(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static void Throws<T>(Action action) where T : Exception { try { action(); } catch (T) { return; } throw new Exception("Expected " + typeof(T).Name); }
    private static async Task ThrowsAsync<T>(Func<Task> action) where T : Exception { try { await action(); } catch (T) { return; } throw new Exception("Expected " + typeof(T).Name); }
    private sealed class Handler : HttpMessageHandler { private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send; public Handler(Func<HttpRequestMessage, HttpResponseMessage> f) : this((r, _) => Task.FromResult(f(r))) { } public Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> f) => send = f; public int Count { get; private set; } protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) { Count++; return send(r, ct); } public Task<HttpResponseMessage> SendTest(HttpRequestMessage r, CancellationToken ct) => SendAsync(r, ct); }
    private sealed class MemoryStore : IUpdateStateStore { public UpdateAcceptanceState? State { get; private set; } public ValueTask<UpdateAcceptanceState?> LoadAsync(CancellationToken ct = default) => ValueTask.FromResult(State); public ValueTask SaveAsync(UpdateAcceptanceState state, CancellationToken ct = default) { State = state; return ValueTask.CompletedTask; } }
    private sealed class StatelessStore : IUpdateStateStore { public ValueTask<UpdateAcceptanceState?> LoadAsync(CancellationToken ct = default) => ValueTask.FromResult<UpdateAcceptanceState?>(null); public ValueTask SaveAsync(UpdateAcceptanceState state, CancellationToken ct = default) => ValueTask.CompletedTask; }
    private sealed class SlowStream : Stream
    {
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false; public override long Length => throw new NotSupportedException(); public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) { await Task.Delay(200, ct); return 0; }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException(); public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException(); public override void SetLength(long value) => throw new NotSupportedException(); public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException(); public override void Flush() { }
    }

    private sealed class ThrowingStream : Stream
    {
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false; public override long Length => throw new NotSupportedException(); public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) => ValueTask.FromException<int>(new HttpRequestException("connection dropped"));
        public override int Read(byte[] buffer, int offset, int count) => throw new HttpRequestException("connection dropped"); public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException(); public override void SetLength(long value) => throw new NotSupportedException(); public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException(); public override void Flush() { }
    }

    private sealed class IOExceptionStream : Stream
    {
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false; public override long Length => throw new NotSupportedException(); public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) => ValueTask.FromException<int>(new IOException("connection dropped"));
        public override int Read(byte[] buffer, int offset, int count) => throw new IOException("connection dropped"); public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException(); public override void SetLength(long value) => throw new NotSupportedException(); public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException(); public override void Flush() { }
    }
}
