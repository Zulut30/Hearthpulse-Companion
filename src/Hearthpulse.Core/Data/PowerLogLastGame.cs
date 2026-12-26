using System.Globalization;
using System.Text;
using Logix.Logs;

namespace Hearthpulse.Core.Data;

/// <summary>
/// The last game of a Power log, looked for from its end as <see cref="LogTail"/> looks for the place to join it
/// (<see cref="TailStart.LastGame"/>), without building the game.
/// </summary>
internal static class PowerLogLastGame
{
    private const string Created = "GameState.DebugPrintPower() - CREATE_GAME";
    private const string Over = "GameState.DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag=STATE value=COMPLETE";
    private const int ChunkSize = 1024 * 1024;

    // "D 18:16:55.6237235 " before the marker.
    private const int StampLength = 19;

    private static readonly byte[] CreatedBytes = Encoding.ASCII.GetBytes(Created);
    private static readonly byte[] OverBytes = Encoding.ASCII.GetBytes(Over);

    /// <summary>The line that ends a game: nothing after it belongs to the game's course.</summary>
    public static bool IsEnd(string line) => line.Contains(Over, StringComparison.Ordinal);

    /// <summary>
    /// The time of day the log's last game was created at, when the log also has its end; null when it is still being
    /// played (or was left), or when there is no game or the log cannot be read.
    /// </summary>
    public static TimeSpan? FinishedStart(string powerLogPath)
    {
        try
        {
            using var stream = new FileStream(powerLogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 0);
            var length = stream.Length;
            var buffer = new byte[ChunkSize + OverBytes.Length + StampLength];
            var over = false;
            for (var position = length; position > 0; position = Math.Max(0, position - ChunkSize))
            {
                var start = Math.Max(0, position - ChunkSize);
                // Past the block's end by a marker and a stamp, so one split by the boundary is seen whole in a block.
                var chunk = buffer.AsSpan(0, (int)Math.Min(position - start + OverBytes.Length + StampLength, length - start));
                stream.Position = start;
                stream.ReadExactly(chunk);

                var created = chunk.LastIndexOf(CreatedBytes);
                over = over || chunk[Math.Max(0, created)..].IndexOf(OverBytes) >= 0;
                if (created >= StampLength)
                {
                    return over ? Stamp(chunk.Slice(created - StampLength, StampLength)) : null;
                }

                if (created >= 0)
                {
                    // The stamp lies in the block before.
                    if (start == 0)
                    {
                        return null;
                    }

                    var stamp = new byte[StampLength];
                    stream.Position = start + created - StampLength;
                    stream.ReadExactly(stamp);
                    return over ? Stamp(stamp) : null;
                }
            }

            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static TimeSpan? Stamp(ReadOnlySpan<byte> text) =>
        text[1] == (byte)' ' && TimeSpan.TryParseExact(Encoding.ASCII.GetString(text[2..^1]), @"hh\:mm\:ss\.fffffff", CultureInfo.InvariantCulture, out var time)
            ? time
            : null;
}
