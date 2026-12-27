using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// A screen opened over another without a taskbar button of its own, minimized, takes the
/// window under it to the taskbar, rather than being left as a small title bar at the
/// bottom left of the desktop (<c>MinimizesWithOwner</c>).
/// </summary>
public sealed class MinimizeTests
{
    [Fact]
    public void EveryScreenWithoutATaskbarButtonMinimizesWithTheOneUnderIt()
    {
        string folder = Path.Combine(Repo.Root, "src", "Gumption.Station");
        string[] screens =
        [
            .. Directory.EnumerateFiles(folder, "*.xaml")
                .Where(file => File.ReadAllText(file) is var xaml
                    && xaml.StartsWith("<Window ", StringComparison.Ordinal)
                    && xaml.Contains("ShowInTaskbar=\"False\"", StringComparison.Ordinal)
                    && !xaml.Contains("ResizeMode=\"NoResize\"", StringComparison.Ordinal))
                .Select(Path.GetFileNameWithoutExtension)
                .Order(StringComparer.Ordinal)!,
        ];

        Assert.Equal(["AboutWindow", "EarlierVersionsWindow", "OrdersWindow", "PrintedLabelsWindow", "RunWindow", "SaveRunWindow", "SavedRunsWindow", "SetupWindow", "StationsWindow", "TagsWindow"], screens);
        Assert.All(screens, screen =>
            Assert.Contains("MinimizesWithOwner.Apply(this);", File.ReadAllText(Path.Combine(folder, screen + ".xaml.cs")), StringComparison.Ordinal));
    }
}
