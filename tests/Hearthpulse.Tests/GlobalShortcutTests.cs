using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.Tests;

/// <summary>
/// The pure half of the overlay's global shortcuts (Ctrl+Shift+letter on Windows, X11 and macOS): the key codes each OS
/// registers, the X11 grab and match masks, and one press per held key.
/// </summary>
public sealed class GlobalShortcutTests
{
    [Theory]
    [InlineData('H', 0x48u, (uint)'h', 0x04u)]
    [InlineData('l', 0x4Cu, (uint)'l', 0x25u)]
    [InlineData('R', 0x52u, (uint)'r', 0x0Fu)]
    [InlineData('A', 0x41u, (uint)'a', 0x00u)]
    [InlineData('Z', 0x5Au, (uint)'z', 0x06u)]
    public void A_letter_maps_to_each_systems_key_code(char letter, uint windows, uint x11, uint mac)
    {
        var shortcut = new GlobalShortcut("x", letter, () => { });
        Assert.Equal(char.ToUpperInvariant(letter), shortcut.Letter);
        Assert.Equal("Ctrl+Shift+" + char.ToUpperInvariant(letter), shortcut.Keys);
        Assert.Equal(windows, shortcut.WindowsVirtualKey);
        Assert.Equal((nuint)x11, shortcut.X11KeySym);
        Assert.Equal(mac, shortcut.MacKeyCode);
    }

    [Theory]
    [InlineData('1')]
    [InlineData('Я')]
    public void Only_a_latin_letter_makes_a_shortcut(char letter) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new GlobalShortcut("x", letter, () => { }));

    [Fact]
    public void X11_grabs_ctrl_shift_with_every_caps_and_num_lock_combination()
    {
        Assert.Equal([0x5u, 0x7u, 0x15u, 0x17u], GlobalShortcut.X11GrabModifiers);
        Assert.Equal(0x1200u, GlobalShortcut.MacModifiers);
    }

    [Theory]
    [InlineData(0x05u, true)] // Ctrl+Shift
    [InlineData(0x17u, true)] // with Caps Lock and Num Lock
    [InlineData(0x105u, true)] // with the left button held
    [InlineData(0x04u, false)] // Ctrl only
    [InlineData(0x0Du, false)] // Ctrl+Shift+Alt
    [InlineData(0x45u, false)] // Ctrl+Shift+Super
    public void X11_matches_ctrl_shift_and_nothing_else(uint state, bool matches) =>
        Assert.Equal(matches, GlobalShortcut.X11Matches(state));

    [Fact]
    public void A_held_key_counts_once_and_again_after_its_release_or_a_pause()
    {
        var filter = new KeyRepeatFilter();
        Assert.True(filter.Press(43, 1000));
        // Auto-repeat: presses 30-500 ms apart while the key stays down.
        Assert.False(filter.Press(43, 1500));
        Assert.False(filter.Press(43, 1533));
        // Another key is its own.
        Assert.True(filter.Press(46, 1540));
        filter.Release(43);
        Assert.True(filter.Press(43, 1600));
        // A release that never came: a press after a quiet spell still counts.
        Assert.True(filter.Press(43, 1600 + KeyRepeatFilter.QuietMs + 1));
    }
}
