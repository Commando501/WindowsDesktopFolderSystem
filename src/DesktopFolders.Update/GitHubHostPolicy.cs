namespace DesktopFolders.Update;

public static class GitHubHostPolicy
{
    private static readonly HashSet<string> AllowedHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "api.github.com", "github.com", "objects.githubusercontent.com", "github-releases.githubusercontent.com", "release-assets.githubusercontent.com"
    };

    public static void EnsureAllowed(Uri uri)
    {
        if (!uri.IsAbsoluteUri || uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort || !string.IsNullOrEmpty(uri.UserInfo) || !AllowedHosts.Contains(uri.IdnHost))
            throw new UpdateSecurityException($"Update URL is not an allowed GitHub HTTPS URL: {uri}.");
    }
}
