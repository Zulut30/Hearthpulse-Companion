using Hearthpulse.Core.Battlegrounds;
using WpfGeometry = Hearthpulse.App.Overlay.TokenGeometry;
using AvaGeometry = Hearthpulse.UI.Overlay.TokenGeometry;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The Battlegrounds token's geometry (TASK-2026-12-05-bg-board-tokens), compiled into both UIs: the art's frame by the
/// buildbgframe rule (AC2), the parts in the game's order (AC3, AC6) and the numbers' colours and outline (AC5).
/// </summary>
public sealed class TokenGeometryTests
{
    /// <summary>
    /// AC2: the art fills the slot plus one unit each side, scaled to fill, centred at 0.50 across and 0.46 down, and never
    /// past the picture; the expected box is worked out here from the rule, for square, wide and tall art.
    /// </summary>
    [Theory]
    [InlineData(256, 256, false)]
    [InlineData(300, 200, false)]
    [InlineData(200, 300, false)]
    [InlineData(256, 256, true)]
    [InlineData(300, 200, true)]
    [InlineData(200, 300, true)]
    public void The_art_fills_the_slot_and_a_unit_round_it_centred_a_little_high(double width, double height, bool golden)
    {
        var slot = golden ? WpfGeometry.GoldenAperture : WpfGeometry.Aperture;
        var (targetWidth, targetHeight) = (slot.Width + 2, slot.Height + 2);
        var zoom = Math.Max(targetWidth / width, targetHeight / height);
        var (sourceWidth, sourceHeight) = (targetWidth / zoom, targetHeight / zoom);
        var expected = (X: (width - sourceWidth) * 0.50, Y: (height - sourceHeight) * 0.46, W: sourceWidth, H: sourceHeight);

        var wpf = WpfGeometry.ArtSource(width, height, golden);
        var ava = AvaGeometry.ArtSource(width, height, golden);
        Assert.Equal(expected, (wpf.X, wpf.Y, wpf.Width, wpf.Height));
        Assert.Equal(expected, (ava.X, ava.Y, ava.Width, ava.Height));
        Assert.True(wpf.X >= 0 && wpf.Y >= 0 && wpf.X + wpf.Width <= width + 1e-9 && wpf.Y + wpf.Height <= height + 1e-9);
        // One side of the art is used whole: the frame is filled, not letterboxed.
        Assert.True(Math.Abs(wpf.Width - width) < 1e-9 || Math.Abs(wpf.Height - height) < 1e-9);

        var box = WpfGeometry.PortraitBox(golden);
        Assert.Equal((slot.X - 1, slot.Y - 1, targetWidth, targetHeight), (box.X, box.Y, box.Width, box.Height));
        Assert.Equal(1, WpfGeometry.ApertureMargin);
    }

    private static readonly MinionFace Plain = new("BG_X", 3, 2, false) { BaseAttack = 3, BaseHealth = 2 };

    /// <summary>AC3, AC6: bottom up, as the game stacks a minion on the board.</summary>
    [Fact]
    public void A_token_draws_its_parts_in_the_games_order()
    {
        var everything = Plain with
        {
            Golden = true,
            Tier = 3,
            Marks = FaceMarks.Taunt | FaceMarks.DivineShield | FaceMarks.MegaWindfury | FaceMarks.Reborn | FaceMarks.Stealth | FaceMarks.Deathrattle,
        };
        AssertParts(everything,
            "TauntShield", "Portrait", "StealthMist", "GoldenFrame", "RebornRing", "ShieldBubble", "MegaGusts", "DeathrattleMark", "TierShield", "AttackGem", "HealthDrop");
        // The poison vial takes the Deathrattle mark's place at the bottom of the frame.
        AssertParts(everything with { Marks = everything.Marks | FaceMarks.Poisonous },
            "TauntShield", "Portrait", "StealthMist", "GoldenFrame", "RebornRing", "ShieldBubble", "MegaGusts", "TierShield", "AttackGem", "HealthDrop", "PoisonVial");
        AssertParts(Plain with { Marks = FaceMarks.Venomous | FaceMarks.Deathrattle | FaceMarks.Windfury },
            "Portrait", "Frame", "WindGusts", "AttackGem", "HealthDrop", "VenomVial");
        AssertParts(Plain with { Marks = FaceMarks.Deathrattle }, "Portrait", "Frame", "DeathrattleMark", "AttackGem", "HealthDrop");
        AssertParts(Plain, "Portrait", "Frame", "AttackGem", "HealthDrop");
        // Tier 0 is none; 8 is no tier of the game.
        AssertParts(Plain with { Tier = 8 }, "Portrait", "Frame", "AttackGem", "HealthDrop");
        AssertParts(Plain with { Tier = 7 }, "Portrait", "Frame", "TierShield", "AttackGem", "HealthDrop");
    }

    private static void AssertParts(MinionFace face, params string[] parts)
    {
        Assert.Equal(parts, WpfGeometry.PartsOf(face).Select(p => p.ToString()));
        Assert.Equal(parts, AvaGeometry.PartsOf(face).Select(p => p.ToString()));
    }

    /// <summary>
    /// AC5, AC13: a number's brush is a Keyword token by its tone (no theme recolours those), and its outline stays 2 screen
    /// pixels wide however small the token: 2.6 units at 120 and 96 high, more below.
    /// </summary>
    [Fact]
    public void Numbers_take_their_tone_brush_and_an_outline_of_at_least_two_pixels()
    {
        Assert.Equal(["KeywordStatPlain", "KeywordStatBuffed", "KeywordStatDamaged"],
            new[] { StatTone.Plain, StatTone.Buffed, StatTone.Damaged }.Select(WpfGeometry.BrushKey));
        Assert.Equal("KeywordStatOutline", WpfGeometry.OutlineKey);
        Assert.Equal(AvaGeometry.BrushKey(StatTone.Buffed), WpfGeometry.BrushKey(StatTone.Buffed));
        Assert.Equal(2.6, WpfGeometry.NumberOutlineAt(1));
        Assert.Equal(2.6, WpfGeometry.NumberOutlineAt(96 / 120.0));
        Assert.Equal(2 / (76 / 120.0), WpfGeometry.NumberOutlineAt(76 / 120.0), 9);
        Assert.True(WpfGeometry.NumberOutlineAt(76 / 120.0) * (76 / 120.0) >= 2 - 1e-9);
    }
}
