using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.App.Overlay;
#else
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// One Battlegrounds icon: exactly one of <see cref="PathData"/> and <see cref="MdiGlyph"/>, in the theme brush
/// <see cref="BrushKey"/>. Path boxes: a tribe's 512 x 512 (game-icons.net, drawn by GoldGlyph), a keyword's 24 x 24,
/// the tier shield's stretched to its 20 x 24 frame.
/// </summary>
public sealed record BgIconShape(string? PathData, string? MdiGlyph, string BrushKey);

/// <summary>The tier medal's sizes (design section 1.3): Large on the hero row, Medium on the Timewarped tavern's offers, Small in list rows.</summary>
public enum TierMarkSize
{
    Small,
    Medium,
    Large,
}

/// <summary>
/// One size of the tier medal, in units: the cookie (<see cref="Medal"/>) lies over the left end of a capsule that starts
/// <see cref="CapsuleLeft"/> from the mark's left edge and is at least <see cref="CapsuleWidth"/> wide (a longer note
/// widens it); Small has no capsule. Font sizes are theme keys.
/// </summary>
public sealed record TierMarkMetrics(
    double Medal, string LetterSize, double CapsuleLeft, double CapsuleWidth, double CapsuleHeight, double PadLeft, double PadRight, string NumberSize, string NoteSize);

/// <summary>
/// The Battlegrounds icons both overlays draw (task TASK-2026-12-02 K6, design section 1): tribes as game-icons.net
/// silhouettes (<see cref="GameIconData"/>), keywords as marks in the style of the game's own effects, the tavern tier
/// as a shield with its number. Vectors only, no pictures and no network; an unknown key has no shape and no name.
/// </summary>
public static class BgIconSet
{
    /// <summary>A board with no main tribe (<c>PoolGame.MainTribe</c>); also the shape of a minion of every tribe (ALL).</summary>
    public const string Mixed = "MIXED";

    /// <summary>The brush key of the tribe glyphs: GoldGlyph paints them in the theme's <c>Glyph*</c> golds.</summary>
    public const string Gold = "GlyphGold";

    /// <summary>The highest tavern tier.</summary>
    public const int MaxTier = 7;

    /// <summary>A muted icon's opacity (a tribe not in the lobby), under its stroke.</summary>
    public const double MutedOpacity = 0.45;

    /// <summary>The tier shield (design section 1.2; the lobby popup's shield), in a 20 x 24 frame.</summary>
    public const string ShieldPath = "M0.5,0.5 H19.5 V11 C19.5,17 15.5,21.5 10,23.5 C4.5,21.5 0.5,17 0.5,11 Z";

    /// <summary>The shield's fill; its outline is <see cref="TierShield"/>'s brush.</summary>
    public const string ShieldFill = "OverlayBadgeShade";

    /// <summary>The brush of the tier number on the shield.</summary>
    public const string ShieldNumber = "Text";

    /// <summary>Material Design Icons "all-inclusive" (F06BE): many tribes at once.</summary>
    private const string AllInclusive = "\U000F06BE";

    private static readonly Dictionary<string, BgIconShape> TribeShapes = new(StringComparer.Ordinal)
    {
        ["BEAST"] = new(GameIconData.TribeBeast, null, Gold),
        ["DEMON"] = new(GameIconData.TribeDemon, null, Gold),
        ["DRAGON"] = new(GameIconData.TribeDragon, null, Gold),
        ["ELEMENTAL"] = new(GameIconData.TribeElemental, null, Gold),
        ["MECHANICAL"] = new(GameIconData.TribeMech, null, Gold),
        ["MURLOC"] = new(GameIconData.TribeMurloc, null, Gold),
        ["NAGA"] = new(GameIconData.TribeNaga, null, Gold),
        ["PIRATE"] = new(GameIconData.TribePirate, null, Gold),
        ["QUILBOAR"] = new(GameIconData.TribeQuilboar, null, Gold),
        ["UNDEAD"] = new(GameIconData.TribeUndead, null, Gold),
        ["ABERRATION"] = new(GameIconData.TribeAberration, null, Gold),
        [Mixed] = new(null, AllInclusive, "Muted"),
        ["ALL"] = new(null, AllInclusive, "Muted"),
    };

    // The keyword marks, 24 x 24, after the game's effects as design section 1.4 draws them on a minion: a stone shield
    // frame (Taunt), a bubble with its highlight (Divine Shield), a drop (Poisonous) and a hollow one (Venomous), a dashed
    // oval (Reborn), two swirls a side (Windfury) or three (Mega-Windfury), a dotted oval (Stealth).
    private static readonly Dictionary<string, BgIconShape> KeywordShapes = new(StringComparer.Ordinal)
    {
        ["TAUNT"] = new("F0 M4.25,4.5 C4.25,2.83 5.08,2 6.75,2 L17.25,2 C18.92,2 19.75,2.83 19.75,4.5 L19.75,14 C19.75,17 17.17,19.67 12,22 C6.83,19.67 4.25,17 4.25,14 Z M7.2,6.75 C7.2,5.72 7.71,5.2 8.75,5.2 L15.25,5.2 C16.29,5.2 16.8,5.72 16.8,6.75 L16.8,12.64 C16.8,14.5 15.2,16.15 12,17.6 C8.8,16.15 7.2,14.5 7.2,12.64 Z", null, "KeywordTaunt"),
        ["DIVINE_SHIELD"] = new("F0 M12,1.5 A9.5,10.5 0 1 1 12,22.5 A9.5,10.5 0 1 1 12,1.5 Z M12,3.7 A7.3,8.3 0 1 1 12,20.3 A7.3,8.3 0 1 1 12,3.7 Z M10.48,6.28 L10.62,6.77 L10.44,7.39 L9.98,8.04 L9.32,8.62 L8.54,9.05 L7.77,9.26 L7.13,9.21 L6.72,8.92 L6.58,8.43 L6.76,7.81 L7.22,7.16 L7.88,6.58 L8.66,6.15 L9.43,5.94 L10.07,5.99 Z", null, "KeywordShield"),
        ["POISONOUS"] = new("F1 M12,2 C12,2 19.78,12 19.78,15.33 A7.78,6.67 0 1 1 4.22,15.33 C4.22,12 12,2 12,2 Z", null, "KeywordPoison"),
        ["VENOMOUS"] = new("F0 M12,2 C12,2 19.78,12 19.78,15.33 A7.78,6.67 0 1 1 4.22,15.33 C4.22,12 12,2 12,2 Z M12,8.6 C12,8.6 16.04,13.8 16.04,15.53 A4.04,3.47 0 1 1 7.96,15.53 C7.96,13.8 12,8.6 12,8.6 Z", null, "KeywordPoison"),
        ["REBORN"] = new("F1 M13.25,1.6 A9,10.5 0 0 1 17.42,3.61 L16.09,5.37 A6.8,8.3 0 0 0 12.95,3.78 Z M19.19,5.68 A9,10.5 0 0 1 20.91,10.54 L18.73,10.84 A6.8,8.3 0 0 0 17.43,7 Z M20.91,13.46 A9,10.5 0 0 1 19.19,18.32 L17.43,17 A6.8,8.3 0 0 0 18.73,13.16 Z M17.42,20.39 A9,10.5 0 0 1 13.25,22.4 L12.95,20.22 A6.8,8.3 0 0 0 16.09,18.63 Z M10.75,22.4 A9,10.5 0 0 1 6.58,20.39 L7.91,18.63 A6.8,8.3 0 0 0 11.05,20.22 Z M4.81,18.32 A9,10.5 0 0 1 3.09,13.46 L5.27,13.16 A6.8,8.3 0 0 0 6.57,17 Z M3.09,10.54 A9,10.5 0 0 1 4.81,5.68 L6.57,7 A6.8,8.3 0 0 0 5.27,10.84 Z M6.58,3.61 A9,10.5 0 0 1 10.75,1.6 L11.05,3.78 A6.8,8.3 0 0 0 7.91,5.37 Z", null, "KeywordReborn"),
        ["WINDFURY"] = new("F1 M7.18,2.18 L5.82,3.29 L4.62,4.52 L3.61,5.86 L2.79,7.3 L2.19,8.82 L1.82,10.39 L1.7,12 L1.82,13.61 L2.19,15.18 L2.79,16.7 L3.61,18.14 L4.62,19.48 L5.82,20.71 L7.18,21.82 L7.82,21.18 L6.79,19.86 L5.97,18.53 L5.33,17.2 L4.86,15.88 L4.55,14.57 L4.36,13.28 L4.3,12 L4.36,10.72 L4.55,9.43 L4.86,8.12 L5.33,6.8 L5.97,5.47 L6.79,4.14 L7.82,2.82 Z M16.18,2.82 L17.21,4.14 L18.03,5.47 L18.67,6.8 L19.14,8.12 L19.45,9.43 L19.64,10.72 L19.7,12 L19.64,13.28 L19.45,14.57 L19.14,15.88 L18.67,17.2 L18.03,18.53 L17.21,19.86 L16.18,21.18 L16.82,21.82 L18.18,20.71 L19.38,19.48 L20.39,18.14 L21.21,16.7 L21.81,15.18 L22.18,13.61 L22.3,12 L22.18,10.39 L21.81,8.82 L21.21,7.3 L20.39,5.86 L19.38,4.52 L18.18,3.29 L16.82,2.18 Z M9.92,6.48 L8.99,7.07 L8.15,7.73 L7.42,8.45 L6.82,9.25 L6.38,10.12 L6.1,11.04 L6,12 L6.1,12.96 L6.38,13.88 L6.82,14.75 L7.42,15.55 L8.15,16.27 L8.99,16.93 L9.92,17.52 L10.48,16.88 L9.82,16.08 L9.31,15.3 L8.94,14.55 L8.68,13.85 L8.51,13.2 L8.43,12.59 L8.4,12 L8.43,11.41 L8.51,10.8 L8.68,10.15 L8.94,9.45 L9.31,8.7 L9.82,7.92 L10.48,7.12 Z M13.52,7.12 L14.18,7.92 L14.69,8.7 L15.06,9.45 L15.32,10.15 L15.49,10.8 L15.57,11.41 L15.6,12 L15.57,12.59 L15.49,13.2 L15.32,13.85 L15.06,14.55 L14.69,15.3 L14.18,16.08 L13.52,16.88 L14.08,17.52 L15.01,16.93 L15.85,16.27 L16.58,15.55 L17.18,14.75 L17.62,13.88 L17.9,12.96 L18,12 L17.9,11.04 L17.62,10.12 L17.18,9.25 L16.58,8.45 L15.85,7.73 L15.01,7.07 L14.08,6.48 Z", null, "KeywordWindfury"),
        ["MEGA_WINDFURY"] = new("F1 M6.53,1.73 L5.16,2.89 L3.95,4.18 L2.93,5.59 L2.12,7.09 L1.53,8.68 L1.17,10.33 L1.05,12 L1.17,13.67 L1.53,15.32 L2.12,16.91 L2.93,18.41 L3.95,19.82 L5.16,21.11 L6.53,22.27 L7.07,21.73 L5.97,20.39 L5.09,19.03 L4.4,17.63 L3.88,16.23 L3.53,14.82 L3.32,13.41 L3.25,12 L3.32,10.59 L3.53,9.18 L3.88,7.77 L4.4,6.37 L5.09,4.97 L5.97,3.61 L7.07,2.27 Z M16.93,2.27 L18.03,3.61 L18.91,4.97 L19.6,6.37 L20.12,7.77 L20.47,9.18 L20.68,10.59 L20.75,12 L20.68,13.41 L20.47,14.82 L20.12,16.23 L19.6,17.63 L18.91,19.03 L18.03,20.39 L16.93,21.73 L17.47,22.27 L18.84,21.11 L20.05,19.82 L21.07,18.41 L21.88,16.91 L22.47,15.32 L22.83,13.67 L22.95,12 L22.83,10.33 L22.47,8.68 L21.88,7.09 L21.07,5.59 L20.05,4.18 L18.84,2.89 L17.47,1.73 Z M8.76,4.92 L7.68,5.68 L6.72,6.54 L5.9,7.49 L5.24,8.53 L4.75,9.64 L4.45,10.81 L4.35,12 L4.45,13.19 L4.75,14.36 L5.24,15.47 L5.9,16.51 L6.72,17.46 L7.68,18.32 L8.76,19.08 L9.24,18.52 L8.41,17.59 L7.76,16.64 L7.25,15.69 L6.89,14.74 L6.64,13.82 L6.5,12.9 L6.45,12 L6.5,11.1 L6.64,10.18 L6.89,9.26 L7.25,8.31 L7.76,7.36 L8.41,6.41 L9.24,5.48 Z M14.76,5.48 L15.59,6.41 L16.24,7.36 L16.75,8.31 L17.11,9.26 L17.36,10.18 L17.5,11.1 L17.55,12 L17.5,12.9 L17.36,13.82 L17.11,14.74 L16.75,15.69 L16.24,16.64 L15.59,17.59 L14.76,18.52 L15.24,19.08 L16.32,18.32 L17.28,17.46 L18.1,16.51 L18.76,15.47 L19.25,14.36 L19.55,13.19 L19.65,12 L19.55,10.81 L19.25,9.64 L18.76,8.53 L18.1,7.49 L17.28,6.54 L16.32,5.68 L15.24,4.92 Z M10.78,8.13 L10.08,8.51 L9.43,8.95 L8.87,9.45 L8.4,10 L8.05,10.63 L7.83,11.3 L7.75,12 L7.83,12.7 L8.05,13.37 L8.4,14 L8.87,14.55 L9.43,15.05 L10.08,15.49 L10.78,15.87 L11.22,15.33 L10.73,14.75 L10.36,14.2 L10.1,13.68 L9.92,13.2 L9.82,12.76 L9.77,12.37 L9.75,12 L9.77,11.63 L9.82,11.24 L9.92,10.8 L10.1,10.32 L10.36,9.8 L10.73,9.25 L11.22,8.67 Z M12.78,8.67 L13.27,9.25 L13.64,9.8 L13.9,10.32 L14.08,10.8 L14.18,11.24 L14.23,11.63 L14.25,12 L14.23,12.37 L14.18,12.76 L14.08,13.2 L13.9,13.68 L13.64,14.2 L13.27,14.75 L12.78,15.33 L13.22,15.87 L13.92,15.49 L14.57,15.05 L15.13,14.55 L15.6,14 L15.95,13.37 L16.17,12.7 L16.25,12 L16.17,11.3 L15.95,10.63 L15.6,10 L15.13,9.45 L14.57,8.95 L13.92,8.51 L13.22,8.13 Z", null, "KeywordWindfury"),
        ["STEALTH"] = new("F1 M12,0.65 A1.35,1.35 0 1 1 12,3.35 A1.35,1.35 0 1 1 12,0.65 Z M16.3,1.99 A1.35,1.35 0 1 1 16.3,4.69 A1.35,1.35 0 1 1 16.3,1.99 Z M19.45,5.65 A1.35,1.35 0 1 1 19.45,8.35 A1.35,1.35 0 1 1 19.45,5.65 Z M20.6,10.65 A1.35,1.35 0 1 1 20.6,13.35 A1.35,1.35 0 1 1 20.6,10.65 Z M19.45,15.65 A1.35,1.35 0 1 1 19.45,18.35 A1.35,1.35 0 1 1 19.45,15.65 Z M16.3,19.31 A1.35,1.35 0 1 1 16.3,22.01 A1.35,1.35 0 1 1 16.3,19.31 Z M12,20.65 A1.35,1.35 0 1 1 12,23.35 A1.35,1.35 0 1 1 12,20.65 Z M7.7,19.31 A1.35,1.35 0 1 1 7.7,22.01 A1.35,1.35 0 1 1 7.7,19.31 Z M4.55,15.65 A1.35,1.35 0 1 1 4.55,18.35 A1.35,1.35 0 1 1 4.55,15.65 Z M3.4,10.65 A1.35,1.35 0 1 1 3.4,13.35 A1.35,1.35 0 1 1 3.4,10.65 Z M4.55,5.65 A1.35,1.35 0 1 1 4.55,8.35 A1.35,1.35 0 1 1 4.55,5.65 Z M7.7,1.99 A1.35,1.35 0 1 1 7.7,4.69 A1.35,1.35 0 1 1 7.7,1.99 Z", null, "KeywordStealth"),
    };

    /// <summary>Every tribe of <see cref="Races.ById"/> but ALL, then <see cref="Mixed"/>.</summary>
    public static IReadOnlyList<string> Tribes { get; } =
        [.. Races.ById.Values.Where(r => !string.Equals(r, "ALL", StringComparison.Ordinal)).Order(StringComparer.Ordinal), Mixed];

    /// <summary>The keywords of <c>BgMinion.Keywords</c> and MEGA_WINDFURY.</summary>
    public static IReadOnlyList<string> Keywords { get; } =
        ["TAUNT", "DIVINE_SHIELD", "POISONOUS", "VENOMOUS", "REBORN", "WINDFURY", "MEGA_WINDFURY", "STEALTH"];

    /// <summary>The tier shield; the tier's number is drawn as text over it.</summary>
    public static BgIconShape TierShield { get; } = new(ShieldPath, null, "AccentDeep");

    /// <summary>The tribe's shape (a <see cref="Races.ById"/> name, <see cref="Mixed"/> or ALL); null for an unknown key.</summary>
    public static BgIconShape? Tribe(string? key) => key is not null && TribeShapes.TryGetValue(key, out var shape) ? shape : null;

    /// <summary>The keyword's shape (a GameTag name: TAUNT, DIVINE_SHIELD...); null for an unknown key.</summary>
    public static BgIconShape? Keyword(string? key) => key is not null && KeywordShapes.TryGetValue(key, out var shape) ? shape : null;

    /// <summary>A tavern tier the shield shows: 1 to <see cref="MaxTier"/>.</summary>
    public static bool IsTier(int tier) => tier is >= 1 and <= MaxTier;

    /// <summary>The theme's font size key for the number on a shield <paramref name="height"/> units high: 14 at the leaderboard's 31, 10 on a minion's 19.</summary>
    public static string ShieldNumberSize(double height) => height switch
    {
        >= 30 => "FontSizeLead",
        >= 24 => "FontSizeLabel",
        >= 20 => "FontSizeSmall",
        _ => "FontSizeMicro",
    };

    /// <summary>The glyph in a tribe medallion <paramref name="size"/> across: 16 in 24, 18 in 28.</summary>
    public static double MedallionGlyph(double size) => Math.Round(size * 0.65);

    /// <summary>The tier medal's metrics for <paramref name="size"/> (design section 1.3).</summary>
    public static TierMarkMetrics Mark(TierMarkSize size) => size switch
    {
        TierMarkSize.Large => new(56, "FontSizeStat", 20, 136, 44, 40, 16, "FontSizeStat", "FontSizeBody"),
        TierMarkSize.Medium => new(40, "FontSizeSubhead", 16, 96, 32, 32, 12, "FontSizeSubhead", "FontSizeLabel"),
        _ => new(22, "FontSizeLabel", 0, 0, 0, 0, 0, "FontSizeLabel", "FontSizeLabel"),
    };

    /// <summary>
    /// The icon in words, in the interface language: <paramref name="kind"/> is "tribe", "keyword" or "tier" (the key is
    /// then the tier's number). Empty for an unknown kind or key.
    /// </summary>
    public static string Name(string kind, string key) => kind switch
    {
        "tribe" when key is Mixed or "ALL" => Loc.T("Overlay.BgIcon.Tribe." + key),
        "tribe" when TribeShapes.ContainsKey(key) => Loc.T("Core.Tribe." + key),
        "keyword" when KeywordShapes.ContainsKey(key) => Loc.T("Overlay.BgIcon.Keyword." + key),
        "tier" when int.TryParse(key, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var tier) && IsTier(tier)
            => Loc.F("Overlay.BgIcon.Tier", tier),
        _ => string.Empty,
    };
}
