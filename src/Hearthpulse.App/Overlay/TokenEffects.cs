using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Hearthpulse.App.Overlay;

/// <summary>
/// The game art of a Battlegrounds minion token (Assets/BgKeywords, the game's own pictures from hearthstone.wiki.gg, cut by
/// tools/bgtokens/cut_keyword_effects.py): frames, gems, tier shields and keyword effects, decoded once, frozen and shared by
/// every token of the lobby popup. Same set as the Avalonia TokenEffects.
/// </summary>
public static class TokenEffects
{
    public static ImageSource Taunt { get; } = Load("taunt");

    public static ImageSource DivineShield { get; } = Load("divine-shield");

    public static ImageSource Reborn { get; } = Load("reborn");

    public static ImageSource Stealth { get; } = Load("stealth");

    /// <summary>The poison vial, shown for Poisonous and Venomous alike, as in the game.</summary>
    public static ImageSource Poison { get; } = Load("poison");

    public static ImageSource Frame { get; } = Load("frame");

    public static ImageSource GoldenFrame { get; } = Load("frame-golden");

    public static ImageSource Attack { get; } = Load("attack");

    public static ImageSource Health { get; } = Load("health");

    private static readonly ImageSource[] Tiers = [.. Enumerable.Range(1, 7).Select(t => Load($"tier-{t}"))];

    /// <summary>The tier shield with the stars of <paramref name="tier"/>, 1 to 7.</summary>
    public static ImageSource Tier(int tier) => Tiers[Math.Clamp(tier, 1, 7) - 1];

    private static BitmapImage Load(string name)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.UriSource = new Uri($"pack://application:,,,/Hearthpulse;component/Assets/BgKeywords/{name}.png");
        image.EndInit();
        image.Freeze();
        return image;
    }
}
