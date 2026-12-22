using System.Xml.Linq;

namespace HelloWorld.Architecture.Tests;

/// <summary>A project under src/, described by its project file rather than its compiled assembly.</summary>
internal sealed record SourceProject(
    string Name,
    string Area,
    IReadOnlyList<string> ProjectReferences,
    IReadOnlyList<string> PackageReferences)
{
    public const string SharedArea = "Shared";

    public static IReadOnlyList<SourceProject> LoadAll()
    {
        var sourceRoot = Path.Combine(FindRepositoryRoot(), "src");

        return [.. Directory
            .EnumerateFiles(sourceRoot, "*.csproj", SearchOption.AllDirectories)
            .Select(path => Load(sourceRoot, path))];
    }

    private static SourceProject Load(string sourceRoot, string path)
    {
        var document = XDocument.Load(path);

        // The first folder under src/ is the service, or "Shared".
        var area = Path.GetRelativePath(sourceRoot, path).Split(Path.DirectorySeparatorChar)[0];

        return new SourceProject(
            Path.GetFileNameWithoutExtension(path),
            area,
            [.. Includes(document, "ProjectReference")
                .Select(include => Path.GetFileNameWithoutExtension(include.Replace('\\', '/')))],
            [.. Includes(document, "PackageReference")]);
    }

    private static IEnumerable<string> Includes(XDocument document, string element) =>
        document.Descendants(element).Select(item => item.Attribute("Include")?.Value).OfType<string>();

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "HelloWorld.Distributed.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException("Could not find HelloWorld.Distributed.slnx above the test output.");
    }
}
