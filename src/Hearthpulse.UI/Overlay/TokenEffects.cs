using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Hearthpulse.UI.Overlay;

/// <summary>
/// The keyword effects of a Battlegrounds minion token (Assets/BgKeywords, the game's own pictures from hearthstone.wiki.gg,
/// cut by tools/bgtokens/cut_keyword_effects.py), decoded once and shared by every token of the lobby popup. The WPF
/// popup keeps the same pictures as BitmapImage resources.
/// </summary>
public static class TokenEffects
{
    public static Bitmap Taunt { get; } = Load("taunt");

    public static Bitmap DivineShield { get; } = Load("divine-shield");

    public static Bitmap Reborn { get; } = Load("reborn");

    public static Bitmap Stealth { get; } = Load("stealth");

    /// <summary>The poison vial, shown for Poisonous and Venomous alike, as in the game.</summary>
    public static Bitmap Poison { get; } = Load("poison");

    private static Bitmap Load(string name) => new(AssetLoader.Open(new Uri($"avares://Hearthpulse.UI/Assets/BgKeywords/{name}.png")));
}
