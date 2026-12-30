namespace JC.CLI.Tests;

public static class Repository
{
    public static string Root { get; } = FindRoot();

    private static string FindRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "JC-Packages.sln")))
            folder = folder.Parent;
        return folder?.FullName ?? throw new InvalidOperationException("JC-Packages.sln was not found.");
    }
}
