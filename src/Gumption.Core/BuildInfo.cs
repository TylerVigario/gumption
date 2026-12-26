using System.Reflection;

namespace Gumption;

/// <summary>Which Gumption this is: its version and the commit it was built from.</summary>
public static class BuildInfo
{
    /// <summary>
    /// This build, as people read it: <c>Gumption 1.2.0 (commit c4343ee)</c>. The version
    /// comes from the release tags through MinVer (D10); the .NET SDK adds the commit, as
    /// <c>1.2.0+&lt;sha&gt;</c>, when it builds in a git repository.
    /// </summary>
    public static string Description { get; } = Describe(
        typeof(BuildInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    /// <summary>This build without its commit, for a sentence: <c>Gumption 1.2.0</c>.</summary>
    public static string Name { get; } = Description.Split(" (commit", 2)[0];

    /// <summary>Gumption's copyright notice, as the build sets it: <c>Copyright</c> in Directory.Build.props.</summary>
    public static string Copyright { get; } =
        typeof(BuildInfo).Assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright ?? string.Empty;

    /// <summary>
    /// Where Gumption's source code is: <c>RepositoryUrl</c> in Directory.Build.props, which
    /// the .NET SDK writes into each assembly as its <c>RepositoryUrl</c> metadata. Empty if a
    /// build left it out.
    /// </summary>
    public static string SourceUrl { get; } =
        typeof(BuildInfo).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "RepositoryUrl")?.Value ?? string.Empty;

    /// <summary>An informational version, <c>0.1.0+&lt;sha&gt;</c>, as people read it.</summary>
    public static string Describe(string? informational)
    {
        if (string.IsNullOrWhiteSpace(informational))
        {
            return "Gumption (version unknown)";
        }

        int plus = informational.IndexOf('+', StringComparison.Ordinal);
        if (plus < 0)
        {
            return $"Gumption {informational}";
        }

        string commit = informational[(plus + 1)..];
        return $"Gumption {informational[..plus]} (commit {commit[..Math.Min(7, commit.Length)]})";
    }
}
