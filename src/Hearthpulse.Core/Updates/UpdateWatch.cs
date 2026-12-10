using Hearthpulse.Core.Localization;

namespace Hearthpulse.Core.Updates;

/// <summary>What the update loop reports. Every callback runs on a pool thread.</summary>
/// <param name="Available">This copy only tells; once per version, again for a newer one.</param>
/// <param name="Staged">Downloaded and verified; once per version, again for a newer one.</param>
/// <param name="Failed">The check failed (and what <paramref name="Manual"/> would get, when it is null).</param>
/// <param name="Checked">Every finished check, before the others.</param>
/// <param name="Manual">A newer version this copy did not download after all (no checksum, no valid signature, a failed
/// download, blocked after 2 failed installs), with the text saying why; null sends that text to <paramref name="Failed"/>.</param>
public sealed record UpdateCallbacks(
    Action<UpdateInfo> Available,
    Action<UpdateInfo> Staged,
    Action<Func<string>> Failed,
    Action<UpdateCheck> Checked,
    Action<UpdateInfo, Func<string>>? Manual = null);

/// <summary>The "Check now" button's way into the loop.</summary>
public sealed class UpdateTrigger
{
    /// <summary>The shortest time between two checks the player asks for.</summary>
    internal static readonly TimeSpan MinimumGap = TimeSpan.FromSeconds(60);

    private readonly Lock _gate = new();
    private readonly Func<DateTimeOffset> _now;
    private TaskCompletionSource _wake = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _busy;
    private DateTimeOffset? _lastRequest;
    private DateTimeOffset? _blockedUntil;
    private Refusal _refusal;

    public UpdateTrigger()
        : this(() => DateTimeOffset.UtcNow)
    {
    }

    /// <summary>A trigger on a given clock (tests).</summary>
    internal UpdateTrigger(Func<DateTimeOffset> now)
    {
        _now = now;
        RefusalMessage = Describe;
    }

    private enum Refusal
    {
        None,
        Busy,
        TooSoon,
        Limited,
    }

    /// <summary>Why the last <see cref="Request"/> was refused, built on read (follows the language).</summary>
    public Func<string> RefusalMessage { get; }

    /// <summary>The end of GitHub's limit the last check reported; null when there is none.</summary>
    internal DateTimeOffset? BlockedUntil
    {
        get
        {
            lock (_gate)
            {
                return _blockedUntil;
            }
        }
    }

    /// <summary>
    /// Asks for a check now. False (nothing sent) while a check runs, within 60 s of the last request, or before
    /// <see cref="UpdateCheck.RetryAfter"/>; the reason is in <see cref="RefusalMessage"/>.
    /// </summary>
    public bool Request()
    {
        lock (_gate)
        {
            var now = _now();
            if (_busy)
            {
                _refusal = Refusal.Busy;
                return false;
            }

            if (_blockedUntil is { } until && until > now)
            {
                _refusal = Refusal.Limited;
                return false;
            }

            if (_lastRequest is { } last && now - last < MinimumGap)
            {
                _refusal = Refusal.TooSoon;
                return false;
            }

            _refusal = Refusal.None;
            _lastRequest = now;
            _busy = true;
            _wake.TrySetResult();
            return true;
        }
    }

    /// <summary>Waits for <paramref name="wait"/> (infinite allowed) or a <see cref="Request"/>; true when a request woke it.</summary>
    internal async Task<bool> WaitAsync(TimeSpan wait, CancellationToken cancellationToken = default)
    {
        Task wake;
        lock (_gate)
        {
            wake = _wake.Task;
        }

        if (!wake.IsCompleted && wait != TimeSpan.Zero)
        {
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var delay = Task.Delay(wait, cancel.Token);
            await Task.WhenAny(wake, delay).ConfigureAwait(false);
            await cancel.CancelAsync().ConfigureAwait(false);
        }

        lock (_gate)
        {
            if (!_wake.Task.IsCompleted)
            {
                return false;
            }

            _wake = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            return true;
        }
    }

    /// <summary>The loop starts a check (automatic or requested): <see cref="Request"/> is refused until it ends.</summary>
    internal void BeginCheck()
    {
        lock (_gate)
        {
            _busy = true;
        }
    }

    /// <summary>The check ended; <paramref name="retryAfter"/> is GitHub's limit it reported (null clears it).</summary>
    internal void EndCheck(DateTimeOffset? retryAfter)
    {
        lock (_gate)
        {
            _busy = false;
            _blockedUntil = retryAfter;
        }
    }

    private string Describe()
    {
        Refusal refusal;
        DateTimeOffset? until;
        lock (_gate)
        {
            refusal = _refusal;
            until = _blockedUntil;
        }

        return refusal switch
        {
            Refusal.Busy => Loc.T("Core.Update.InProgress"),
            Refusal.TooSoon => Loc.T("Core.Update.TooSoon"),
            Refusal.Limited when until is { } at => UpdateService.TryLaterText(at),
            _ => string.Empty,
        };
    }
}

public static partial class UpdateService
{
    /// <summary>How often the automatic loop asks GitHub.</summary>
    internal static readonly TimeSpan CheckInterval = TimeSpan.FromHours(6);

    /// <summary>The waits after the first, second and third failed round in a row (no network yet at autostart, a
    /// download cut off); after that the normal interval.</summary>
    internal static readonly IReadOnlyList<TimeSpan> RetryWaits = [TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(60)];

    /// <summary>
    /// The update loop both apps run in the background: 20 seconds after it starts, then every six hours, asks GitHub
    /// for a newer release. One this copy must not install itself goes to <paramref name="available"/>, one downloaded
    /// and verified to <paramref name="staged"/>, anything else (an up-to-date answer included) to <paramref name="failed"/>
    /// as the text to show. Kept for hosts not yet on
    /// <see cref="WatchAsync(HttpClient, bool, bool, UpdateCallbacks, UpdateTrigger)"/>; the loop no longer ends after
    /// the first release it finds.
    /// </summary>
    public static Task WatchAsync(HttpClient http, bool notifyOnly, Action<UpdateInfo> available, Action<UpdateInfo> staged, Action<Func<string>> failed) =>
        WatchAsync(http, notifyOnly, () => true, LegacyCallbacks(available, staged, failed), new UpdateTrigger());

    /// <summary>
    /// The update loop: checks 20 seconds after it starts, then every six hours (never before GitHub's limit ends); a
    /// failed round is tried again after 5, 15 and 60 minutes. A new version is downloaded and reported to
    /// <see cref="UpdateCallbacks.Staged"/> when <paramref name="autoInstall"/> says so at that moment or the round was
    /// asked for with <see cref="UpdateTrigger.Request"/>; otherwise it goes to <see cref="UpdateCallbacks.Available"/>.
    /// The loop never ends: a newer release replaces a staged one (its file is deleted only once the new one is in
    /// place), and a version already reported is not reported again.
    /// </summary>
    /// <param name="autoInstall">AutoUpdate, read before each automatic round, so switching it needs no restart.</param>
    /// <param name="cancellationToken">Stops the loop: a wait, check or download in progress ends, and no callback follows.</param>
    public static Task WatchAsync(HttpClient http, bool notifyOnly, Func<bool> autoInstall, UpdateCallbacks callbacks, UpdateTrigger trigger,
        CancellationToken cancellationToken = default) =>
        WatchAsync(http, notifyOnly, autoInstall, callbacks, trigger, new WatchOptions(
            TimeSpan.FromSeconds(20), CheckInterval, DetectTarget(), AppContext.BaseDirectory, File.Exists, UpdateContext.Default()), cancellationToken);

    /// <summary>
    /// The old overload's test entry: first wait, target and folder passed in. It trusts no key, so the delta and
    /// download tests do not depend on the key this build carries (the signature has its own tests).
    /// </summary>
    internal static Task WatchAsync(HttpClient http, bool notifyOnly, Action<UpdateInfo> available, Action<UpdateInfo> staged, Action<Func<string>> failed,
        TimeSpan firstWait, UpdateTarget target, string appDirectory, Func<string, bool> exists) =>
        WatchAsync(http, notifyOnly, () => true, LegacyCallbacks(available, staged, failed), new UpdateTrigger(),
            new WatchOptions(firstWait, CheckInterval, target, appDirectory, exists, UpdateContext.Default() with { Keys = [] }));

    /// <summary>The loop with its waits, copy and state passed in (tests run it with intervals in milliseconds and stop it).</summary>
    internal static async Task WatchAsync(HttpClient http, bool notifyOnly, Func<bool> autoInstall, UpdateCallbacks callbacks, UpdateTrigger trigger, WatchOptions options,
        CancellationToken cancellationToken = default)
    {
        var round = new WatchRound(http, notifyOnly, callbacks, options);
        var wait = options.FirstWait;
        var cleaned = false;
        var failures = 0;
        while (true)
        {
            var requested = await trigger.WaitAsync(wait, cancellationToken).ConfigureAwait(false);
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            var now = options.Context.Now();
            if (!requested && trigger.BlockedUntil is { } until && until > now)
            {
                // An automatic round never asks before GitHub's limit ends.
                wait = Capped(until - now);
                continue;
            }

            trigger.BeginCheck();
            DateTimeOffset? retryAfter = null;
            var failed = true;
            try
            {
                if (!cleaned && options.Target == UpdateTarget.WindowsInstalled)
                {
                    cleaned = true;
                    CleanUpDelta(options.AppDirectory);
                }

                retryAfter = (await round.RunAsync(requested || autoInstall(), cancellationToken).ConfigureAwait(false)).RetryAfter;
                failed = round.Failed;
            }
            catch (Exception ex)
            {
                // Stopped while checking or downloading: whatever the cancelled step threw is not a failure.
                if (!cancellationToken.IsCancellationRequested)
                {
                    Diag.Error("Update check failed", ex);
                    // The round still ends in a result: "Check now" waits for one, and the loop goes on.
                    round.Fail(ex.Message);
                }
            }
            finally
            {
                trigger.EndCheck(retryAfter);
            }

            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            failures = failed ? failures + 1 : 0;
            var next = NextWait(failures, options);
            var untilLimit = retryAfter is { } end ? end - options.Context.Now() : TimeSpan.Zero;
            wait = Capped(untilLimit > next ? untilLimit : next);
        }
    }

    /// <summary>The leftovers of an earlier delta install; a folder that cannot be cleaned is logged, not fatal.</summary>
    private static void CleanUpDelta(string appDirectory)
    {
        try
        {
            DeltaUpdate.CleanUp(appDirectory, CurrentVersion);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Diag.Error("Update: the earlier delta install could not be cleaned up", ex);
        }
    }

    /// <summary>The longest wait between automatic checks, whatever a reply said (Task.Delay takes at most ~49 days).</summary>
    internal static readonly TimeSpan LongestWait = TimeSpan.FromDays(1);

    private static TimeSpan Capped(TimeSpan wait) => wait > LongestWait ? LongestWait : wait;

    /// <summary>The wait after <paramref name="failures"/> failed rounds in a row: a retry wait, never longer than the interval.</summary>
    private static TimeSpan NextWait(int failures, WatchOptions options)
    {
        var retries = options.Retries ?? RetryWaits;
        if (failures == 0 || failures > retries.Count)
        {
            return options.Interval;
        }

        var retry = retries[failures - 1];
        return retry < options.Interval ? retry : options.Interval;
    }

    /// <summary>
    /// The old callbacks on the new ones: an up-to-date answer and a failed check went to <paramref name="failed"/>
    /// (the hosts show its text in Settings → About), as before.
    /// </summary>
    private static UpdateCallbacks LegacyCallbacks(Action<UpdateInfo> available, Action<UpdateInfo> staged, Action<Func<string>> failed) =>
        new(available, staged, failed, check =>
        {
            if (check.Outcome == UpdateCheckOutcome.UpToDate)
            {
                failed(check.Text);
            }
        });

    /// <summary>The loop's waits, this copy's target and folder, and the updater's state.</summary>
    /// <param name="Retries">The waits after failed rounds in a row; null is <see cref="RetryWaits"/>.</param>
    internal sealed record WatchOptions(TimeSpan FirstWait, TimeSpan Interval, UpdateTarget Target, string AppDirectory,
        Func<string, bool> Exists, UpdateContext Context, IReadOnlyList<TimeSpan>? Retries = null);

    /// <summary>One check and what follows it, remembering what was already reported so a version is reported once.</summary>
    private sealed class WatchRound(HttpClient http, bool notifyOnly, UpdateCallbacks callbacks, WatchOptions options)
    {
        private string? _available;
        private string? _staged;
        private bool _checked;

        /// <summary>The last round failed in a way worth another try soon: no answer, a failed download or signature fetch.</summary>
        public bool Failed { get; private set; }

        /// <summary>The round threw: before its check is reported, a failed check; after, a failure. A callback that
        /// throws here is logged, so the loop still goes on.</summary>
        public void Fail(string reason)
        {
            try
            {
                Func<string> text = () => Loc.F("Core.Update.Failed", reason);
                if (_checked)
                {
                    callbacks.Failed(text);
                }
                else
                {
                    callbacks.Checked(UpdateCheck.Of(UpdateCheckOutcome.Failed, null, text));
                    callbacks.Failed(text);
                }
            }
            catch (Exception ex)
            {
                Diag.Error("Update: reporting a failed check failed", ex);
            }
        }

        /// <summary>One round; <paramref name="install"/> false only tells about a new version. Once
        /// <paramref name="cancellationToken"/> is cancelled no callback runs any more.</summary>
        public async Task<UpdateCheck> RunAsync(bool install, CancellationToken cancellationToken)
        {
            _checked = false;
            Failed = false;
            // A delta that could not put its old files back left a folder of two versions: the full setup of the
            // newest release repairs it, even when that is the version this copy reports.
            var repair = options.Target == UpdateTarget.WindowsInstalled && DeltaUpdate.IsBroken(options.AppDirectory);
            var check = await CheckForUpdateAsync(http, options.Target, options.Context, cancellationToken, repair).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            var info = repair && check.Update is { } broken ? broken with { Delta = null } : check.Update;
            _checked = true;
            callbacks.Checked(check);
            if (info is null)
            {
                if (check.Outcome == UpdateCheckOutcome.Failed)
                {
                    Failed = true;
                    callbacks.Failed(check.Text);
                }

                return check;
            }

            if (notifyOnly || !install || !InstallsItself(options.Target, options.AppDirectory, options.Exists))
            {
                // Switched off after this version was downloaded: it still installs at exit, nothing to tell.
                if (_staged != info.Version && _available != info.Version)
                {
                    _available = info.Version;
                    callbacks.Available(info);
                }

                return check;
            }

            if (_staged == info.Version)
            {
                return check;
            }

            await StageAsync(info, check.Text, cancellationToken).ConfigureAwait(false);
            return check;
        }

        private async Task StageAsync(UpdateInfo info, Func<string> checkText, CancellationToken cancellationToken)
        {
            if (InstallState.FailedAttempts(options.Context.StateDirectory, info.Version) >= InstallState.MaxAttempts)
            {
                Diag.Info($"Update {info.Version} failed to install {InstallState.MaxAttempts} times; it is left to a manual install.");
                Manual(info, () => Loc.F("Core.Update.InstallFailedManual", info.Version));
                return;
            }

            if (info.Sha256 is null)
            {
                Diag.Info(checkText());
                TryDelete(StagedPath(info));
                Manual(info, checkText);
                return;
            }

            var (verified, unreachable) = await UpdateSignature.CheckAsync(http, info, options.Context.Keys, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (unreachable)
            {
                Failed = true;
                Manual(info, () => Loc.F("Core.Update.SignatureUnreachable", info.Version));
                return;
            }

            if (verified is null)
            {
                Manual(info, () => Loc.F("Core.Update.Unsigned", info.Version));
                return;
            }

            // The delta first (a few MB); when it does not fit this copy or fails, the full setup as before.
            if (verified.Delta is not null && options.Target == UpdateTarget.WindowsInstalled
                && await DeltaUpdate.PrepareAsync(http, verified, options.AppDirectory, CurrentVersion, cancellationToken).ConfigureAwait(false))
            {
                DeleteOldDownloads(StagedPath(verified));
                Stage(verified);
                return;
            }

            cancellationToken.ThrowIfCancellationRequested();
            var downloaded = await DownloadAsync(http, verified, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (downloaded is not null)
            {
                Stage(verified);
                return;
            }

            Failed = true;
            Manual(info, () => Loc.F("Host.Update.DownloadFailed", info.Version));
        }

        private void Manual(UpdateInfo info, Func<string> text)
        {
            if (callbacks.Manual is { } manual)
            {
                manual(info, text);
            }
            else
            {
                callbacks.Failed(text);
            }
        }

        private void Stage(UpdateInfo info)
        {
            _staged = info.Version;
            callbacks.Staged(info);
        }
    }
}
