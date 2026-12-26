using Gumption.Configuration;
using Gumption.Sharing;
using Gumption.Station.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Gumption.Station.ViewModels;

/// <summary>One location as the Sharing screen edits it: where, and how to sign in.</summary>
public sealed partial class RemoteFields : ObservableObject
{
    private readonly string? _savedSecret;

    public RemoteFields(RemoteSpec? spec)
    {
        Location = spec?.Location ?? string.Empty;
        User = spec?.User ?? string.Empty;
        KeyFile = spec?.KeyFile ?? string.Empty;
        TrustedKey = spec?.TrustedKey ?? string.Empty;
        Region = spec?.Region ?? string.Empty;
        Endpoint = spec?.Endpoint ?? string.Empty;
        AllowUnencrypted = spec?.AllowUnencrypted ?? false;
        _savedSecret = spec?.Secret;
    }

    public static IReadOnlyList<Choice<bool>> EncryptionChoices { get; } = [new(false, "Encrypted only"), new(true, "Allow unencrypted")];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsS3), nameof(IsSftp), nameof(IsAddress), nameof(MayBeUnencrypted), nameof(Problem), nameof(HasProblem))]
    public partial string Location { get; set; }

    [ObservableProperty]
    public partial string User { get; set; }

    [ObservableProperty]
    public partial string KeyFile { get; set; }

    [ObservableProperty]
    public partial string TrustedKey { get; set; }

    [ObservableProperty]
    public partial string Region { get; set; }

    [ObservableProperty]
    public partial string Endpoint { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Problem), nameof(HasProblem))]
    public partial bool AllowUnencrypted { get; set; }

    /// <summary>The password typed here; empty keeps the one saved.</summary>
    public string Password { get; set; } = string.Empty;

    public string PasswordHint => _savedSecret is null ? "None saved" : "Saved; type to replace it";

    private string Scheme =>
        Uri.TryCreate(Location.Trim(), UriKind.Absolute, out Uri? uri) && !uri.IsFile && !Location.Trim().StartsWith(@"\\", StringComparison.Ordinal)
            ? uri.Scheme.ToLowerInvariant()
            : string.Empty;

    public bool IsS3 => Scheme == "s3";

    public bool IsSftp => Scheme == "sftp";

    /// <summary>An address rather than a folder: it needs signing in, and may need a key trusted.</summary>
    public bool IsAddress => Scheme.Length > 0;

    public bool MayBeUnencrypted => Scheme is "http" or "dav" or "ftp";

    public string? Problem => Location.Trim().Length == 0 ? null : RemoteLocation.Parse(Spec(null)).Problem;

    public bool HasProblem => Problem is not null;

    /// <summary>The location with <paramref name="secret"/> as its stored password.</summary>
    public RemoteSpec Spec(string? secret) => new()
    {
        Location = Location.Trim(),
        User = Blank(User),
        Secret = secret,
        KeyFile = Blank(KeyFile),
        TrustedKey = Blank(TrustedKey),
        Region = Blank(Region),
        Endpoint = Blank(Endpoint),
        AllowUnencrypted = AllowUnencrypted,
    };

    /// <summary>As saved: a password typed here, protected, or else the one already saved.</summary>
    public RemoteSpec ToSaved() => Spec(Password.Length > 0 ? SecretStore.Protect(Password, SecretUse.SharedSite) : _savedSecret);

    /// <summary>The password to try now, in the clear. Throws <see cref="InvalidDataException"/> when the saved one cannot be read.</summary>
    public string? PlainSecret() => Password.Length > 0 ? Password : SecretStore.Unprotect(_savedSecret, SecretUse.SharedSite);

    private static string? Blank(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

/// <summary>
/// Where this computer's setup comes from (D8): its own site, or a shared site it follows,
/// and where it publishes. Behind the settings PIN; opens even when nothing has loaded,
/// since a shared site that cannot be reached is what it is there to fix.
/// </summary>
public sealed partial class SharedSiteViewModel : ObservableObject
{
    private readonly LabelSession _session;
    private RemoteFields? _trustFor;

    public SharedSiteViewModel(LabelSession session)
    {
        _session = session;
        LocalSettings local = LocalSettings.Load(session.LocalSettingsPath, out string? error);
        Follow = local.Shared is not null;
        Read = new RemoteFields(local.Shared?.Read);
        PublishElsewhere = local.Shared?.Publish is not null;
        Publish = new RemoteFields(local.Shared?.Publish);
        Current = Describe(session);
        Status = error ?? string.Empty;
    }

    public IReadOnlyList<Choice<bool>> Modes { get; } = [new(false, "This computer's own setup"), new(true, "Follow a shared setup")];

    public IReadOnlyList<Choice<bool>> PublishChoices { get; } = [new(false, "Where it is read"), new(true, "Somewhere else")];

    public RemoteFields Read { get; }

    public RemoteFields Publish { get; }

    [ObservableProperty]
    public partial bool Follow { get; set; }

    [ObservableProperty]
    public partial bool PublishElsewhere { get; set; }

    [ObservableProperty]
    public partial string Current { get; set; }

    [ObservableProperty]
    public partial string Status { get; set; }

    /// <summary>A server key the last try was refused, to be trusted if it checks out.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPresentedKey))]
    public partial string? PresentedKey { get; set; }

    public bool HasPresentedKey => PresentedKey is not null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(TryCommand), nameof(PublishOwnCommand))]
    public partial bool IsBusy { get; set; }

    public bool Saved { get; private set; }

    /// <summary>A question with two named answers, true for the first. The window supplies the dialog.</summary>
    public Func<string, string, string, bool> Choose { get; set; } = (_, _, _) => false;

    /// <summary>Where this computer gets its designs now, as its saved settings say, and how current its copy is.</summary>
    public static string Describe(LabelSession session)
    {
        LocalSettings local = LocalSettings.Load(session.LocalSettingsPath, out _);
        string named = session.ConfigNamed
            ? $" Gumption was started with --config, so it uses {session.ConfigPath} whatever is set here."
            : string.Empty;
        if (local.Shared is null)
        {
            return $"This computer uses its own setup, in {Path.GetDirectoryName(session.OwnSite().Path)}.{named}";
        }

        var follower = new SiteFollower(session.MachineFolder, local.Shared.Read);
        FollowerState state = follower.State;
        string copy = state.Installed is { } p
            ? $"It prints the designs {p.By} published {p.Published.ToLocalTime():d MMM yyyy HH:mm}"
            : "It has no copy of them yet";
        string checkedAt = state.Checked is { } c ? $", last checked {c.ToLocalTime():d MMM HH:mm}" : string.Empty;
        string problem = state.Problem is { } why ? $" The last check: {why}." : string.Empty;
        return $"This computer follows the shared setup at {follower.Location}. {copy}{checkedAt}.{problem}{named}";
    }

    private bool CanAct() => !IsBusy;

    /// <summary>Reach each location and say what is published there, without saving anything.</summary>
    [RelayCommand(CanExecute = nameof(CanAct))]
    private async Task TryAsync()
    {
        IsBusy = true;
        PresentedKey = null;
        Status = "Trying...";
        try
        {
            string read = await DescribeAsync(Read);
            Status = PublishElsewhere ? $"{read}\nPublishing: {await DescribeAsync(Publish)}" : read;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task<string> DescribeAsync(RemoteFields fields)
    {
        if (fields.Location.Trim().Length == 0)
        {
            return "Set where the setup is first.";
        }

        if (fields.Problem is { } problem)
        {
            return $"{fields.Location}: {problem}.";
        }

        try
        {
            using SiteRemote remote = SiteRemotes.Open(fields.Spec(null), fields.PlainSecret());
            RemoteObject? found = await remote.ReadAsync(SitePointer.FileName, CancellationToken.None);
            string what = found is null
                ? "nothing is published there yet"
                : SitePointer.FromJson(found.Content) is var p ? $"{p.By} published there {p.Published.ToLocalTime():d MMM yyyy HH:mm}" : string.Empty;
            string tooNew = found is not null && SitePointer.FromJson(found.Content).TooNew is { } why ? $", but {why}, so update Gumption here first" : string.Empty;
            string publish = remote.CanWrite ? "this computer may publish there" : "it can be read but not published to";
            return $"{remote.Display} answered: {what}{tooNew}; {publish}.";
        }
        catch (UntrustedKeyException ex)
        {
            PresentedKey = ex.Presented;
            _trustFor = fields;
            return ex.Message;
        }
        catch (Exception ex) when (SiteRemotes.IsUnreachable(ex))
        {
            return ex.Message.Contains(fields.Location.Trim(), StringComparison.OrdinalIgnoreCase) ? ex.Message : $"{fields.Location}: {ex.Message}";
        }
    }

    /// <summary>Trust the key the server presented, once whoever runs it has confirmed it.</summary>
    [RelayCommand]
    private void TrustKey()
    {
        if (_trustFor is { } fields && PresentedKey is { } key)
        {
            fields.TrustedKey = key;
            Status = $"This computer will trust {key} when settings are saved. Try again to connect with it.";
            PresentedKey = null;
        }
    }

    /// <summary>
    /// Publish this computer's own designs to the shared location: how a shared site starts,
    /// or how a site edited by hand is published.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanAct))]
    private async Task PublishOwnAsync()
    {
        RemoteFields target = PublishElsewhere ? Publish : Read;
        if (target.Location.Trim().Length == 0 || target.Problem is not null)
        {
            Status = target.Problem ?? "Set where the setup is first.";
            return;
        }

        ConfigLocation own = _session.OwnSite(make: true);
        if (own.Problem is { } problem)
        {
            Status = $"Not published: {problem}";
            return;
        }

        string folder = Path.GetDirectoryName(own.Path)!;
        IsBusy = true;
        Status = $"Publishing the setup in {folder}...";
        try
        {
            using SiteRemote remote = SiteRemotes.Open(target.Spec(null), target.PlainSecret());
            Task<PublishResult> PublishAsync(bool replaceTheirs, bool leaveOldBehind = false) =>
                SitePublisher.PublishAsync(remote, folder, null, null, replaceTheirs, leaveOldBehind, Environment.MachineName, DateTimeOffset.UtcNow);

            PublishResult result = await PublishAsync(replaceTheirs: false);
            if (result.Outcome == PublishOutcome.Conflict && result.Theirs is { } theirs
                && Choose($"{theirs.By} already published a setup there, at {theirs.Published.ToLocalTime():d MMM yyyy HH:mm}. Replace it, at every station that follows it, with the setup in {folder}?", "Replace it", "Keep it"))
            {
                result = await PublishAsync(replaceTheirs: true);
                if (result.Outcome == PublishOutcome.LeavesOldBehind && Choose($"{result.Message}\n\nPublish it now?", "Publish now", "Not yet"))
                {
                    result = await PublishAsync(replaceTheirs: true, leaveOldBehind: true);
                }
            }

            Status = result.Outcome is PublishOutcome.Conflict or PublishOutcome.LeavesOldBehind ? "Kept what is there; nothing was published." : result.Message;
        }
        catch (UntrustedKeyException ex)
        {
            PresentedKey = ex.Presented;
            _trustFor = target;
            Status = ex.Message;
        }
        catch (Exception ex) when (SiteRemotes.IsUnreachable(ex))
        {
            Status = $"Not published: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Save to this machine's settings, and load the station again with them.</summary>
    [RelayCommand]
    private void Save()
    {
        if (Follow)
        {
            foreach (RemoteFields fields in PublishElsewhere ? new[] { Read, Publish } : [Read])
            {
                if (fields.Location.Trim().Length == 0 || fields.Problem is not null)
                {
                    Status = $"Not saved: {fields.Problem ?? "set where the setup is"}.";
                    return;
                }
            }
        }

        try
        {
            LocalSettings local = LocalSettings.Load(_session.LocalSettingsPath, out _);
            local.Shared = Follow
                ? new SharedSiteSettings { Read = Read.ToSaved(), Publish = PublishElsewhere ? Publish.ToSaved() : null }
                : null;
            _session.SaveLocal(local);
            Saved = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            Status = $"Not saved: {ex.Message}";
        }
    }
}
