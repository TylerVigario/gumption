using System.Security.Cryptography;
using System.Text;

namespace Gumption.Sharing;

/// <summary>
/// Passwords for a shared site, as this machine's settings file keeps them: encrypted by
/// Windows for this computer, so the file shows nothing and is no use copied elsewhere.
/// </summary>
/// <remarks>
/// <para>
/// Encrypted for the machine (<see cref="DataProtectionScope.LocalMachine"/>), not for
/// one Windows user, because the settings file is the machine's and a station may be
/// signed in as more than one user. So it protects a password from the settings file
/// leaving the computer, in a backup or a copy, not from someone already using it.
/// </para>
/// <para>
/// A password typed into the file by hand is refused rather than used, so a readable one
/// is never left in it: the Shared setup screen is where one is entered.
/// </para>
/// </remarks>
public static class SecretStore
{
    private const string Prefix = "dpapi:";

    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("gumption-shared-site/1");

    public static string Protect(string secret) =>
        Prefix + Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(secret), Entropy, DataProtectionScope.LocalMachine));

    /// <summary>The secret, or null when none is stored. Throws <see cref="InvalidDataException"/>, saying why, when it cannot be read.</summary>
    public static string? Unprotect(string? stored)
    {
        if (string.IsNullOrEmpty(stored))
        {
            return null;
        }

        if (!stored.StartsWith(Prefix, StringComparison.Ordinal))
        {
            throw new InvalidDataException("the password in this computer's settings is not protected; enter it again on the Shared setup screen");
        }

        try
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(stored[Prefix.Length..]), Entropy, DataProtectionScope.LocalMachine));
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            throw new InvalidDataException("the password in this computer's settings cannot be read here, as when the file was copied from another computer; enter it again on the Shared setup screen", ex);
        }
    }
}
