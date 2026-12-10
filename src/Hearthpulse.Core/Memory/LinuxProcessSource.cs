using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace Hearthpulse.Core.Memory;

/// <summary>
/// The game on Linux: the Windows client under Wine (Lutris, Bottles, a plain prefix), so the same Mono runtime and the
/// same reads as on Windows. Bytes come through <c>process_vm_readv</c>, the runtime's load address from
/// <c>/proc/&lt;pid&gt;/maps</c>. Read-only, like the Windows handle: nothing is written and the game is never stopped.
/// <para>
/// The kernel lets one process read another only under the ptrace rules. With Yama's <c>ptrace_scope</c> 1 (Ubuntu,
/// Debian, Arch) that is a parent reading its child, so a game started from its launcher is refused:
/// <see cref="Open"/> then reports it as denied, for the player to be told why.
/// </para>
/// </summary>
internal sealed class LinuxProcessSource : IMemorySource
{
    private const int NoPermission = 1; // EPERM

    private readonly int _processId;
    private readonly string _startTime;
    private readonly Dictionary<string, ulong> _modules = new(StringComparer.OrdinalIgnoreCase);

    private LinuxProcessSource(int processId, string startTime) => (_processId, _startTime) = (processId, startTime);

    /// <summary>
    /// The game's memory, or null with <paramref name="denied"/> set when Yama refuses the read (ptrace_scope 1-3)
    /// rather than the process being gone or another user's: only then does lowering ptrace_scope help.
    /// </summary>
    public static LinuxProcessSource? Open(int processId, out bool denied)
    {
        denied = false;
        if (StartTime(processId) is not { } start)
        {
            return null;
        }

        var source = new LinuxProcessSource(processId, start);
        var probe = source.Mappings().FirstOrDefault(m => m.Readable).Start;
        if (probe == 0)
        {
            return null;
        }

        // The maps file is open to the same user under every ptrace_scope; reading the memory is what Yama refuses.
        Span<byte> one = stackalloc byte[1];
        if (!source.Read(probe, one, out var error) && error == NoPermission && PtraceScope() is >= 1 and <= 3)
        {
            denied = true;
            return null;
        }

        return source;
    }

    /// <summary>
    /// Yama's ptrace_scope: 0 classic rules, 1 only a process's ancestors, 2 only with CAP_SYS_PTRACE, 3 no reads at all
    /// until a reboot with another setting; null without Yama.
    /// </summary>
    public static int? PtraceScope()
    {
        try
        {
            return int.TryParse(File.ReadAllText("/proc/sys/kernel/yama/ptrace_scope").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var scope) ? scope : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The same process (its start time, so a reused id does not count) and not a zombie.</summary>
    public bool HasExited => StartTime(_processId) != _startTime;

    public bool TryRead(ulong address, Span<byte> buffer) => Read(address, buffer, out _);

    /// <summary>
    /// Wine maps a DLL's headers from its file, so the lowest mapping of that file is the load address. A loader that
    /// copies the image into anonymous memory leaves no file name: then the module is found by the name in its export
    /// directory, as Windows' loader would report it.
    /// </summary>
    public ulong FindModuleBase(string moduleName)
    {
        if (_modules.TryGetValue(moduleName, out var cached))
        {
            return cached;
        }

        var mappings = Mappings().ToList();
        var byFile = mappings
            .Where(m => m.Offset == 0 && string.Equals(FileName(m.Path), moduleName, StringComparison.OrdinalIgnoreCase) && IsImage(m.Start))
            .Select(m => m.Start)
            .DefaultIfEmpty()
            .Min();
        var found = byFile != 0 ? byFile : mappings.Where(m => m.Readable && m.Offset == 0).Select(m => m.Start).FirstOrDefault(start => ExportName(start) is { } name && string.Equals(name, moduleName, StringComparison.OrdinalIgnoreCase));
        if (found != 0)
        {
            _modules[moduleName] = found;
        }

        return found;
    }

    private unsafe bool Read(ulong address, Span<byte> buffer, out int error)
    {
        error = 0;
        if (buffer.IsEmpty)
        {
            return true;
        }

        fixed (byte* ptr = buffer)
        {
            var local = new IoVec { Base = (nint)ptr, Length = (nuint)buffer.Length };
            var remote = new IoVec { Base = (nint)address, Length = (nuint)buffer.Length };
            var read = process_vm_readv(_processId, &local, 1, &remote, 1, 0);
            if (read < 0)
            {
                error = Marshal.GetLastPInvokeError();
                return false;
            }

            return read == buffer.Length;
        }
    }

    private bool IsImage(ulong start)
    {
        Span<byte> mz = stackalloc byte[2];
        return Read(start, mz, out _) && mz[0] == (byte)'M' && mz[1] == (byte)'Z';
    }

    /// <summary>The DLL name a PE image at <paramref name="start"/> gives itself, or null when it is none.</summary>
    private string? ExportName(ulong start)
    {
        if (!IsImage(start))
        {
            return null;
        }

        var peHeader = start + ReadUInt32(start + 0x3C);
        if (ReadUInt32(peHeader) != 0x00004550)
        {
            return null;
        }

        // PE32+ optional header at +0x18, export data directory at +0x70 in it; the name's RVA at +0x0C of the directory.
        var exportRva = ReadUInt32(peHeader + 0x18 + 0x70);
        var nameRva = exportRva == 0 ? 0 : ReadUInt32(start + exportRva + 0x0C);
        if (nameRva == 0)
        {
            return null;
        }

        Span<byte> name = stackalloc byte[64];
        if (!Read(start + nameRva, name, out _))
        {
            return null;
        }

        var end = name.IndexOf((byte)0);
        return end <= 0 ? null : Encoding.ASCII.GetString(name[..end]);
    }

    private uint ReadUInt32(ulong address)
    {
        Span<byte> b = stackalloc byte[4];
        return Read(address, b, out _) ? BinaryPrimitives.ReadUInt32LittleEndian(b) : 0;
    }

    private IEnumerable<Mapping> Mappings()
    {
        string[] lines;
        try
        {
            lines = File.ReadAllLines($"/proc/{_processId}/maps");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            yield break;
        }

        foreach (var line in lines)
        {
            if (ParseMapping(line) is { } mapping)
            {
                yield return mapping;
            }
        }
    }

    /// <summary>One line of /proc/&lt;pid&gt;/maps: "start-end perms offset dev inode [path]"; the path may hold spaces.</summary>
    internal static Mapping? ParseMapping(string line)
    {
        var fields = new string[5];
        var at = 0;
        for (var i = 0; i < fields.Length; i++)
        {
            while (at < line.Length && line[at] == ' ') at++;
            var end = line.IndexOf(' ', at);
            if (end < 0)
            {
                end = line.Length;
            }

            fields[i] = line[at..end];
            at = end;
        }

        var range = fields[0].Split('-');
        if (range.Length != 2
            || !ulong.TryParse(range[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var start)
            || !ulong.TryParse(fields[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var offset)
            || fields[1].Length == 0)
        {
            return null;
        }

        return new Mapping(start, fields[1][0] == 'r', offset, at < line.Length ? line[at..].Trim() : string.Empty);
    }

    private static string FileName(string path) => path[(path.LastIndexOf('/') + 1)..];

    /// <summary>
    /// The process's start time from /proc/&lt;pid&gt;/stat (field 22, after the name in parentheses), or null when the
    /// process is gone or a zombie.
    /// </summary>
    private static string? StartTime(int processId)
    {
        string stat;
        try
        {
            stat = File.ReadAllText($"/proc/{processId}/stat");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        var fields = stat[(stat.LastIndexOf(')') + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // fields[0] is the state (field 3); field 22 is fields[19].
        return fields.Length < 20 || fields[0] is "Z" or "X" ? null : fields[19];
    }

    internal readonly record struct Mapping(ulong Start, bool Readable, ulong Offset, string Path);

    [StructLayout(LayoutKind.Sequential)]
    private struct IoVec
    {
        public nint Base;
        public nuint Length;
    }

    [DllImport("libc", SetLastError = true)]
    private static extern unsafe nint process_vm_readv(int pid, IoVec* localIov, nuint localCount, IoVec* remoteIov, nuint remoteCount, nuint flags);
}
