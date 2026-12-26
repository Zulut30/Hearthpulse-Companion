using System.Text.Json;

namespace Hearthpulse.Core.Cards;

/// <summary>
/// When hsbg.cards may be asked again after it could not be used: an hour after the first failure, then twice as long each
/// time, at most a day. Kept in the cache folder, since the supplement is asked for once per start.
/// </summary>
/// <param name="Failures">Failed downloads in a row; 0 when the last one worked.</param>
/// <param name="Until">No request before this (UTC).</param>
internal sealed record BgCardRetry(int Failures, DateTime Until)
{
    internal static readonly TimeSpan First = TimeSpan.FromHours(1);
    internal static readonly TimeSpan Longest = TimeSpan.FromDays(1);

    private static readonly BgCardRetry None = new(0, DateTime.MinValue);

    private static string FilePath => Path.Combine(AppPaths.Cache, "bgcards.hsbg.retry.json");

    /// <summary>The pause under way. A date past the longest pause (the clock was moved) does not hold.</summary>
    public static BgCardRetry Read(DateTime now)
    {
        try
        {
            if (!File.Exists(FilePath) || JsonSerializer.Deserialize<BgCardRetry>(File.ReadAllBytes(FilePath)) is not { Failures: > 0 } kept)
            {
                return None;
            }

            return kept.Until - now > Longest ? kept with { Until = now } : kept;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return None;
        }
    }

    public static async Task<BgCardRetry> PostponeAsync(BgCardRetry before, DateTime now, CancellationToken cancellationToken)
    {
        var failures = Math.Min(before.Failures, 30) + 1;
        var pause = TimeSpan.FromTicks(Math.Min(Longest.Ticks, First.Ticks << Math.Min(failures - 1, 10)));
        var next = new BgCardRetry(failures, now + pause);
        try
        {
            Directory.CreateDirectory(AppPaths.Cache);
            await File.WriteAllBytesAsync(FilePath, JsonSerializer.SerializeToUtf8Bytes(next), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not kept: the next start asks again.
            Diag.Debug($"BG card supplement: the retry time is not saved ({ex.GetType().Name})");
        }

        return next;
    }

    public static BgCardRetry Clear()
    {
        try
        {
            File.Delete(FilePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Diag.Debug($"BG card supplement: the retry time is not removed ({ex.GetType().Name})");
        }

        return None;
    }
}
