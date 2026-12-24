using Gumption.Sharing;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// Taking a shared site's lock (D8), the same for a folder, SFTP and FTP: against a stand-in
/// lock file that lets go, refuses a delete or keeps its age to itself at the moment a test
/// says, which a real server cannot be made to do on cue.
/// </summary>
public sealed class SiteLockTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ALockLetGoAsItIsLookedAtIsTakenAndNotBroken()
    {
        var file = new StandIn { Held = true, Written = Now.UtcDateTime.AddMinutes(-1) };
        file.Refused = () => file.Held = false;

        Assert.Equal("taken", Take(file, out List<TimeSpan> waits));
        Assert.Equal(["create", "look", "create"], file.Calls);
        Assert.Empty(waits);
    }

    [Fact]
    public void ALockLeftFiveMinutesIsBrokenAndTaken()
    {
        var file = new StandIn { Held = true, Written = Now.UtcDateTime.AddMinutes(-5).AddSeconds(-1) };

        Assert.Equal("taken", Take(file, out List<TimeSpan> waits));
        Assert.Equal(["create", "look", "delete", "create"], file.Calls);
        Assert.Empty(waits);
    }

    [Fact]
    public void ALockHeldAWhileIsWaitedForAndNotBroken()
    {
        var file = new StandIn { Held = true, Written = Now.UtcDateTime.AddMinutes(-4) };
        file.Waited = count => file.Held = count < 3;

        Assert.Equal("taken", Take(file, out List<TimeSpan> waits));
        Assert.Equal(3, waits.Count);
        Assert.DoesNotContain("delete", file.Calls);
        Assert.All(waits, w => Assert.InRange(w.TotalMilliseconds, 50, 250));
    }

    [Fact]
    public void ALockLeftBehindThatCannotBeDeletedYetIsWaitedOut()
    {
        // A folder's lock being let go while a virus scanner has it open: Windows refuses to
        // delete a file already being deleted, and it goes when the scanner closes it.
        var file = new StandIn { Held = true, Written = Now.UtcDateTime.AddHours(-1), DeletesRefused = 2 };

        Assert.Equal("taken", Take(file, out List<TimeSpan> waits));
        Assert.Equal(2, waits.Count);
        Assert.Equal(3, file.Calls.Count(c => c == "delete"));
    }

    [Fact]
    public void ALockWhoseAgeTheSiteDoesNotSayIsNeverBroken()
    {
        // An FTP server without MDTM: a lock it cannot date might be held now, and broken, two
        // publishes could both succeed.
        var file = new StandIn { Held = true, Written = null };

        SiteRemoteException refused = Assert.Throws<SiteRemoteException>(() => Take(file, out List<TimeSpan> waits));
        Assert.DoesNotContain("delete", file.Calls);
        Assert.Equal(
            "another computer is publishing to the site now, or one lost its connection while it was: the server does not say how old current.json.lock is, so it is never taken to be left behind. Try again in a moment; if this goes on and no computer is publishing, delete current.json.lock there.",
            refused.Message);
    }

    [Fact]
    public void ALockHeldThroughoutSaysAnotherComputerIsPublishing()
    {
        var file = new StandIn { Held = true, Written = Now.UtcDateTime };

        SiteRemoteException refused = Assert.Throws<SiteRemoteException>(() => Take(file, out List<TimeSpan> waits));
        Assert.Equal("another computer is publishing to the site now; try again in a moment", refused.Message);
        Assert.Equal(SiteLock.Attempts, file.Calls.Count(c => c == "create"));
    }

    [Fact]
    public void ASiteThatRefusesTheLockSaysWhy()
    {
        var file = new StandIn { Refusal = new UnauthorizedAccessException("Access to the path is denied.") };

        SiteRemoteException refused = Assert.Throws<SiteRemoteException>(() => Take(file, out List<TimeSpan> waits));
        Assert.Equal("the site cannot be written to: Access to the path is denied.", refused.Message);
        Assert.IsType<UnauthorizedAccessException>(refused.InnerException);
    }

    [Fact]
    public async Task PublishersTakingTurnsNeverHoldItTogether()
    {
        var shared = new Shared();
        int holding = 0;
        int most = 0;
        int done = 0;
        // Each on a thread of its own: a publisher sleeps while it waits, and eight asleep on
        // the thread pool starve the tests running beside this one (a 1 s idle timer missed).
        Task[] publishers = [.. Enumerable.Range(0, 8).Select(_ => Task.Factory.StartNew(() =>
        {
            for (int round = 0; round < 5; round++)
            {
                string held = SiteLock.Take(new SharedLock(shared), "the site");
                int now = Interlocked.Increment(ref holding);
                InterlockedMax(ref most, now);
                Thread.Sleep(1);
                Interlocked.Decrement(ref holding);
                shared.Release(held);
                Interlocked.Increment(ref done);
            }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default))];
        await Task.WhenAll(publishers);

        Assert.Equal(40, done);
        Assert.Equal(1, most);
    }

    private static string Take(StandIn file, out List<TimeSpan> waits)
    {
        var waited = new List<TimeSpan>();
        waits = waited;
        return SiteLock.Take(file, "the site", new FixedClock(Now), w =>
        {
            waited.Add(w);
            file.Waited?.Invoke(waited.Count);
        });
    }

    private static void InterlockedMax(ref int most, int value)
    {
        int seen;
        while (value > (seen = Volatile.Read(ref most)) && Interlocked.CompareExchange(ref most, value, seen) != seen)
        {
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    /// <summary>A lock file that does what the test says, and notes each call.</summary>
    private sealed class StandIn : ILockFile<string>
    {
        public bool Held { get; set; }

        public DateTime? Written { get; set; }

        /// <summary>What a create is refused with when no lock is there, such as a share that cannot be written.</summary>
        public Exception? Refusal { get; set; }

        /// <summary>How many deletes are refused before one is let through.</summary>
        public int DeletesRefused { get; set; }

        /// <summary>Done after a create is refused, before the lock is looked at.</summary>
        public Action? Refused { get; set; }

        /// <summary>Done after each wait, given how many there have been.</summary>
        public Action<int>? Waited { get; set; }

        public List<string> Calls { get; } = [];

        public string Name => "current.json.lock";

        public string? TryCreate(out Exception? refused)
        {
            Calls.Add("create");
            refused = Held ? null : Refusal;
            if (!Held && Refusal is null)
            {
                Held = true;
                return "taken";
            }

            Refused?.Invoke();
            return null;
        }

        public LockLook Look()
        {
            Calls.Add("look");
            return Held ? new LockLook(true, Written) : LockLook.Gone;
        }

        public bool TryDelete()
        {
            Calls.Add("delete");
            if (DeletesRefused-- > 0)
            {
                return false;
            }

            Held = false;
            return true;
        }
    }

    /// <summary>One lock file several publishers share, created only if absent, as SFTP and a folder do.</summary>
    private sealed class Shared
    {
        private readonly Lock _gate = new();
        private string? _holder;

        public string? Create()
        {
            lock (_gate)
            {
                if (_holder is not null)
                {
                    return null;
                }

                _holder = Guid.NewGuid().ToString("N");
                return _holder;
            }
        }

        public bool Exists()
        {
            lock (_gate)
            {
                return _holder is not null;
            }
        }

        public void Release(string held)
        {
            lock (_gate)
            {
                Assert.Equal(_holder, held);
                _holder = null;
            }
        }
    }

    private sealed class SharedLock(Shared shared) : ILockFile<string>
    {
        public string Name => "current.json.lock";

        public string? TryCreate(out Exception? refused)
        {
            refused = null;
            return shared.Create();
        }

        public LockLook Look() => shared.Exists() ? new LockLook(true, DateTime.UtcNow) : LockLook.Gone;

        public bool TryDelete() => false;
    }
}
