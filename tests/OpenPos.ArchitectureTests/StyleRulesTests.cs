// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.ArchitectureTests;

/// <summary>Code style rules: usings live in one <c>GlobalUsings.cs</c> per project.</summary>
public sealed class StyleRulesTests
{
    private static readonly string[] ProjectRoots = ["src", "tests"];

    [Fact]
    public void SourceFiles_OutsideGlobalUsings_HaveNoUsingDirectives()
    {
        var offenders = SourceFiles()
            .Where(file => Path.GetFileName(file) != "GlobalUsings.cs")
            .Where(file => File.ReadLines(file).Any(line => line.StartsWith("using ", StringComparison.Ordinal) || line.StartsWith("global using ", StringComparison.Ordinal)))
            .Select(Relative)
            .Order()
            .ToList();

        Assert.True(offenders.Count == 0, $"using directives outside GlobalUsings.cs: {string.Join(", ", offenders)}");
    }

    [Fact]
    public void Projects_Always_HaveGlobalUsings()
    {
        var missing = ProjectRoots
            .SelectMany(root => Directory.EnumerateFiles(Path.Combine(Architecture.RepositoryRoot(), root), "*.csproj", SearchOption.AllDirectories))
            .Select(project => Path.GetDirectoryName(project)!)
            .Where(directory => !File.Exists(Path.Combine(directory, "GlobalUsings.cs")))
            .Select(Relative)
            .Order()
            .ToList();

        Assert.True(missing.Count == 0, $"projects without GlobalUsings.cs: {string.Join(", ", missing)}");
    }

    private static IEnumerable<string> SourceFiles() =>
        ProjectRoots
            .SelectMany(root => Directory.EnumerateFiles(Path.Combine(Architecture.RepositoryRoot(), root), "*.cs", SearchOption.AllDirectories))
            .Where(file => !HasSegment(file, "obj") && !HasSegment(file, "bin") && !HasSegment(file, "Migrations"));

    private static bool HasSegment(string path, string segment) =>
        path.Split(Path.DirectorySeparatorChar).Contains(segment);

    private static string Relative(string path) =>
        Path.GetRelativePath(Architecture.RepositoryRoot(), path);
}
