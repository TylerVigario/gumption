namespace Gumption.Sharing;

/// <summary>
/// A lock file as it was seen in one look: whether it is there, and when it was last
/// written, in UTC, if the site says. Read in one request where the protocol allows, since
/// asked apart, a lock let go between the two reads as there but of no age, and looks
/// abandoned.
/// </summary>
internal readonly record struct LockLook(bool Exists, DateTime? WrittenUtc)
{
    public static LockLook Gone => new(false, null);
}

/// <summary>A shared site's lock file, as one kind of site creates, reads and deletes it.</summary>
/// <typeparam name="THeld">What is held while the lock is: a handle, or the lock's path.</typeparam>
internal interface ILockFile<THeld>
    where THeld : class
{
    /// <summary>The lock file's name, for a message about it.</summary>
    string Name { get; }

    /// <summary>The lock, taken; or null, with what refused it if anything was thrown, when one is there already or it cannot be made now.</summary>
    THeld? TryCreate(out Exception? refused);

    LockLook Look();

    /// <summary>Whether it was deleted: false when it is gone already, or cannot be deleted now.</summary>
    bool TryDelete();
}

/// <summary>
/// Taking a shared site's lock, the same for every kind of site that has one: a folder,
/// SFTP and FTP (D8). Publishers take turns by holding a lock file beside the pointer. One
/// left by a computer that lost its connection is broken once it is five minutes old, if
/// the site says how old it is; one whose age it does not say is never broken, since a
/// lock wrongly thought abandoned lets two publishes both succeed.
/// </summary>
internal static class SiteLock
{
    public static readonly TimeSpan Stale = TimeSpan.FromMinutes(5);

    public const int Attempts = 40;

    /// <summary>The lock, taken: waiting out another publisher, and breaking a lock left long enough to be abandoned.</summary>
    /// <param name="display">The shared site, as its messages name it.</param>
    /// <param name="clock">The time now, against which a lock's age is read; the system's unless a test sets it.</param>
    /// <param name="wait">A wait between attempts; the thread's own unless a test sets it.</param>
    /// <exception cref="SiteRemoteException">Another computer held it throughout, or it could not be made.</exception>
    public static THeld Take<THeld>(ILockFile<THeld> file, string display, TimeProvider? clock = null, Action<TimeSpan>? wait = null)
        where THeld : class
    {
        clock ??= TimeProvider.System;
        wait ??= Thread.Sleep;
        Exception? refused = null;
        for (int attempt = 0; attempt < Attempts; attempt++)
        {
            if (file.TryCreate(out Exception? error) is { } held)
            {
                return held;
            }

            refused = error ?? refused;
            LockLook look = file.Look();
            if (!look.Exists)
            {
                // Let go since it was refused: there to be taken now.
                continue;
            }

            if (look.WrittenUtc is { } written && clock.GetUtcNow().UtcDateTime - written > Stale && file.TryDelete())
            {
                continue;
            }

            wait(TimeSpan.FromMilliseconds(Random.Shared.Next(50, 250)));
        }

        LockLook last = file.Look();
        if (!last.Exists)
        {
            throw new SiteRemoteException($"{display} cannot be written to: {refused?.Message ?? "the lock could not be made"}", refused);
        }

        throw last.WrittenUtc is null
            ? new SiteRemoteException($"another computer is publishing to {display} now, or one lost its connection while it was: the server does not say how old {file.Name} is, so it is never taken to be left behind. Try again in a moment; if this goes on and no computer is publishing, delete {file.Name} there.")
            : new SiteRemoteException($"another computer is publishing to {display} now; try again in a moment");
    }
}
