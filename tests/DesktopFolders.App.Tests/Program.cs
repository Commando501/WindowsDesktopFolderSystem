namespace DesktopFolders.App.Tests;

internal static class Program
{
    [STAThread]
    private static async Task<int> Main()
    {
        var failures = 0;
        foreach (var test in TestCatalog.All)
        {
            try
            {
                await test.Run();
                Console.WriteLine($"PASS {test.Name}");
            }
            catch (Exception exception)
            {
                failures++;
                Console.Error.WriteLine($"FAIL {test.Name}: {exception}");
            }
        }
        Console.WriteLine($"{TestCatalog.All.Count - failures}/{TestCatalog.All.Count} tests passed.");
        return failures == 0 ? 0 : 1;
    }
}
