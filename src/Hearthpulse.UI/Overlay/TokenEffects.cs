using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Hearthpulse.UI.Overlay;

/// <summary>
/// The game art of a Battlegrounds minion token (Assets/BgKeywords, the game's own pictures from hearthstone.wiki.gg, cut by
/// tools/bgtokens/cut_keyword_effects.py): frames, gems, tier shields and keyword effects, decoded once and shared by every
/// token of the lobby popup. Same set as the WPF TokenEffects.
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

    private static readonly Bitmap[] Tiers = [.. Enumerable.Range(1, 7).Select(t => Load($"tier-{t}"))];

    /// <summary>The tier shield with the stars of <paramref name="tier"/>, 1 to 7.</summary>
    public static Bitmap Tier(int tier) => Tiers[Math.Clamp(tier, 1, 7) - 1];

    private static Bitmap Load(string name) => new(AssetLoader.Open(new Uri($"avares://Hearthpulse.UI/Assets/BgKeywords/{name}.png")));
}
