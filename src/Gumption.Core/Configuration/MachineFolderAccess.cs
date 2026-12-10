using System.Security.AccessControl;
using System.Security.Principal;

namespace Gumption.Configuration;

/// <summary>
/// Who may change what Gumption keeps in its machine folder, <c>C:\ProgramData\Gumption</c>:
/// every account on the computer (D7).
/// </summary>
/// <remarks>
/// ProgramData lets every account read what is in it, but only the account that made a
/// file may change it. Left that way, the account that first ran Gumption would own the
/// machine's site and settings, and a station's own account, or the next person at a
/// desk, could not save them. A program that shares a folder there sets its permissions,
/// usually in its installer; Gumption has none, so it does it itself, when it first makes
/// the folder or on the next run of an account allowed to.
/// </remarks>
public static class MachineFolderAccess
{
    /// <summary>BUILTIN\Users, by its SID, so that it is found on Windows in any language.</summary>
    private static readonly SecurityIdentifier Users = new(WellKnownSidType.BuiltinUsersSid, null);

    private const InheritanceFlags ToEverythingInside = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;

    /// <summary>Whether every account on this computer may change what is in <paramref name="folder"/>, now and later.</summary>
    public static bool EveryAccountCanChange(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return false;
        }

        foreach (FileSystemAccessRule rule in new DirectoryInfo(folder).GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier)))
        {
            if (rule.IdentityReference == Users &&
                rule.AccessControlType == AccessControlType.Allow &&
                (rule.FileSystemRights & FileSystemRights.Modify) == FileSystemRights.Modify &&
                (rule.InheritanceFlags & ToEverythingInside) == ToEverythingInside &&
                (rule.PropagationFlags & PropagationFlags.InheritOnly) == 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Makes <paramref name="folder"/> if it is not there, and lets every account on this
    /// computer change what is in it: the files already there and any made later.
    /// </summary>
    /// <returns>Null when every account can; otherwise why not, and what would fix it.</returns>
    public static string? LetEveryAccountChange(string folder)
    {
        try
        {
            var dir = new DirectoryInfo(folder);
            dir.Create();
            if (EveryAccountCanChange(folder))
            {
                return null;
            }

            DirectorySecurity acl = dir.GetAccessControl();
            acl.AddAccessRule(new FileSystemAccessRule(Users, FileSystemRights.Modify, ToEverythingInside, PropagationFlags.None, AccessControlType.Allow));
            dir.SetAccessControl(acl);
            return null;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or PrivilegeNotHeldException)
        {
            string owner = Owner(folder) is { } who ? $"was made by {who}, and " : string.Empty;
            return $"{folder} {owner}this Windows account may not let other accounts change it, so what another account saves there may be refused. " +
                $"Start Gumption once as the account that made it, or as an administrator run: icacls \"{folder}\" /grant *S-1-5-32-545:(OI)(CI)M";
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            return $"could not let every account change {folder}: {ex.Message}";
        }
    }

    private static string? Owner(string folder)
    {
        try
        {
            return new DirectoryInfo(folder).GetAccessControl(AccessControlSections.Owner).GetOwner(typeof(NTAccount))?.Value;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IdentityNotMappedException or IOException)
        {
            return null;
        }
    }
}
