using System.Text.Json;

namespace DesktopFolders.Update;

public sealed record ReleaseManifest(SemanticVersion Version, Uri ReleaseUrl, string InstallerAssetName, string Sha256, long SizeBytes)
{
    private static readonly HashSet<string> Properties = new(StringComparer.Ordinal)
    { "schemaVersion", "version", "releaseUrl", "installerAssetName", "sha256", "sizeBytes", "updateBehavior", "signingRequired", "signing" };
    private static readonly HashSet<string> SigningProperties = new(StringComparer.Ordinal)
    { "required", "status", "subject", "thumbprint" };

    public static ReleaseManifest Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8, CommentHandling = JsonCommentHandling.Disallow, AllowTrailingCommas = false });
            var root = document.RootElement;
            EnsureExactObject(root, Properties, "release manifest");
            var schema = Required(root, "schemaVersion"); if (schema.ValueKind != JsonValueKind.Number || !schema.TryGetInt32(out var schemaValue) || schemaValue != 1) throw new UpdateProtocolException("Release manifest schemaVersion must be 1.");
            var versionText = RequiredString(root, "version", 200); if (!SemanticVersion.TryParse(versionText, out var version)) throw new UpdateProtocolException("Release manifest version is invalid.");
            var releaseUrl = ParseUrl(RequiredString(root, "releaseUrl", 2048)); GitHubHostPolicy.EnsureAllowed(releaseUrl);
            var name = RequiredString(root, "installerAssetName", 255); if (name != Path.GetFileName(name) || !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) throw new UpdateProtocolException("Installer asset name is invalid.");
            var hash = RequiredString(root, "sha256", 64); if (hash.Length != 64 || hash.Any(character => !Uri.IsHexDigit(character))) throw new UpdateProtocolException("Manifest SHA-256 is invalid.");
            var sizeElement = Required(root, "sizeBytes"); if (sizeElement.ValueKind != JsonValueKind.Number || !sizeElement.TryGetInt64(out var size) || size <= 0) throw new UpdateProtocolException("Manifest sizeBytes is invalid.");
            if (RequiredString(root, "updateBehavior", 64) != "download-then-prompt") throw new UpdateProtocolException("Manifest updateBehavior is unsupported.");
            var signingRequiredElement = Required(root, "signingRequired");
            if (signingRequiredElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw new UpdateProtocolException("Manifest signingRequired is invalid.");
            var signing = Required(root, "signing"); EnsureExactObject(signing, SigningProperties, "manifest signing metadata");
            var requiredElement = Required(signing, "required");
            if (requiredElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False) || requiredElement.GetBoolean() != signingRequiredElement.GetBoolean()) throw new UpdateProtocolException("Manifest signing metadata is inconsistent.");
            var status = RequiredString(signing, "status", 32);
            if (status is not ("valid" or "unsigned")) throw new UpdateProtocolException("Manifest signing status is invalid.");
            var subject = NullableString(signing, "subject", 1024);
            var thumbprint = NullableString(signing, "thumbprint", 128);
            if (status == "unsigned")
            {
                if (signingRequiredElement.GetBoolean() || subject is not null || thumbprint is not null)
                    throw new UpdateProtocolException("Required or identified signing metadata cannot report an unsigned installer.");
            }
            else if (string.IsNullOrWhiteSpace(subject)
                     || thumbprint is null
                     || thumbprint.Length != 40
                     || thumbprint.Any(character => !Uri.IsHexDigit(character)))
            {
                throw new UpdateProtocolException("Valid signing metadata requires a signer subject and SHA-1 certificate thumbprint.");
            }
            return new(version, releaseUrl, name, hash.ToLowerInvariant(), size);
        }
        catch (UpdateException) { throw; }
        catch (Exception exception) when (exception is JsonException or FormatException or InvalidOperationException) { throw new UpdateProtocolException("Release manifest is malformed.", exception); }
    }

    private static JsonElement Required(JsonElement root, string name) => root.TryGetProperty(name, out var value) ? value : throw new UpdateProtocolException($"Release manifest requires '{name}'.");
    private static string RequiredString(JsonElement root, string name, int max) { var element = Required(root, name); if (element.ValueKind != JsonValueKind.String) throw new UpdateProtocolException($"Release manifest '{name}' must be a string."); var value = element.GetString()!; if (value.Length is 0 || value.Length > max) throw new UpdateProtocolException($"Release manifest '{name}' is invalid."); return value; }
    private static Uri ParseUrl(string value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) ? uri : throw new UpdateProtocolException("Release URL is invalid.");
    private static void EnsureExactObject(JsonElement element, HashSet<string> expected, string description)
    {
        if (element.ValueKind != JsonValueKind.Object) throw new UpdateProtocolException($"The {description} must be an object.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject()) if (!expected.Contains(property.Name) || !seen.Add(property.Name)) throw new UpdateProtocolException($"The {description} has an unsupported schema.");
        if (seen.Count != expected.Count) throw new UpdateProtocolException($"The {description} is missing required fields.");
    }
    private static string? NullableString(JsonElement root, string name, int max)
    {
        var element = Required(root, name);
        if (element.ValueKind == JsonValueKind.Null) return null;
        if (element.ValueKind != JsonValueKind.String || element.GetString()!.Length > max) throw new UpdateProtocolException($"Manifest signing '{name}' is invalid.");
        return element.GetString();
    }
}
