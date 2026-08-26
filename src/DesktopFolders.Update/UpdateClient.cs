using System.Buffers;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DesktopFolders.Update;

public sealed class UpdateClient : IDisposable
{
    private const string ManifestName = "release-manifest.json";
    private const string FilePrefix = "DesktopFolders-update-";
    private readonly UpdateRepositoryConfiguration _configuration;
    private readonly IUpdateStateStore _stateStore;
    private readonly HttpClient _httpClient;
    private readonly UpdateClientOptions _options;
    private readonly UpdateStorageBoundary _storageBoundary;

    public UpdateClient(UpdateRepositoryConfiguration configuration, IUpdateStateStore stateStore, UpdateClientOptions? options = null)
        : this(configuration, stateStore, new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }, options)
    {
    }

    public UpdateClient(UpdateRepositoryConfiguration configuration, IUpdateStateStore stateStore, HttpMessageHandler handler, UpdateClientOptions? options = null)
        : this(configuration, stateStore, handler, CreateProductionStorageBoundary(), options)
    {
    }

    internal UpdateClient(
        UpdateRepositoryConfiguration configuration,
        IUpdateStateStore stateStore,
        HttpMessageHandler handler,
        UpdateStorageBoundary storageBoundary,
        UpdateClientOptions? options = null)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration)); _stateStore = stateStore ?? throw new ArgumentNullException(nameof(stateStore)); _options = options ?? new();
        _storageBoundary = storageBoundary ?? throw new ArgumentNullException(nameof(storageBoundary));
        if (_options.MaxApiResponseBytes <= 0 || _options.MaxDownloadBytes <= 0 || _options.MaxRedirects < 0 || _options.RequestTimeout <= TimeSpan.Zero || _options.StaleFileAge < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(options));
        _httpClient = new HttpClient(handler ?? throw new ArgumentNullException(nameof(handler)), disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("DesktopFolders-Updater/1.0"); _httpClient.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    public static UpdateClient CreateForLocalAppData(UpdateRepositoryConfiguration configuration, string productDirectoryName, UpdateClientOptions? options = null)
    {
        if (!string.Equals(productDirectoryName, "DesktopFolders", StringComparison.Ordinal))
            throw new ArgumentException("The updater state must use the DesktopFolders LocalAppData directory.", nameof(productDirectoryName));
        var productRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), productDirectoryName);
        return new(configuration, new JsonFileUpdateStateStore(Path.Combine(productRoot, "update-state.json")), options);
    }

    public async Task<UpdateCheckResult> CheckForUpdateAsync(SemanticVersion installedVersion, bool includePrereleases = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(installedVersion); if (!_configuration.IsConfigured) return new(UpdateCheckStatus.Unconfigured);
        var api = new Uri($"https://api.github.com/repos/{_configuration.Owner}/{_configuration.Repository}/releases");
        var json = await GetBoundedTextAsync(api, _options.MaxApiResponseBytes, cancellationToken);
        foreach (var release in ParseReleases(json, _configuration).OrderByDescending(value => value.Version))
        {
            if (release.Draft || release.Prerelease && !includePrereleases || release.Version <= installedVersion) continue;
            var prior = await _stateStore.LoadAsync(cancellationToken); if (UpdateAcceptancePolicy.IsRejected(release.Version, release.Id, prior)) continue;
            var manifestAsset = FindUniqueAsset(release.Assets, ManifestName); if (manifestAsset is null) continue;
            var manifest = ReleaseManifest.Parse(await GetBoundedTextAsync(manifestAsset.Url, _options.MaxApiResponseBytes, cancellationToken));
            if (manifest.Version != release.Version || manifest.ReleaseUrl != release.HtmlUrl) throw new UpdateProtocolException("Manifest does not match its GitHub release.");
            var installer = FindUniqueAsset(release.Assets, manifest.InstallerAssetName) ?? throw new UpdateProtocolException("Manifest installer asset is missing.");
            if (installer.Size != manifest.SizeBytes) throw new UpdateProtocolException("GitHub installer size does not match the manifest.");
            return new(UpdateCheckStatus.UpdateAvailable, new(release.Id, release.Version, release.HtmlUrl, installer.Url, manifest));
        }
        return new(UpdateCheckStatus.NoUpdate);
    }

    public async Task<VerifiedInstaller> DownloadAndVerifyAsync(UpdateCandidate candidate, string localAppDataTempRoot, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(candidate); if (string.IsNullOrWhiteSpace(localAppDataTempRoot)) throw new ArgumentException("A caller-supplied temp root is required.", nameof(localAppDataTempRoot));
        var root = Path.GetFullPath(localAppDataTempRoot); _storageBoundary.EnsureContained(root); Directory.CreateDirectory(root); CleanStaleFiles(root);
        var prior = await _stateStore.LoadAsync(cancellationToken); if (UpdateAcceptancePolicy.IsRejected(candidate.Version, candidate.ReleaseId, prior)) throw new UpdateSecurityException("Release is a downgrade or replay.");
        if (candidate.Manifest.SizeBytes > _options.MaxDownloadBytes) throw new UpdateSecurityException("Installer exceeds the download byte limit.");
        var path = Path.Combine(root, FilePrefix + Guid.NewGuid().ToString("N") + ".download");
        using var transferTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken); transferTimeout.CancelAfter(_options.RequestTimeout);
        try
        {
            await using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            using var response = await SendAsync(candidate.InstallerUri, HttpCompletionOption.ResponseHeadersRead, transferTimeout.Token);
            if (response.Content.Headers.ContentLength is long length && (length != candidate.Manifest.SizeBytes || length > _options.MaxDownloadBytes)) throw new UpdateSecurityException("Installer Content-Length is invalid.");
            await using var input = await response.Content.ReadAsStreamAsync(transferTimeout.Token); using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = ArrayPool<byte>.Shared.Rent(64 * 1024); long total = 0;
            try { while (true) { int read; try { read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), transferTimeout.Token); } catch (IOException exception) { throw new UpdateNetworkException("Installer download failed.", exception); } if (read == 0) break; total += read; if (total > _options.MaxDownloadBytes || total > candidate.Manifest.SizeBytes) throw new UpdateSecurityException("Installer exceeds its allowed size."); hash.AppendData(buffer, 0, read); await output.WriteAsync(buffer.AsMemory(0, read), transferTimeout.Token); } }
            finally { ArrayPool<byte>.Shared.Return(buffer); }
            await output.FlushAsync(transferTimeout.Token);
            if (total != candidate.Manifest.SizeBytes) throw new UpdateSecurityException("Installer size does not match the manifest.");
            var actualHash = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant(); if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(actualHash), Convert.FromHexString(candidate.Manifest.Sha256))) throw new UpdateSecurityException("Installer SHA-256 does not match the manifest.");
            await output.DisposeAsync();
            var finalPath = Path.Combine(root, FilePrefix + Guid.NewGuid().ToString("N") + "-" + candidate.Manifest.InstallerAssetName); File.Move(path, finalPath);
            return new(finalPath, candidate.ReleaseId, candidate.Version)
            {
                VerifiedSizeBytes = candidate.Manifest.SizeBytes,
                VerifiedSha256 = candidate.Manifest.Sha256
            };
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested) { if (File.Exists(path)) File.Delete(path); throw new UpdateNetworkException("Installer download timed out.", exception); }
        catch (HttpRequestException exception) { if (File.Exists(path)) File.Delete(path); throw new UpdateNetworkException("Installer download failed.", exception); }
        catch { if (File.Exists(path)) File.Delete(path); throw; }
    }

    public async Task AcceptVerifiedInstallerAsync(VerifiedInstaller installer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(installer);
        var path = Path.GetFullPath(installer.InstallerPath);
        _storageBoundary.EnsureContained(path);
        if (installer.VerifiedSizeBytes <= 0 || installer.VerifiedSha256.Length != 64)
            throw new UpdateSecurityException("Installer is not a pending verification from this updater.");

        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (stream.Length != installer.VerifiedSizeBytes) throw new UpdateSecurityException("Pending installer size changed after verification.");
            var actualHash = await SHA256.HashDataAsync(stream, cancellationToken);
            if (!CryptographicOperations.FixedTimeEquals(actualHash, Convert.FromHexString(installer.VerifiedSha256)))
                throw new UpdateSecurityException("Pending installer SHA-256 changed after verification.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new UpdateSecurityException("Pending installer could not be reverified.", exception);
        }

        var prior = await _stateStore.LoadAsync(cancellationToken);
        if (UpdateAcceptancePolicy.IsRejected(installer.Version, installer.ReleaseId, prior))
            throw new UpdateSecurityException("Release is a downgrade or replay.");
        await _stateStore.SaveAsync(new(installer.Version, installer.ReleaseId), cancellationToken);
    }

    private async Task<string> GetBoundedTextAsync(Uri uri, long maxBytes, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken); timeout.CancelAfter(_options.RequestTimeout);
        try
        {
            using var response = await SendAsync(uri, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (response.Content.Headers.ContentLength > maxBytes) throw new UpdateProtocolException("Response exceeds its byte limit.");
            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token); using var memory = new MemoryStream();
            var buffer = new byte[8192]; long total = 0; while (true) { var read = await stream.ReadAsync(buffer, timeout.Token); if (read == 0) break; total += read; if (total > maxBytes) throw new UpdateProtocolException("Response exceeds its byte limit."); memory.Write(buffer, 0, read); }
            try { return new UTF8Encoding(false, true).GetString(memory.ToArray()); } catch (DecoderFallbackException exception) { throw new UpdateProtocolException("Response is not valid UTF-8.", exception); }
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested) { throw new UpdateNetworkException("Update response timed out.", exception); }
        catch (HttpRequestException exception) { throw new UpdateNetworkException("Update response could not be read.", exception); }
        catch (IOException exception) { throw new UpdateNetworkException("Update response could not be read.", exception); }
    }

    private async Task<HttpResponseMessage> SendAsync(Uri initialUri, HttpCompletionOption completion, CancellationToken cancellationToken)
    {
        var current = initialUri;
        for (var redirect = 0; ; redirect++)
        {
            GitHubHostPolicy.EnsureAllowed(current); using var request = new HttpRequestMessage(HttpMethod.Get, current); using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken); timeout.CancelAfter(_options.RequestTimeout);
            HttpResponseMessage response; try { response = await _httpClient.SendAsync(request, completion, timeout.Token); } catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested) { throw new UpdateNetworkException("Update request timed out.", exception); } catch (HttpRequestException exception) { throw new UpdateNetworkException("Update request failed.", exception); }
            if ((int)response.StatusCode is >= 300 and <= 399) { var location = response.Headers.Location; response.Dispose(); if (location is null) throw new UpdateNetworkException("Redirect lacks a Location header."); if (redirect >= _options.MaxRedirects) throw new UpdateNetworkException("Update request exceeded its redirect limit."); current = location.IsAbsoluteUri ? location : new Uri(current, location); GitHubHostPolicy.EnsureAllowed(current); continue; }
            if (!response.IsSuccessStatusCode) { var status = response.StatusCode; response.Dispose(); throw new UpdateNetworkException($"Update request failed with HTTP {(int)status}."); }
            return response;
        }
    }

    private static IReadOnlyList<Release> ParseReleases(string json, UpdateRepositoryConfiguration configuration)
    {
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 }); if (document.RootElement.ValueKind != JsonValueKind.Array) throw new JsonException(); var releases = new List<Release>();
            foreach (var item in document.RootElement.EnumerateArray()) { if (item.ValueKind != JsonValueKind.Object || !Required(item, "id").TryGetInt64(out var id) || id <= 0) throw new JsonException(); var tag = String(item, "tag_name"); var versionText = tag.StartsWith('v') ? tag[1..] : tag; if (!SemanticVersion.TryParse(versionText, out var version)) throw new JsonException(); var url = Uri(String(item, "html_url")); EnsureRepositoryUri(url, configuration, $"/{configuration.Owner}/{configuration.Repository}/releases/tag/{tag}", "release page"); var assets = Required(item, "assets"); if (assets.ValueKind != JsonValueKind.Array) throw new JsonException(); var parsed = new List<Asset>(); foreach (var asset in assets.EnumerateArray()) { var size = Required(asset, "size"); if (!size.TryGetInt64(out var bytes) || bytes < 0) throw new JsonException(); var name = String(asset, "name"); var assetUrl = Uri(String(asset, "browser_download_url")); EnsureRepositoryAssetUri(assetUrl, configuration, tag); parsed.Add(new(name, bytes, assetUrl)); } releases.Add(new(id, version, url, Bool(item, "draft"), Bool(item, "prerelease"), parsed)); }
            return releases;
        }
        catch (UpdateException) { throw; }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or FormatException) { throw new UpdateProtocolException("GitHub release response is malformed.", exception); }
    }

    private static void EnsureRepositoryUri(Uri uri, UpdateRepositoryConfiguration configuration, string path, string description)
    {
        GitHubHostPolicy.EnsureAllowed(uri);
        var expected = new Uri($"https://github.com{path}");
        if (System.Uri.Compare(uri, expected, UriComponents.HttpRequestUrl, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) != 0)
            throw new UpdateSecurityException($"GitHub {description} is not bound to the configured repository.");
    }

    private static void EnsureRepositoryAssetUri(Uri uri, UpdateRepositoryConfiguration configuration, string tag)
    {
        GitHubHostPolicy.EnsureAllowed(uri);
        var expectedPrefix = new Uri($"https://github.com/{configuration.Owner}/{configuration.Repository}/releases/download/{tag}/").AbsolutePath;
        if (!uri.IdnHost.Equals("github.com", StringComparison.OrdinalIgnoreCase)
            || !uri.AbsolutePath.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase))
            throw new UpdateSecurityException("GitHub release asset is not bound to the configured repository.");
    }

    private static Asset? FindUniqueAsset(IReadOnlyList<Asset> assets, string name)
    {
        Asset? match = null;
        foreach (var asset in assets)
        {
            if (!string.Equals(asset.Name, name, StringComparison.Ordinal))
            {
                continue;
            }

            if (match is not null)
            {
                throw new UpdateProtocolException($"GitHub release contains duplicate '{name}' assets.");
            }

            match = asset;
        }

        return match;
    }

    private void CleanStaleFiles(string root) { var cutoff = DateTime.UtcNow - _options.StaleFileAge; foreach (var path in Directory.EnumerateFiles(root, FilePrefix + "*", SearchOption.TopDirectoryOnly)) { var full = Path.GetFullPath(path); if (Path.GetDirectoryName(full) == root && File.GetLastWriteTimeUtc(full) < cutoff) { try { File.Delete(full); } catch (IOException) { } catch (UnauthorizedAccessException) { } } } }
    private static UpdateStorageBoundary CreateProductionStorageBoundary() =>
        new(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DesktopFolders"));
    private static JsonElement Required(JsonElement item, string name) => item.TryGetProperty(name, out var value) ? value : throw new JsonException(); private static string String(JsonElement item, string name) { var value = Required(item, name); return value.ValueKind == JsonValueKind.String ? value.GetString()! : throw new JsonException(); }
    private static bool Bool(JsonElement item, string name) { var value = Required(item, name); return value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : throw new JsonException(); }
    private static Uri Uri(string value) => System.Uri.TryCreate(value, UriKind.Absolute, out var uri) ? uri : throw new JsonException();
    public void Dispose() => _httpClient.Dispose();
    private sealed record Asset(string Name, long Size, Uri Url); private sealed record Release(long Id, SemanticVersion Version, Uri HtmlUrl, bool Draft, bool Prerelease, IReadOnlyList<Asset> Assets);
}
