using Gumption.Configuration;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// A computer's settings file and the copy kept of it (D62): what is in them is never lost
/// to a damaged file without a word, nor written over by settings that were not read from it.
/// </summary>
public sealed class LocalSettingsFileTests
{
    /// <summary>What a power cut, a full disk or a slip by hand leaves of a file.</summary>
    public static TheoryData<string> Damages => ["", "\0\0\0\0\0\0\0\0", "{ \"station\": \"sou", "null", "{ \"station\": \"south\" \"use\": \"print\" }"];

    [Theory]
    [MemberData(nameof(Damages))]
    public void ADamagedFileIsReadFromTheCopyAndPutBack(string damage)
    {
        using TempFolder dir = Fixture.Temp();
        string path = dir.File("settings.json");
        new LocalSettings { Station = "south", DatabasePassword = "kept" }.Save(path);
        string whole = File.ReadAllText(path);
        Assert.Equal(whole, File.ReadAllText(LocalSettings.CopyOf(path)));

        File.WriteAllText(path, damage);
        LocalSettings read = LocalSettings.Load(path, out string? error);
        Assert.Null(error);
        Assert.Equal(("south", "kept"), (read.Station, read.DatabasePassword));
        Assert.Equal((false, true), (read.Fault!.Lost, read.Fault.Damaged));
        Assert.StartsWith($"{path} is damaged: ", read.Fault.Why, StringComparison.Ordinal);

        Assert.True(read.KeepBoth(path));
        Assert.Equal(whole, File.ReadAllText(path));
        Assert.Null(LocalSettings.Load(path, out _).Fault);
        Assert.Equal(damage, File.ReadAllText(Assert.Single(Directory.GetFiles(Path.Combine(dir.Path, LocalSettings.KeptFolder), "settings.damaged-*.json"))));
    }

    /// <summary>A save over a damaged file keeps what it did not change, from the copy, and puts the damaged file aside.</summary>
    [Fact]
    public void ASaveOverADamagedFileKeepsTheRest()
    {
        using TempFolder dir = Fixture.Temp();
        string path = dir.File("settings.json");
        new LocalSettings { Station = "south", DatabasePassword = "kept" }.Save(path);
        File.WriteAllText(path, "{ half");

        LocalSettings read = LocalSettings.Load(path, out _);
        read.Station = "north";
        read.Save(path);

        LocalSettings saved = LocalSettings.Load(path, out _);
        Assert.Equal(("north", "kept", null), (saved.Station, saved.DatabasePassword, saved.Fault));
        Assert.Equal(File.ReadAllText(path), File.ReadAllText(LocalSettings.CopyOf(path)));
        Assert.Equal("{ half", File.ReadAllText(Assert.Single(Directory.GetFiles(Path.Combine(dir.Path, LocalSettings.KeptFolder), "settings.damaged-*.json"))));
    }

    /// <summary>With the copy damaged too, nothing is known: no save takes their place, until they are begun again on purpose.</summary>
    [Fact]
    public void LostSettingsAreNotWrittenOver()
    {
        using TempFolder dir = Fixture.Temp();
        string path = dir.File("settings.json"), copy = LocalSettings.CopyOf(path);
        new LocalSettings { Station = "south" }.Save(path);
        File.WriteAllText(path, "{ half");
        File.WriteAllText(copy, "\0\0\0");

        LocalSettings lost = LocalSettings.Load(path, out string? error);
        Assert.Equal((null, true, true, error), (lost.Station, lost.Fault!.Lost, lost.Fault.Damaged, lost.Fault.All));
        Assert.Contains($"{path} is damaged", error, StringComparison.Ordinal);
        Assert.Contains($"{copy} is damaged", error, StringComparison.Ordinal);

        lost.Station = "north";
        Assert.StartsWith("this computer's settings cannot be read, so they were not changed: ", Assert.Throws<IOException>(() => lost.Save(path)).Message, StringComparison.Ordinal);
        Assert.False(lost.KeepBoth(path));
        Assert.Equal(("{ half", "\0\0\0"), (File.ReadAllText(path), File.ReadAllText(copy)));

        LocalSettings.StartAgain(path);
        LocalSettings begun = LocalSettings.Load(path, out error);
        Assert.Equal((null, null, true, null), (error, begun.Station, begun.SetUpAgain, begun.Fault));
        string kept = Path.Combine(dir.Path, LocalSettings.KeptFolder);
        Assert.Equal("{ half", File.ReadAllText(Assert.Single(Directory.GetFiles(kept, "settings.damaged-*.json"))));
        Assert.Equal("\0\0\0", File.ReadAllText(Assert.Single(Directory.GetFiles(kept, "settings.copy-damaged-*.json"))));
        Assert.Throws<InvalidOperationException>(() => LocalSettings.StartAgain(path)); // not lost now
    }

    /// <summary>A file another program holds is not damaged: it is read from the copy, and neither changed, put aside nor begun again.</summary>
    [Fact]
    public void AFileHeldByAnotherProgramIsLeftAsItIs()
    {
        using TempFolder dir = Fixture.Temp();
        string path = dir.File("settings.json"), copy = LocalSettings.CopyOf(path);
        new LocalSettings { Station = "south" }.Save(path);
        string whole = File.ReadAllText(path);
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            LocalSettings read = LocalSettings.Load(path, out _);
            Assert.Equal(("south", false, false), (read.Station, read.Fault!.Lost, read.Fault.Damaged));
            Assert.False(read.KeepBoth(path));
            read.Station = "north";
            Assert.Throws<IOException>(() => read.Save(path));

            using var both = new FileStream(copy, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            Assert.Equal((true, false), (LocalSettings.Load(path, out _).Fault!.Lost, LocalSettings.Load(path, out _).Fault!.Damaged));
            Assert.Throws<InvalidOperationException>(() => LocalSettings.StartAgain(path));
        }

        Assert.Equal((whole, whole), (File.ReadAllText(path), File.ReadAllText(copy)));
    }

    /// <summary>A file that has gone, as a disk check or a virus scanner takes one, is put back; a computer that never had one is not set up.</summary>
    [Fact]
    public void AFileThatIsGoneIsPutBack()
    {
        using TempFolder dir = Fixture.Temp();
        string path = dir.File("settings.json");
        LocalSettings none = LocalSettings.Load(path, out string? error);
        Assert.Equal((null, null, null), (error, none.Fault, none.Station));
        Assert.False(none.KeepBoth(path));
        Assert.Empty(Directory.GetFileSystemEntries(dir.Path));

        new LocalSettings { Station = "south" }.Save(path);
        File.Delete(path);
        LocalSettings read = LocalSettings.Load(path, out _);
        Assert.Equal(("south", $"{path} is gone"), (read.Station, read.Fault!.Why));
        Assert.True(read.KeepBoth(path));
        Assert.Equal("south", LocalSettings.Load(path, out _).Station);
    }

    /// <summary>A file written by hand, or put there before Gumption first ran, has its copy made when it is read.</summary>
    [Fact]
    public void AFileWrittenByHandGetsItsCopy()
    {
        using TempFolder dir = Fixture.Temp();
        string path = dir.File("settings.json");
        File.WriteAllText(path, "{ \"use\": \"design\" } // by hand");
        LocalSettings read = LocalSettings.Load(path, out _);
        Assert.False(read.KeepBoth(path));
        Assert.Equal(File.ReadAllText(path), File.ReadAllText(LocalSettings.CopyOf(path)));

        File.WriteAllText(path, "{ \"use\": \"print\" }");
        LocalSettings.Load(path, out _).KeepBoth(path);
        File.WriteAllText(path, "");
        Assert.Equal(ComputerUse.Print, LocalSettings.Load(path, out _).Use);
    }
}
