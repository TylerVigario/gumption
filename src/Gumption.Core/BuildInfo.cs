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
