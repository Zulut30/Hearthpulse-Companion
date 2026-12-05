using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.App.Overlay;
#else
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>A keyword's mark: path data in a 24 x 24 box, in the theme brush <see cref="BrushKey"/>.</summary>
public sealed record BgIconShape(string PathData, string BrushKey);

/// <summary>
/// A tribe's emblem (TASK-2026-12-05 P1, design section 1) under the rim <see cref="BgIconSet.RimKey"/>: its
/// <see cref="Picture"/> (Assets/BgIcons/&lt;Picture&gt;.png, a card portrait cut to a disc) on <see cref="BgIconSet.PlateKey"/>,
/// or without one <see cref="Symbol"/> (path data, any box, centred by its bounds) in <see cref="BgIconSet.SymbolKey"/> on
/// the tribe's colour <see cref="DiscKey"/>. A pictured tribe keeps its game-icons.net silhouette as that fallback symbol.
/// </summary>
public sealed record TribeEmblemShape(string? Picture, string Symbol, string DiscKey);

/// <summary>
/// One emblem size, in units: the rim <see cref="Rim"/> thick on the circle of <see cref="Radius"/> (its middle line), which
/// is also the disc and the cut of the picture; a symbol fitted into a square <see cref="SymbolSide"/> across.
/// </summary>
public sealed record EmblemMetrics(double Rim, double Radius, double SymbolSide);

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
/// The Battlegrounds icons both overlays draw (task TASK-2026-12-02 K6, design section 1): tribes as emblems, every one
/// built alike (TASK-2026-12-05 P1: a disc, a rim and a card portrait of the tribe; MIXED and ALL an own symbol), keywords as
/// marks in the style of the game's own effects, the tavern tier as the shield of a Battlegrounds card with its number.
/// The emblems come from tools/bgicons/fetch_tribe_emblems.py, the shield from cut_bg_icons.py, into Assets/BgIcons of
/// both UIs; no network at run time. An unknown key has no shape and no name.
/// </summary>
public static class BgIconSet
{
    /// <summary>A board with no main tribe (<c>PoolGame.MainTribe</c>); also the shape of a minion of every tribe (ALL).</summary>
    public const string Mixed = "MIXED";

    /// <summary>The brush of an emblem's symbol: 3:1 at least on every disc (<c>BgIconSetTests</c>).</summary>
    public const string SymbolKey = "TribeSymbol";

    /// <summary>The one rim of every emblem; the tribe's colour is its face.</summary>
    public const string RimKey = "TribeRim";

    /// <summary>The plate under an emblem's picture, seen through its soft edge.</summary>
    public const string PlateKey = "TribePlate";

    /// <summary>A symbol's larger side as a share of the disc's diameter.</summary>
    public const double SymbolShare = 0.6;

    /// <summary>The highest tavern tier.</summary>
    public const int MaxTier = 7;

    /// <summary>
    /// The mark over a tribe the lobby lacks (task 2026-12-04, as HSReplay draws it): a red cross corner to corner, its ends
    /// <see cref="AbsentCrossInset"/> of the emblem in from its edges and <see cref="AbsentCrossWidth"/> of it thick (2 at
    /// least), over the emblem at <see cref="AbsentOpacity"/>.
    /// </summary>
    public const double AbsentCrossInset = 0.17;

    public const double AbsentCrossWidth = 0.12;

    public const double AbsentOpacity = 0.6;

    /// <summary>The tier shield's picture (Assets/BgIcons): the stone frame and magenta plate of a Battlegrounds card, its stars removed.</summary>
    public const string TierPicture = "tier-shield";

    /// <summary><see cref="TierPicture"/>'s width over its height (111 x 120 px).</summary>
    public const double TierPictureAspect = 111.0 / 120;

    /// <summary>The middle of the plate, where the tier number sits, as a share of the shield's height from its top.</summary>
    public const double TierNumberMiddle = 0.43;

    /// <summary>The tier number's font size as a share of the shield's height.</summary>
    public const double TierNumberSize = 0.5;

    /// <summary>The lobby popup's vector shield (design section 1.2, BgLook's TierShieldGeometry), in a 20 x 24 frame.</summary>
    public const string ShieldPath = "M0.5,0.5 H19.5 V11 C19.5,17 15.5,21.5 10,23.5 C4.5,21.5 0.5,17 0.5,11 Z";

    /// <summary>MIXED and ALL: Material Design Icons "all-inclusive" (F06BE, the glyph they had before) as a path, 24 x 24.</summary>
    public const string MixedSymbol = "M18.6,6.62C17.16,6.62 15.8,7.18 14.83,8.15L7.8,14.39C7.16,15.03 6.31,15.38 5.4,15.38C3.53,15.38 2,13.87 2,12C2,10.13 3.53,8.62 5.4,8.62C6.31,8.62 7.16,8.97 7.84,9.65L8.97,10.65L10.5,9.31L9.22,8.2C8.2,7.18 6.84,6.62 5.4,6.62C2.42,6.62 0,9.04 0,12C0,14.96 2.42,17.38 5.4,17.38C6.84,17.38 8.2,16.82 9.17,15.85L16.2,9.61C16.84,8.97 17.69,8.62 18.6,8.62C20.47,8.62 22,10.13 22,12C22,13.87 20.47,15.38 18.6,15.38C17.7,15.38 16.84,15.03 16.16,14.35L15,13.34L13.5,14.68L14.78,15.8C15.8,16.81 17.15,17.37 18.6,17.37C21.58,17.37 24,14.96 24,12C24,9.04 21.58,6.62 18.6,6.62Z";

    private static readonly Dictionary<string, TribeEmblemShape> TribeShapes = new(StringComparer.Ordinal)
    {
        ["ABERRATION"] = Pictured("Aberration", GameIconData.TribeAberration),
        ["BEAST"] = Pictured("Beast", GameIconData.TribeBeast),
        ["DEMON"] = Pictured("Demon", GameIconData.TribeDemon),
        ["DRAGON"] = Pictured("Dragon", GameIconData.TribeDragon),
        ["ELEMENTAL"] = Pictured("Elemental", GameIconData.TribeElemental),
        ["MECHANICAL"] = Pictured("Mechanical", GameIconData.TribeMech),
        ["MURLOC"] = Pictured("Murloc", GameIconData.TribeMurloc),
        ["NAGA"] = Pictured("Naga", GameIconData.TribeNaga),
        ["PIRATE"] = Pictured("Pirate", GameIconData.TribePirate),
        ["QUILBOAR"] = Pictured("Quilboar", GameIconData.TribeQuilboar),
        ["UNDEAD"] = Pictured("Undead", GameIconData.TribeUndead),
        [Mixed] = new(null, MixedSymbol, "TribeNeutral"),
        ["ALL"] = new(null, MixedSymbol, "TribeNeutral"),
    };

    // The keyword marks, 24 x 24, after the game's effects as design section 1.4 draws them on a minion: a stone shield
    // frame (Taunt), a bubble with its highlight (Divine Shield), a drop (Poisonous) and a hollow one (Venomous), a dashed
    // oval (Reborn), two gusts of air ending in curls (Windfury; Mega-Windfury adds a four-point sparkle), a dotted oval
    // (Stealth). Own vectors; the wind marks are stroke outlines from the task's u2-r2/wind_marks.py.
    private static readonly Dictionary<string, BgIconShape> KeywordShapes = new(StringComparer.Ordinal)
    {
        ["TAUNT"] = new("F0 M4.25,4.5 C4.25,2.83 5.08,2 6.75,2 L17.25,2 C18.92,2 19.75,2.83 19.75,4.5 L19.75,14 C19.75,17 17.17,19.67 12,22 C6.83,19.67 4.25,17 4.25,14 Z M7.2,6.75 C7.2,5.72 7.71,5.2 8.75,5.2 L15.25,5.2 C16.29,5.2 16.8,5.72 16.8,6.75 L16.8,12.64 C16.8,14.5 15.2,16.15 12,17.6 C8.8,16.15 7.2,14.5 7.2,12.64 Z", "KeywordTaunt"),
        ["DIVINE_SHIELD"] = new("F0 M12,1.5 A9.5,10.5 0 1 1 12,22.5 A9.5,10.5 0 1 1 12,1.5 Z M12,3.7 A7.3,8.3 0 1 1 12,20.3 A7.3,8.3 0 1 1 12,3.7 Z M10.48,6.28 L10.62,6.77 L10.44,7.39 L9.98,8.04 L9.32,8.62 L8.54,9.05 L7.77,9.26 L7.13,9.21 L6.72,8.92 L6.58,8.43 L6.76,7.81 L7.22,7.16 L7.88,6.58 L8.66,6.15 L9.43,5.94 L10.07,5.99 Z", "KeywordShield"),
        ["POISONOUS"] = new("F1 M12,2 C12,2 19.78,12 19.78,15.33 A7.78,6.67 0 1 1 4.22,15.33 C4.22,12 12,2 12,2 Z", "KeywordPoison"),
        ["VENOMOUS"] = new("F0 M12,2 C12,2 19.78,12 19.78,15.33 A7.78,6.67 0 1 1 4.22,15.33 C4.22,12 12,2 12,2 Z M12,8.6 C12,8.6 16.04,13.8 16.04,15.53 A4.04,3.47 0 1 1 7.96,15.53 C7.96,13.8 12,8.6 12,8.6 Z", "KeywordPoison"),
        ["REBORN"] = new("F1 M13.25,1.6 A9,10.5 0 0 1 17.42,3.61 L16.09,5.37 A6.8,8.3 0 0 0 12.95,3.78 Z M19.19,5.68 A9,10.5 0 0 1 20.91,10.54 L18.73,10.84 A6.8,8.3 0 0 0 17.43,7 Z M20.91,13.46 A9,10.5 0 0 1 19.19,18.32 L17.43,17 A6.8,8.3 0 0 0 18.73,13.16 Z M17.42,20.39 A9,10.5 0 0 1 13.25,22.4 L12.95,20.22 A6.8,8.3 0 0 0 16.09,18.63 Z M10.75,22.4 A9,10.5 0 0 1 6.58,20.39 L7.91,18.63 A6.8,8.3 0 0 0 11.05,20.22 Z M4.81,18.32 A9,10.5 0 0 1 3.09,13.46 L5.27,13.16 A6.8,8.3 0 0 0 6.57,17 Z M3.09,10.54 A9,10.5 0 0 1 4.81,5.68 L6.57,7 A6.8,8.3 0 0 0 5.27,10.84 Z M6.58,3.61 A9,10.5 0 0 1 10.75,1.6 L11.05,3.78 A6.8,8.3 0 0 0 7.91,5.37 Z", "KeywordReborn"),
        ["WINDFURY"] = new("F1 M1.60,11.25 L8.10,11.24 L14.62,11.23 L15.64,11.05 L16.54,10.68 L17.33,10.13 L17.97,9.43 L18.45,8.61 L18.73,7.73 L18.82,6.82 L18.71,5.93 L18.42,5.09 L17.96,4.34 L17.36,3.72 L16.65,3.24 L15.87,2.94 L15.05,2.81 L14.24,2.86 L13.47,3.08 L12.77,3.45 L12.18,3.95 L11.72,4.57 L11.40,5.25 L11.25,5.97 L11.25,6.70 L11.40,7.40 L11.66,7.96 L11.93,8.30 L12.34,8.45 L12.77,8.38 L13.11,8.10 L13.26,7.70 L13.19,7.27 L13.02,6.88 L12.95,6.53 L12.96,6.18 L13.05,5.82 L13.22,5.49 L13.46,5.19 L13.77,4.94 L14.13,4.76 L14.53,4.66 L14.94,4.65 L15.37,4.73 L15.77,4.90 L16.14,5.15 L16.44,5.49 L16.68,5.89 L16.82,6.34 L16.86,6.83 L16.81,7.31 L16.64,7.79 L16.37,8.22 L16.01,8.59 L15.57,8.89 L15.07,9.08 L14.58,9.17 L8.10,9.16 L1.60,9.15 L1.07,9.29 L0.69,9.67 L0.55,10.20 L0.69,10.72 L1.08,11.11 Z M4.40,16.65 L10.90,16.64 L17.38,16.63 L17.87,16.72 L18.37,16.91 L18.81,17.21 L19.17,17.58 L19.44,18.01 L19.61,18.49 L19.66,18.97 L19.62,19.46 L19.48,19.91 L19.24,20.31 L18.94,20.65 L18.57,20.90 L18.17,21.07 L17.74,21.15 L17.33,21.14 L16.93,21.04 L16.57,20.86 L16.26,20.61 L16.02,20.31 L15.85,19.98 L15.76,19.62 L15.75,19.27 L15.82,18.92 L15.99,18.53 L16.06,18.10 L15.91,17.70 L15.57,17.42 L15.14,17.35 L14.73,17.50 L14.46,17.84 L14.20,18.40 L14.05,19.10 L14.05,19.83 L14.20,20.55 L14.52,21.23 L14.98,21.85 L15.57,22.35 L16.27,22.72 L17.04,22.94 L17.85,22.99 L18.67,22.86 L19.45,22.56 L20.16,22.08 L20.76,21.46 L21.22,20.71 L21.51,19.87 L21.62,18.98 L21.53,18.07 L21.25,17.19 L20.77,16.37 L20.13,15.67 L19.34,15.12 L18.44,14.75 L17.42,14.57 L10.90,14.56 L4.40,14.55 L3.88,14.69 L3.49,15.07 L3.35,15.60 L3.49,16.12 L3.88,16.51 Z", "KeywordWindfury"),
        ["MEGA_WINDFURY"] = new("F1 M1.60,11.85 L8.10,11.84 L14.62,11.83 L15.64,11.65 L16.54,11.28 L17.33,10.73 L17.97,10.03 L18.45,9.21 L18.73,8.33 L18.82,7.42 L18.71,6.53 L18.42,5.69 L17.96,4.94 L17.36,4.32 L16.65,3.84 L15.87,3.54 L15.05,3.41 L14.24,3.46 L13.47,3.68 L12.77,4.05 L12.18,4.55 L11.72,5.17 L11.40,5.85 L11.25,6.57 L11.25,7.30 L11.40,8 L11.66,8.56 L11.93,8.90 L12.34,9.05 L12.77,8.98 L13.11,8.70 L13.26,8.30 L13.19,7.87 L13.02,7.48 L12.95,7.13 L12.96,6.78 L13.05,6.42 L13.22,6.09 L13.46,5.79 L13.77,5.54 L14.13,5.36 L14.53,5.26 L14.94,5.25 L15.37,5.33 L15.77,5.50 L16.14,5.75 L16.44,6.09 L16.68,6.49 L16.82,6.94 L16.86,7.43 L16.81,7.91 L16.64,8.39 L16.37,8.82 L16.01,9.19 L15.57,9.49 L15.07,9.68 L14.58,9.77 L8.10,9.76 L1.60,9.75 L1.07,9.89 L0.69,10.27 L0.55,10.80 L0.69,11.32 L1.08,11.71 Z M4.40,17.25 L10.90,17.24 L17.38,17.23 L17.87,17.32 L18.37,17.51 L18.81,17.81 L19.17,18.18 L19.44,18.61 L19.61,19.09 L19.66,19.57 L19.62,20.06 L19.48,20.51 L19.24,20.91 L18.94,21.25 L18.57,21.50 L18.17,21.67 L17.74,21.75 L17.33,21.74 L16.93,21.64 L16.57,21.46 L16.26,21.21 L16.02,20.91 L15.85,20.58 L15.76,20.22 L15.75,19.87 L15.82,19.52 L15.99,19.13 L16.06,18.70 L15.91,18.30 L15.57,18.02 L15.14,17.95 L14.73,18.10 L14.46,18.44 L14.20,19 L14.05,19.70 L14.05,20.43 L14.20,21.15 L14.52,21.83 L14.98,22.45 L15.57,22.95 L16.27,23.32 L17.04,23.54 L17.85,23.59 L18.67,23.46 L19.45,23.16 L20.16,22.68 L20.76,22.06 L21.22,21.31 L21.51,20.47 L21.62,19.58 L21.53,18.67 L21.25,17.79 L20.77,16.97 L20.13,16.27 L19.34,15.72 L18.44,15.35 L17.42,15.17 L10.90,15.16 L4.40,15.15 L3.88,15.29 L3.49,15.67 L3.35,16.20 L3.49,16.72 L3.88,17.11 Z M5.20,0.30 L5.51,1.42 L5.98,2.38 L6.62,3.18 L7.42,3.82 L8.38,4.29 L9.50,4.60 L8.38,4.91 L7.42,5.38 L6.62,6.02 L5.98,6.82 L5.51,7.78 L5.20,8.90 L4.89,7.78 L4.42,6.82 L3.78,6.02 L2.98,5.38 L2.02,4.91 L0.90,4.60 L2.02,4.29 L2.98,3.82 L3.78,3.18 L4.42,2.38 L4.89,1.42 Z", "KeywordWindfury"),
        ["STEALTH"] = new("F1 M12,0.65 A1.35,1.35 0 1 1 12,3.35 A1.35,1.35 0 1 1 12,0.65 Z M16.3,1.99 A1.35,1.35 0 1 1 16.3,4.69 A1.35,1.35 0 1 1 16.3,1.99 Z M19.45,5.65 A1.35,1.35 0 1 1 19.45,8.35 A1.35,1.35 0 1 1 19.45,5.65 Z M20.6,10.65 A1.35,1.35 0 1 1 20.6,13.35 A1.35,1.35 0 1 1 20.6,10.65 Z M19.45,15.65 A1.35,1.35 0 1 1 19.45,18.35 A1.35,1.35 0 1 1 19.45,15.65 Z M16.3,19.31 A1.35,1.35 0 1 1 16.3,22.01 A1.35,1.35 0 1 1 16.3,19.31 Z M12,20.65 A1.35,1.35 0 1 1 12,23.35 A1.35,1.35 0 1 1 12,20.65 Z M7.7,19.31 A1.35,1.35 0 1 1 7.7,22.01 A1.35,1.35 0 1 1 7.7,19.31 Z M4.55,15.65 A1.35,1.35 0 1 1 4.55,18.35 A1.35,1.35 0 1 1 4.55,15.65 Z M3.4,10.65 A1.35,1.35 0 1 1 3.4,13.35 A1.35,1.35 0 1 1 3.4,10.65 Z M4.55,5.65 A1.35,1.35 0 1 1 4.55,8.35 A1.35,1.35 0 1 1 4.55,5.65 Z M7.7,1.99 A1.35,1.35 0 1 1 7.7,4.69 A1.35,1.35 0 1 1 7.7,1.99 Z", "KeywordStealth"),
    };

    /// <summary>Every tribe of <see cref="Races.ById"/> but ALL, then <see cref="Mixed"/>.</summary>
    public static IReadOnlyList<string> Tribes { get; } =
        [.. Races.ById.Values.Where(r => !string.Equals(r, "ALL", StringComparison.Ordinal)).Order(StringComparer.Ordinal), Mixed];

    /// <summary>The keywords of <c>BgMinion.Keywords</c> and MEGA_WINDFURY.</summary>
    public static IReadOnlyList<string> Keywords { get; } =
        ["TAUNT", "DIVINE_SHIELD", "POISONOUS", "VENOMOUS", "REBORN", "WINDFURY", "MEGA_WINDFURY", "STEALTH"];

    /// <summary>The tribe's emblem (a <see cref="Races.ById"/> name, <see cref="Mixed"/> or ALL); null for an unknown key.</summary>
    public static TribeEmblemShape? Tribe(string? key) => key is not null && TribeShapes.TryGetValue(key, out var shape) ? shape : null;

    /// <summary>The keyword's shape (a GameTag name: TAUNT, DIVINE_SHIELD...); null for an unknown key.</summary>
    public static BgIconShape? Keyword(string? key) => key is not null && KeywordShapes.TryGetValue(key, out var shape) ? shape : null;

    /// <summary>A tavern tier the shield shows: 1 to <see cref="MaxTier"/>.</summary>
    public static bool IsTier(int tier) => tier is >= 1 and <= MaxTier;

    /// <summary>How far the absent cross's ends lie from the emblem's centre along each axis.</summary>
    public static double AbsentCrossReach(double size) => (0.5 - AbsentCrossInset) * size;

    /// <summary>The absent cross's stroke on an emblem <paramref name="size"/> across (under it a dark one 2 wider).</summary>
    public static double AbsentCrossStroke(double size) => Math.Max(2, size * AbsentCrossWidth);

    /// <summary>The emblem <paramref name="size"/> units across: the rim 1 below 24, 1.5 below 40, 2 from 40.</summary>
    public static EmblemMetrics Emblem(double size)
    {
        var rim = size < 24 ? 1 : size < 40 ? 1.5 : 2;
        var radius = (size - rim) / 2;
        return new(rim, radius, 2 * radius * SymbolShare);
    }

    /// <summary>
    /// The scale and offset that fit a symbol whose bounds are <paramref name="left"/>, <paramref name="top"/>,
    /// <paramref name="width"/> x <paramref name="height"/> into a square <paramref name="side"/> across with its middle on
    /// (<paramref name="x"/>, <paramref name="y"/>): a point p of the symbol lands on p * scale + offset.
    /// </summary>
    public static (double Scale, double OffsetX, double OffsetY) PlaceSymbol(double left, double top, double width, double height, double side, double x, double y)
    {
        var scale = side / Math.Max(width, height);
        return (scale, x - ((left + (width / 2)) * scale), y - ((top + (height / 2)) * scale));
    }

    /// <summary>The width of the tier shield <paramref name="height"/> units high.</summary>
    public static double TierWidth(double height) => Math.Round(height * TierPictureAspect);

    /// <summary>The tier medal's metrics for <paramref name="size"/> (design section 1.3).</summary>
    public static TierMarkMetrics Mark(TierMarkSize size) => size switch
    {
        TierMarkSize.Large => new(56, "FontSizeStat", 20, 136, 44, 40, 16, "FontSizeStat", "FontSizeBody"),
        TierMarkSize.Medium => new(40, "FontSizeSubhead", 16, 96, 32, 32, 12, "FontSizeSubhead", "FontSizeLabel"),
        _ => new(22, "FontSizeLabel", 0, 0, 0, 0, 0, "FontSizeLabel", "FontSizeLabel"),
    };

    private static TribeEmblemShape Pictured(string name, string symbol) => new("tribe-" + name.ToLowerInvariant(), symbol, "Tribe" + name);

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
