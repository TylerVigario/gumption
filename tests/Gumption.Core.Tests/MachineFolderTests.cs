using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;
using Gumption.Configuration;
using Gumption.Tests;
using Xunit;

namespace Gumption.Core.Tests;

/// <summary>The machine folder every account on a computer can change (D7), and which build is running.</summary>
public sealed class MachineFolderTests
{
    private static readonly SecurityIdentifier Users = new(WellKnownSidType.BuiltinUsersSid, null);

    [Fact]
    public void EveryAccountMayChangeTheMachineFolderAndWhatIsAlreadyInIt()
    {
        using var temp = new TempFolder();
        string folder = temp.File("Gumption");
        string made = Path.Combine(folder, "designs", "a.json");
        Directory.CreateDirectory(Path.GetDirectoryName(made)!);
        File.WriteAllText(made, "{}");
        Assert.False(MachineFolderAccess.EveryAccountCanChange(folder));
        Assert.False(UsersMayChange(made));

        Assert.Null(MachineFolderAccess.LetEveryAccountChange(folder));

        Assert.True(MachineFolderAccess.EveryAccountCanChange(folder));
        Assert.True(UsersMayChange(made));
        string later = Path.Combine(folder, "settings.json");
        File.WriteAllText(later, "{}");
        Assert.True(UsersMayChange(later));

        // Asked again, as every run asks: nothing more is added.
        Assert.Null(MachineFolderAccess.LetEveryAccountChange(folder));
        Assert.Equal(1, OwnRulesForUsers(folder));
    }

    [Fact]
    public void AMachineFolderNotThereYetIsMadeSo()
    {
        using var temp = new TempFolder();
        string folder = temp.File("Gumption");

        Assert.Null(MachineFolderAccess.LetEveryAccountChange(folder));

        Assert.True(Directory.Exists(folder));
        Assert.True(MachineFolderAccess.EveryAccountCanChange(folder));
    }

    [Fact]
    public void AnAccountThatMayNotLetOthersChangeItSaysSoAndWhatWouldFixIt()
    {
        using var temp = new TempFolder();
        string folder = temp.File("Gumption");
        DirectoryInfo dir = Directory.CreateDirectory(folder);

        // As though another account had made it: this one may read it and no more.
        // OWNER RIGHTS takes away the owner's own right to change who may do what.
        var readOnly = new DirectorySecurity();
        readOnly.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        readOnly.AddAccessRule(new FileSystemAccessRule(
            new SecurityIdentifier("S-1-3-4"), FileSystemRights.ReadAndExecute | FileSystemRights.Delete, AccessControlType.Allow));
        dir.SetAccessControl(readOnly);

        string? why = MachineFolderAccess.LetEveryAccountChange(folder);

        Assert.NotNull(why);
        Assert.Contains(folder, why, StringComparison.Ordinal);
        Assert.Contains("icacls", why, StringComparison.Ordinal);
        Assert.False(MachineFolderAccess.EveryAccountCanChange(folder));
    }

    [Fact]
    public void AFolderAlreadyOpenToEveryAccountIsLeftAsItIs()
    {
        using var temp = new TempFolder();
        string folder = temp.File("Gumption");
        DirectoryInfo dir = Directory.CreateDirectory(folder);

        // Made by another account, which let every account change what is in it: this one
        // may change what is in it but not who may, and has no need to.
        var opened = new DirectorySecurity();
        opened.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        opened.AddAccessRule(new FileSystemAccessRule(
            Users, FileSystemRights.Modify, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        opened.AddAccessRule(new FileSystemAccessRule(
            new SecurityIdentifier("S-1-3-4"), FileSystemRights.ReadAndExecute | FileSystemRights.Delete, AccessControlType.Allow));
        dir.SetAccessControl(opened);

        Assert.Null(MachineFolderAccess.LetEveryAccountChange(folder));
    }

    [Theory]
    [InlineData("0.1.0+c4343eebf7a6400589dd9102e682160bc3b56943", "Gumption 0.1.0 (commit c4343ee)")]
    [InlineData("0.1.0", "Gumption 0.1.0")]
    [InlineData(null, "Gumption (version unknown)")]
    public void ABuildIsDescribedByItsVersionAndCommit(string? informational, string described)
    {
        Assert.Equal(described, BuildInfo.Describe(informational));
    }

    [Theory]
    [InlineData("0.1.0-alpha.0.28+0d7d7f880655200bbc568d37cf75d2854d6a4490", "Gumption 0.1.0-alpha.0.28 (commit 0d7d7f8)")]
    [InlineData("1.2.0+0d7d7f880655200bbc568d37cf75d2854d6a4490", "Gumption 1.2.0 (commit 0d7d7f8)")]
    public void ABuildFromTheTagsIsDescribedSo(string informational, string described)
    {
        Assert.Equal(described, BuildInfo.Describe(informational));
    }

    [Fact]
    public void TheBuildIsGivenItsVersionNotTheSdksDefault()
    {
        string informational = typeof(BuildInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
        Assert.False(informational.StartsWith("1.0.0", StringComparison.Ordinal), informational);
        Assert.Equal(BuildInfo.Describe(informational), BuildInfo.Description);
    }

    private static bool UsersMayChange(string file) =>
        new FileInfo(file).GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
            .Any(r => r.IdentityReference == Users && r.AccessControlType == AccessControlType.Allow &&
                (r.FileSystemRights & FileSystemRights.Modify) == FileSystemRights.Modify);

    private static int OwnRulesForUsers(string folder) =>
        new DirectoryInfo(folder).GetAccessControl().GetAccessRules(true, false, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
            .Count(r => r.IdentityReference == Users);
}
