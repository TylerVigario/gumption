using System.Security.Cryptography;
using System.Text;

namespace Gumption.Configuration;

/// <summary>
/// What a secret in this computer's settings is for: each is encrypted with its own
/// <see cref="Entropy"/>, so one copied into the other's place cannot be read there, and
/// a message about one names the screen where it is entered.
/// </summary>
public sealed record SecretUse(string Entropy, string EnteredOn)
{
    /// <summary>The password, token or key of the shared site this computer follows (D8).</summary>
    public static SecretUse SharedSite { get; } = new("gumption-shared-site/1", "on the Sharing screen");

    /// <summary>The password of the database a station reads its item list from.</summary>
    public static SecretUse Database { get; } = new("gumption-database/1", "in this computer's guided setup, or on its Design screen's Station tab");
}

/// <summary>
/// Passwords as this machine's settings file keeps them: encrypted by Windows for this
/// computer, so the file shows nothing and is no use copied elsewhere.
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
/// is never left in it: a screen is where one is entered (<see cref="SecretUse.EnteredOn"/>).
/// </para>
/// </remarks>
public static class SecretStore
{
    private const string Prefix = "dpapi:";

    public static string Protect(string secret, SecretUse use) =>
        Prefix + Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(use.Entropy), DataProtectionScope.LocalMachine));

    /// <summary>The secret, or null when none is stored. Throws <see cref="InvalidDataException"/>, saying why, when it cannot be read.</summary>
    public static string? Unprotect(string? stored, SecretUse use)
    {
        if (string.IsNullOrEmpty(stored))
        {
            return null;
        }

        if (!stored.StartsWith(Prefix, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"the password in this computer's settings is not protected; enter it again {use.EnteredOn}");
        }

        try
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(stored[Prefix.Length..]), Encoding.UTF8.GetBytes(use.Entropy), DataProtectionScope.LocalMachine));
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            throw new InvalidDataException($"the password in this computer's settings cannot be read here, as when the file was copied from another computer; enter it again {use.EnteredOn}", ex);
        }
    }
}
