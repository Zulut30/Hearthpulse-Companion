using Hearthpulse.Core.Pool.Own;

namespace Hearthpulse.Core.Tracking;

/// <summary>
/// Hearthpulse's own mulligan numbers on the guide that is out (<see cref="GuideArchetype.Own"/>): loaded once the guide
/// names its archetype, asked again every <see cref="PairsRefresh"/> as the pairs are, dropped at once when the slice or
/// the pool's address changes or the pool no longer publishes them.
/// </summary>
public sealed partial class MulliganGuideSource
{
    /// <summary>What <see cref="GuideArchetype.Own"/> belongs to: the guide's key, the slice and the pool's address; null without a guide.</summary>
    private string? _ownKey;
    private DateTime? _ownFetchedAt;
    private long? _ownRefreshedAt;
    private DateTimeOffset? _ownObservedAt;
    private int _ownRun;
    private Task _ownWork = Task.CompletedTask;

    /// <summary>The reader of Hearthpulse's own numbers; null (tests, renders) leaves every guide without them.</summary>
    public OwnStatsClient? Own { get; init; }

    /// <summary>Completes when every own lookup started so far has finished, applied or discarded (for tests).</summary>
    internal Task OwnWork
    {
        get
        {
            lock (_gate)
            {
                return _ownWork;
            }
        }
    }

    /// <summary>
    /// The pool's slice for a guide: its HSGuru archetype within the class, else the class; the bucket of the rank filter
    /// (<see cref="OwnRank"/>); the coin (<c>first</c>, <c>coin</c>, or <c>any</c> while it is not known); the pool's
    /// newest window.
    /// </summary>
    internal static OwnMulliganQuery OwnQuery(GuideArchetype guide, string format, string playerClass, string rank, bool? goingFirst) =>
        new(format, OwnRank(rank), playerClass.ToUpperInvariant(), guide.HsguruArchetype, goingFirst switch { true => "first", false => "coin", null => "any" });

    /// <summary>The pool's rank bucket of a filter rank (<see cref="MulliganGuide.Ranks"/>): all, diamond 4-1, legend (top legend too).</summary>
    internal static string OwnRank(string rank) => rank switch
    {
        "all" => "all",
        "diamond" => "d4-1",
        _ => "legend",
    };

    /// <summary>
    /// Under the gate: drops the own numbers that belong to another guide, slice or pool, and starts a lookup when they
    /// are due. Nothing is asked before the guide is out (it names the archetype) or without a pool.
    /// </summary>
    private void RefreshOwn(string format, string playerClass, bool? goingFirst)
    {
        if (Own is not { } own)
        {
            return;
        }

        var address = own.Address;
        var query = _result is { } guide && address.Length > 0 ? OwnQuery(guide, format, playerClass, _rank ?? _rankFilter, goingFirst) : null;
        var key = query is null ? null : _key + "|" + query.Archetype + "|" + query.Coin + "|" + address;
        var now = Time.GetUtcNow();
        var clockMovedBack = _ownObservedAt is { } observed && now < observed;
        _ownObservedAt = now;
        if (key != _ownKey || clockMovedBack)
        {
            _ownKey = key;
            _ownRefreshedAt = null;
            _ownFetchedAt = null;
            SetOwn(null);
        }

        // As for the pairs: elapsed time, not a UTC deadline; a backwards wall clock dropped the numbers above.
        var timestamp = Time.GetTimestamp();
        if (key is null || query is null || (_ownRefreshedAt is { } refreshed && Time.GetElapsedTime(refreshed, timestamp) < PairsRefresh))
        {
            return;
        }

        _ownRefreshedAt = timestamp;
        var run = ++_ownRun;
        var work = Task.Run(() => LoadOwnAsync(own, key, run, query));
        _ownWork = Task.WhenAll(_ownWork, work);
    }

    /// <summary>Under the gate: the own numbers on the guide that is out. True when that guide changed.</summary>
    private bool SetOwn(OwnMulliganSlice? found)
    {
        if (_result is { } guide && !ReferenceEquals(guide.Own, found))
        {
            _result = guide with { Own = found };
            return true;
        }

        return false;
    }

    private async Task LoadOwnAsync(OwnStatsClient own, string key, int run, OwnMulliganQuery query)
    {
        try
        {
            var answer = await OwnMulligan.LoadAsync(own, query).ConfigureAwait(false);
            var found = OwnMulligan.SliceOf(answer, query);
            bool changed;
            lock (_gate)
            {
                // The guide, the slice or the pool changed meanwhile, or a later lookup was started: this answer is nobody's.
                // The same copy answering again brings nothing new.
                if (key != _ownKey || run != _ownRun || (found is not null && answer.FetchedAt == _ownFetchedAt))
                {
                    return;
                }

                _ownFetchedAt = found is null ? null : answer.FetchedAt;
                changed = SetOwn(found);
            }

            if (changed)
            {
                Diag.Info($"Mulligan guide: {found?.Cards.Count ?? 0} {query.Format} {query.Class} cards from Hearthpulse statistics ({answer.State})");
                Changed?.Invoke();
            }
        }
        catch (Exception ex)
        {
            Diag.Error("Own mulligan numbers not loaded", ex);
        }
    }
}
