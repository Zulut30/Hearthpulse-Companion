using System.Runtime.InteropServices;
using Hearthpulse.Core.Memory;

namespace Hearthpulse.Tests;

/// <summary>
/// The game's memory on Linux (the Windows client under Wine): /proc/&lt;pid&gt;/maps lines as Wine leaves them, and the
/// reads themselves through process_vm_readv, tried on this test process (reading oneself is allowed under every
/// ptrace_scope, so CI's Linux runner checks the call without a game).
/// </summary>
public sealed class LinuxProcessSourceTests
{
    [Fact]
    public void A_maps_line_keeps_a_wine_path_with_spaces()
    {
        var mapping = LinuxProcessSource.ParseMapping(
            "7f3a10000000-7f3a10001000 r--p 00000000 103:02 5245019                   /home/player/Games/battlenet/drive_c/Program Files (x86)/Hearthstone/MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll");

        Assert.NotNull(mapping);
        Assert.Equal(0x7f3a10000000UL, mapping.Value.Start);
        Assert.True(mapping.Value.Readable);
        Assert.Equal(0UL, mapping.Value.Offset);
        Assert.Equal("/home/player/Games/battlenet/drive_c/Program Files (x86)/Hearthstone/MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll", mapping.Value.Path);
    }

    [Fact]
    public void An_anonymous_or_broken_maps_line_is_read_as_such()
    {
        var anonymous = LinuxProcessSource.ParseMapping("7f3a10002000-7f3a10003000 ---p 00001000 00:00 0 ");
        Assert.NotNull(anonymous);
        Assert.False(anonymous.Value.Readable);
        Assert.Equal(0x1000UL, anonymous.Value.Offset);
        Assert.Equal(string.Empty, anonymous.Value.Path);

        Assert.Null(LinuxProcessSource.ParseMapping(string.Empty));
        Assert.Null(LinuxProcessSource.ParseMapping("not a mapping"));
    }

    [LinuxFact]
    public void It_reads_a_live_process_and_finds_a_mapped_image()
    {
        var source = LinuxProcessSource.Open(Environment.ProcessId, out var denied);

        Assert.False(denied);
        Assert.NotNull(source);
        Assert.False(source.HasExited);

        byte[] expected = [1, 2, 3, 4, 5, 6, 7, 8, 0xAB, 0xCD];
        var handle = GCHandle.Alloc(expected, GCHandleType.Pinned);
        try
        {
            var actual = new byte[expected.Length];
            Assert.True(source.TryRead((ulong)handle.AddrOfPinnedObject(), actual));
            Assert.Equal(expected, actual);
        }
        finally
        {
            handle.Free();
        }

        Assert.False(source.TryRead(0x10, new byte[8]));

        // The runtime maps its own PE files the way Wine maps the game's DLLs: from the file, headers at offset 0.
        var coreLib = source.FindModuleBase("System.Private.CoreLib.dll");
        Assert.NotEqual(0UL, coreLib);
        var mz = new byte[2];
        Assert.True(source.TryRead(coreLib, mz));
        Assert.Equal("MZ"u8.ToArray(), mz);
        Assert.Equal(0UL, source.FindModuleBase("mono-2.0-bdwgc.dll"));
    }

    [LinuxFact]
    public void A_process_that_is_gone_is_not_opened()
    {
        Assert.Null(LinuxProcessSource.Open(int.MaxValue, out var denied));
        Assert.False(denied);
    }
}

/// <summary>A test of Linux-only system calls.</summary>
internal sealed class LinuxFactAttribute : FactAttribute
{
    public LinuxFactAttribute()
    {
        if (!OperatingSystem.IsLinux())
        {
            Skip = "Linux only";
        }
    }
}
