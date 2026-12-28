using Gumption.Configuration;
using Gumption.Sharing;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// A machine's own site is its machine folder, where Gumption also keeps its settings,
/// offline facts, shared copies and log. Published from there, the site leaves all of
/// those out, wherever the code that writes them puts them.
/// </summary>
public sealed class MachineNamesTests
{
    [Fact]
    public void WhatThisComputerWritesBesideItsSettingsIsLeftOutOfItsSite()
    {
        using var temp = new TempFolder();
        string machine = temp.File("machine");
        foreach (string file in Directory.EnumerateFiles(Path.Combine(Repo.Root, "tests", "Gumption.Core.Tests", "Fixtures", "two-stores"), "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(machine, Path.GetRelativePath(Path.Combine(Repo.Root, "tests", "Gumption.Core.Tests", "Fixtures", "two-stores"), file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        TestStation station = TestStation.Own(machine, Path.Combine(machine, "gumption.jsonc"), new LocalSettings { Station = "north" });
        station.View.Initialize(); // keeps an offline copy of the facts
        Assert.False(station.View.HasLoadErrors, string.Join(Environment.NewLine, station.View.LoadErrors));
        station.Session.Local.Save(station.SettingsPath);

        string log = Path.Combine(station.Options.Value.LogFolder, "gumption-20261213.log");
        Directory.CreateDirectory(Path.GetDirectoryName(log)!);
        File.WriteAllText(log, "this computer's log");
        string shared = Path.Combine(new SiteFollower(machine, Sites.Folder(temp.File("share"))).SharedFolder, "state.json");
        Directory.CreateDirectory(Path.GetDirectoryName(shared)!);
        File.WriteAllText(shared, "{}");

        // The copy kept of the settings, and a damaged file put aside (D62), hold what the settings do.
        File.WriteAllText(station.SettingsPath, "{ damaged");
        station.View.ReloadCommand.ExecuteAndWait();
        string[] kept = Directory.GetFiles(Path.Combine(machine, LocalSettings.KeptFolder));
        Assert.Equal(2, kept.Length);

        string[] machineFiles = [station.SettingsPath, .. kept, log, shared, .. Directory.EnumerateFiles(Path.Combine(machine, "facts"), "*", SearchOption.AllDirectories)];
        Assert.All(machineFiles, f => Assert.True(File.Exists(f), f));

        IReadOnlyList<SnapshotFile> site = SiteSnapshot.Scan(machine, station.Session.Config);

        Assert.Contains(site, f => f.Path == "gumption.jsonc");
        Assert.All(machineFiles, f => Assert.DoesNotContain(site, s => s.Path == Path.GetRelativePath(machine, f).Replace('\\', '/')));
    }
}
