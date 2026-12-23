using System.Text.RegularExpressions;

namespace HelloWorld.TestSupport;

/// <summary>Finds the files that the real deployment uses, so the tests cannot drift away from them.</summary>
public static class Repository
{
    public static string Root { get; } = FindRoot();

    public static string PathTo(params string[] parts) => Path.Combine([Root, .. parts]);

    /// <summary>The exact image version in the Compose file, so an update there also changes the tests.</summary>
    public static string Image(string name) =>
        Regex.Match(File.ReadAllText(PathTo("deploy", "compose.yaml")), $@"image: (\S*{Regex.Escape(name)}:\S+)") is { Success: true } match
            ? match.Groups[1].Value
            : throw new InvalidOperationException($"compose.yaml does not use an image named {name}.");

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "HelloWorld.Distributed.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The tests must run inside the repository.");
    }
}
