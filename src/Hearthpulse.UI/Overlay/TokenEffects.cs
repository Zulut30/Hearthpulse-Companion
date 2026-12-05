using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Hearthpulse.UI.Overlay;

/// <summary>
/// The game art of a Battlegrounds minion token (Assets/BgKeywords, the game's own pictures from hearthstone.wiki.gg, cut by
/// tools/bgtokens/cut_keyword_effects.py): frames, gems, tier shields, keyword effects, the Deathrattle mark and the
/// portrait's masks, decoded once and shared by every token. Same set as the WPF TokenEffects.
/// </summary>
public static class TokenEffects
{
    public static Bitmap Taunt { get; } = Load("taunt");

    public static Bitmap DivineShield { get; } = Load("divine-shield");

    public static Bitmap Reborn { get; } = Load("reborn");

    public static Bitmap Stealth { get; } = Load("stealth");

    /// <summary>The poison vial, shown for Poisonous and Venomous alike, as in the game.</summary>
    public static Bitmap Poison { get; } = Load("poison");

    public static Bitmap Frame { get; } = Load("frame");

    public static Bitmap GoldenFrame { get; } = Load("frame-golden");

    public static Bitmap Attack { get; } = Load("attack");

    public static Bitmap Health { get; } = Load("health");

    /// <summary>The Deathrattle mark under the frame, the game's skull and crossbones.</summary>
    public static Bitmap Deathrattle { get; } = Load("deathrattle");

    private static readonly Bitmap[] PortraitMasks = [Load("portrait-mask"), Load("portrait-mask-golden")];

    /// <summary>The frame's slot grown 2 pixels (the script's --masks): opaque where the portrait shows, over the whole cell.</summary>
    public static Bitmap PortraitMask(bool golden) => PortraitMasks[golden ? 1 : 0];

    private static readonly Bitmap[] Tiers = [.. Enumerable.Range(1, 7).Select(t => Load($"tier-{t}"))];

    /// <summary>The tier shield with the stars of <paramref name="tier"/>, 1 to 7.</summary>
    public static Bitmap Tier(int tier) => Tiers[Math.Clamp(tier, 1, 7) - 1];

    private static Bitmap Load(string name) => new(AssetLoader.Open(new Uri($"avares://Hearthpulse.UI/Assets/BgKeywords/{name}.png")));
}
