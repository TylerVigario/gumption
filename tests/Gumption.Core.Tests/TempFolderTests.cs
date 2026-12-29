using Xunit;

namespace Gumption.Tests;

/// <summary>The tests' own temporary folders: another program reading one fails no test, and a file left open does.</summary>
public sealed class TempFolderTests
{
    [Fact]
    public async Task AFileAnotherProgramIsReadingIsWaitedFor()
    {
        var temp = new TempFolder();
        FileStream reading = Written(temp);
        Task done = Task.Run(async () =>
        {
            await Task.Delay(300);
            await reading.DisposeAsync();
        }, TestContext.Current.CancellationToken);
        temp.Dispose();
        await done;
        Assert.False(Directory.Exists(temp.Path));
    }

    [Fact]
    public void AFileLeftOpenIsNot()
    {
        var temp = new TempFolder { Patience = TimeSpan.FromMilliseconds(200) };
        using (Written(temp))
        {
            Assert.Throws<IOException>(temp.Dispose);
        }

        temp.Dispose();
        Assert.False(Directory.Exists(temp.Path));
    }

    private static FileStream Written(TempFolder temp)
    {
        File.WriteAllText(temp.File("products.csv"), "code");
        return new FileStream(temp.File("products.csv"), FileMode.Open, FileAccess.Read, FileShare.Read);
    }
}
