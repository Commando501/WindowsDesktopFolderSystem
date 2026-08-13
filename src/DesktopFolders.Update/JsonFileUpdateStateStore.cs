using System.Text.Json;

namespace DesktopFolders.Update;

public sealed class JsonFileUpdateStateStore(string statePath) : IUpdateStateStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private readonly string _statePath = Path.GetFullPath(statePath ?? throw new ArgumentNullException(nameof(statePath)));

    public async ValueTask<UpdateAcceptanceState?> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_statePath)) return null;
        var info = new FileInfo(_statePath); if (info.Length > 4096) throw new UpdateProtocolException("Update state exceeds its size limit.");
        try
        {
            await using var stream = new FileStream(_statePath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
            using var document = await JsonDocument.ParseAsync(stream, new JsonDocumentOptions { MaxDepth = 4 }, cancellationToken);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw new JsonException();
            var expected = new HashSet<string>(StringComparer.Ordinal) { "schemaVersion", "highestVersion", "highestReleaseId" };
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in root.EnumerateObject()) if (!expected.Contains(property.Name) || !seen.Add(property.Name)) throw new JsonException();
            if (seen.Count != expected.Count) throw new JsonException();
            var data = root.Deserialize<StateData>(JsonOptions) ?? throw new JsonException();
            if (data.SchemaVersion != 1 || !SemanticVersion.TryParse(data.HighestVersion, out var version) || data.HighestReleaseId <= 0) throw new JsonException();
            return new(version, data.HighestReleaseId);
        }
        catch (JsonException exception) { throw new UpdateProtocolException("Persisted update state is malformed.", exception); }
    }

    public async ValueTask SaveAsync(UpdateAcceptanceState state, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(state); if (state.HighestReleaseId <= 0) throw new ArgumentOutOfRangeException(nameof(state));
        var current = await LoadAsync(cancellationToken);
        if (current is not null && (state.HighestVersion <= current.HighestVersion || state.HighestReleaseId <= current.HighestReleaseId)) return;
        var directory = Path.GetDirectoryName(_statePath) ?? throw new ArgumentException("State path requires a directory."); Directory.CreateDirectory(directory);
        var temporary = _statePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous | FileOptions.WriteThrough))
                await JsonSerializer.SerializeAsync(stream, new StateData(1, state.HighestVersion.ToString(), state.HighestReleaseId), JsonOptions, cancellationToken);
            File.Move(temporary, _statePath, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private sealed record StateData(int SchemaVersion, string HighestVersion, long HighestReleaseId);
}
