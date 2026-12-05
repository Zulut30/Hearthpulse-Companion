using Hearthpulse.Core.Battlegrounds;
#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>What a Battlegrounds minion token draws, bottom up (<see cref="TokenGeometry.PartsOf"/>).</summary>
public enum TokenPart
{
    TauntShield,
    Portrait,
    StealthMist,
    Frame,
    GoldenFrame,
    RebornRing,
    ShieldBubble,
    WindGusts,
    MegaGusts,
    DeathrattleMark,
    TierShield,
    AttackGem,
    HealthDrop,
    PoisonVial,
    VenomVial,
}

/// <summary>A box in the token's cell, in units.</summary>
public readonly record struct TokenBox(double X, double Y, double Width, double Height);

/// <summary>
/// A Battlegrounds minion as the game draws it on the board, in an 88 x 120 unit cell (any size of that aspect scales it).
/// The boxes are the ones tools/bgtokens/cut_keyword_effects.py prints for the pictures it cuts (Assets/BgKeywords); the
/// portrait follows buildbgframe: the art fills the frame's slot plus <see cref="ApertureMargin"/>, centred at 0.50 / 0.46,
/// and the slot's mask (the slot grown 2 frame pixels) cuts it.
/// </summary>
public static class TokenGeometry
{
    public const double Width = 88;

    public const double Height = 120;

    /// <summary>The frame's slot, the bounds of its flood fill (frame pixels / 3): the script's --masks prints them.</summary>
    public static readonly TokenBox Aperture = new(46 / 3.0, 70 / 3.0, 172 / 3.0, 233 / 3.0);

    /// <summary>The golden frame's slot: the same metal turned gold, so the same slot.</summary>
    public static readonly TokenBox GoldenAperture = new(46 / 3.0, 70 / 3.0, 172 / 3.0, 233 / 3.0);

    /// <summary>How far the art runs past the slot on each side, units (buildbgframe's 3 frame pixels).</summary>
    public const double ApertureMargin = 1;

    /// <summary>Where the art sits on the source picture: centred across, a little above the middle down.</summary>
    public const double ArtCentreX = 0.50;

    public const double ArtCentreY = 0.46;

    public static readonly TokenBox Cell = new(0, 0, Width, Height);

    public static readonly TokenBox Attack = new(7.74, 73.88, 25.57, 27.19);

    public static readonly TokenBox Health = new(56.35, 65.70, 22.28, 33.28);

    /// <summary>The tier shield's canvas: the shield 27 high from the top, tier 7's last star hanging below it.</summary>
    public static readonly TokenBox Tier = new(31.39, -0.08, 25.21, 29.60);

    public static readonly TokenBox Vial = new(37.75, 102.10, 12.5, 16.8);

    /// <summary>The Deathrattle mark on the frame's lower rim, centred on (44, 107); the poison vial takes its place.</summary>
    public static readonly TokenBox Deathrattle = new(36, 101.12, 16, 11.75);

    /// <summary>Where the attack and health numbers are centred: the gem's middle and the drop's round part.</summary>
    public static readonly (double X, double Y) AttackNumber = (23.0, 89.6);

    public static readonly (double X, double Y) HealthNumber = (66.4, 89.2);

    /// <summary>The dark outline round a number, as the game draws it.</summary>
    public const double NumberOutline = 2.6;

    /// <summary>The outline's width at <paramref name="scale"/> (token height / 120): never under 2 pixels on screen.</summary>
    public static double NumberOutlineAt(double scale) => scale > 0 ? Math.Max(NumberOutline, 2 / scale) : NumberOutline;

    /// <summary>The theme brush a number of <paramref name="tone"/> is filled with.</summary>
    public static string BrushKey(StatTone tone) => tone switch
    {
        StatTone.Buffed => "KeywordStatBuffed",
        StatTone.Damaged => "KeywordStatDamaged",
        _ => "KeywordStatPlain",
    };

    public const string OutlineKey = "KeywordStatOutline";

    public static TokenBox ApertureOf(bool golden) => golden ? GoldenAperture : Aperture;

    /// <summary>Where the portrait is drawn: the slot plus <see cref="ApertureMargin"/> each side.</summary>
    public static TokenBox PortraitBox(bool golden)
    {
        var slot = ApertureOf(golden);
        return new(slot.X - ApertureMargin, slot.Y - ApertureMargin, slot.Width + (2 * ApertureMargin), slot.Height + (2 * ApertureMargin));
    }

    /// <summary>
    /// The part of an art picture of <paramref name="artWidth"/> x <paramref name="artHeight"/> (already without its white
    /// margins) that fills <see cref="PortraitBox"/>: scaled to fill, centred at <see cref="ArtCentreX"/> /
    /// <see cref="ArtCentreY"/>, in the art's own units, never past its edges.
    /// </summary>
    public static TokenBox ArtSource(double artWidth, double artHeight, bool golden)
    {
        var target = PortraitBox(golden);
        var zoom = Math.Max(target.Width / artWidth, target.Height / artHeight);
        var width = target.Width / zoom;
        var height = target.Height / zoom;
        return new((artWidth - width) * ArtCentreX, (artHeight - height) * ArtCentreY, width, height);
    }

    /// <summary>The widest a number may be: past it (four signs, "2.1B") it shrinks rather than leave its gem.</summary>
    public const double NumberMaxWidth = 21;

    /// <summary>Windfury's gust round each side of the frame (the game animates it; the wiki has no picture of it).</summary>
    public const string WindGust = "M26.7,105.2 L25.0,103.6 L23.6,102.0 L22.0,100.3 L20.7,98.6 L19.2,96.8 L18.0,94.8 L16.9,92.9 L15.7,90.9 L14.7,88.7 L13.8,86.4 L12.9,84.3 L12.1,81.9 L11.5,79.5 L10.9,77.1 L10.5,74.7 L10.1,72.2 L9.8,69.7 L9.7,67.2 L9.6,64.7 L9.6,62.2 L9.8,59.7 L10.0,57.3 L10.3,54.8 L10.7,52.7 L10.7,52.2 L10.9,51.5 L11.2,51.1 L11.7,50.6 L12.3,50.4 L13.1,50.3 L13.7,50.5 L14.3,51.0 L14.8,51.7 L15.0,52.5 L15.0,53.4 L14.6,54.3 L14.0,55.0 L13.1,55.3 L12.0,55.3 L11.0,54.6 L10.1,55.9 L11.2,57.1 L13.0,57.7 L14.9,57.6 L16.7,56.5 L17.9,55.0 L18.6,52.8 L18.6,50.5 L17.9,48.4 L16.6,46.4 L14.8,45.1 L12.7,44.4 L10.5,44.4 L8.3,45.2 L6.4,46.4 L4.8,48.4 L3.7,50.8 L3.4,53.8 L3.2,56.7 L3.1,59.5 L3.2,62.3 L3.3,65.1 L3.6,67.9 L4.0,70.6 L4.5,73.5 L5.1,76.1 L5.8,78.7 L6.7,81.3 L7.6,83.8 L8.6,86.3 L9.9,88.7 L11.1,91.0 L12.4,93.1 L13.9,95.2 L15.3,97.2 L17.0,99.0 L18.6,100.7 L20.4,102.3 L22.1,103.8 L24.1,105.1 L26.1,106.1 Z M61.3,18.8 L63.0,20.4 L64.4,22.0 L66.0,23.7 L67.3,25.4 L68.8,27.2 L70.0,29.2 L71.1,31.1 L72.3,33.1 L73.3,35.3 L74.2,37.6 L75.1,39.7 L75.9,42.1 L76.5,44.5 L77.1,46.9 L77.5,49.3 L77.9,51.8 L78.2,54.3 L78.3,56.8 L78.4,59.3 L78.4,61.8 L78.2,64.3 L78.0,66.7 L77.7,69.2 L77.3,71.3 L77.3,71.8 L77.1,72.5 L76.8,72.9 L76.3,73.4 L75.7,73.6 L74.9,73.7 L74.3,73.5 L73.7,73.0 L73.2,72.3 L73.0,71.5 L73.0,70.6 L73.4,69.7 L74.0,69.0 L74.9,68.7 L76.0,68.7 L77.0,69.4 L77.9,68.1 L76.8,66.9 L75.0,66.3 L73.1,66.4 L71.3,67.5 L70.1,69.0 L69.4,71.2 L69.4,73.5 L70.1,75.6 L71.4,77.6 L73.2,78.9 L75.4,79.6 L77.5,79.6 L79.7,78.8 L81.6,77.6 L83.2,75.6 L84.3,73.2 L84.6,70.2 L84.8,67.3 L84.9,64.5 L84.8,61.7 L84.7,58.9 L84.4,56.1 L84.0,53.4 L83.5,50.5 L82.9,47.9 L82.2,45.3 L81.3,42.7 L80.4,40.2 L79.4,37.7 L78.1,35.3 L76.9,33.0 L75.6,30.9 L74.1,28.8 L72.7,26.8 L71.0,25.0 L69.4,23.3 L67.6,21.7 L65.9,20.2 L63.9,18.9 L61.9,17.9 Z";

    /// <summary>Mega-Windfury's thin streak outside each gust.</summary>
    public const string WindStreak = "M22.4,107.0 L20.7,105.2 L18.9,103.2 L17.3,101.2 L15.6,99.1 L14.2,96.9 L12.9,94.6 L11.5,92.1 L10.4,89.6 L9.2,87.0 L8.3,84.4 L7.5,81.7 L6.8,78.9 L6.2,76.1 L5.6,73.2 L5.3,70.3 L5.0,67.5 L4.9,64.5 L4.9,61.5 L5.1,58.6 L5.4,55.8 L5.7,52.9 L6.3,50.1 L6.1,47.0 L5.7,43.8 L5.1,43.6 L3.4,46.2 L1.9,49.1 L1.4,52.1 L1.1,55.3 L1.0,58.4 L1.0,61.5 L1.1,64.6 L1.3,67.8 L1.7,70.9 L2.2,73.9 L2.9,76.9 L3.7,79.8 L4.6,82.8 L5.6,85.6 L6.8,88.4 L8.0,91.0 L9.5,93.5 L11.0,96.0 L12.5,98.2 L14.3,100.4 L16.1,102.4 L18.0,104.4 L20.0,106.1 L22.0,107.5 Z M65.6,17.0 L67.3,18.8 L69.1,20.8 L70.7,22.8 L72.4,24.9 L73.8,27.1 L75.1,29.4 L76.5,31.9 L77.6,34.4 L78.8,37.0 L79.7,39.6 L80.5,42.3 L81.2,45.1 L81.8,47.9 L82.4,50.8 L82.7,53.7 L83.0,56.5 L83.1,59.5 L83.1,62.5 L82.9,65.4 L82.6,68.2 L82.3,71.1 L81.7,73.9 L81.9,77.0 L82.3,80.2 L82.9,80.4 L84.6,77.8 L86.1,74.9 L86.6,71.9 L86.9,68.7 L87.0,65.6 L87.0,62.5 L86.9,59.4 L86.7,56.2 L86.3,53.1 L85.8,50.1 L85.1,47.1 L84.3,44.2 L83.4,41.2 L82.4,38.4 L81.2,35.6 L80.0,33.0 L78.5,30.5 L77.0,28.0 L75.5,25.8 L73.7,23.6 L71.9,21.6 L70.0,19.6 L68.0,17.9 L66.0,16.5 Z";

    /// <summary>The font size of a number (units): smaller as it grows longer.</summary>
    public static double NumberSize(string text) => text.Length switch
    {
        <= 1 => 15,
        2 => 14,
        3 => 11.5,
        _ => 9.5,
    };

    /// <summary>
    /// The parts to draw, bottom up: Taunt's shield behind the portrait, the mist over it, the frame, the keyword effects,
    /// the Deathrattle mark (the poison vial takes its place), the tier shield and the stats.
    /// </summary>
    public static IReadOnlyList<TokenPart> PartsOf(MinionFace face)
    {
        ArgumentNullException.ThrowIfNull(face);
        var parts = new List<TokenPart>(12);
        if (face.Has(FaceMarks.Taunt))
        {
            parts.Add(TokenPart.TauntShield);
        }

        parts.Add(TokenPart.Portrait);
        if (face.Has(FaceMarks.Stealth))
        {
            parts.Add(TokenPart.StealthMist);
        }

        parts.Add(face.Golden ? TokenPart.GoldenFrame : TokenPart.Frame);
        if (face.Has(FaceMarks.Reborn))
        {
            parts.Add(TokenPart.RebornRing);
        }

        if (face.Has(FaceMarks.DivineShield))
        {
            parts.Add(TokenPart.ShieldBubble);
        }

        if (face.Has(FaceMarks.MegaWindfury))
        {
            parts.Add(TokenPart.MegaGusts);
        }
        else if (face.Has(FaceMarks.Windfury))
        {
            parts.Add(TokenPart.WindGusts);
        }

        var poison = face.Has(FaceMarks.Poisonous) ? TokenPart.PoisonVial : face.Has(FaceMarks.Venomous) ? TokenPart.VenomVial : (TokenPart?)null;
        if (poison is null && face.Has(FaceMarks.Deathrattle))
        {
            parts.Add(TokenPart.DeathrattleMark);
        }

        if (face.Tier is >= 1 and <= 7)
        {
            parts.Add(TokenPart.TierShield);
        }

        parts.Add(TokenPart.AttackGem);
        parts.Add(TokenPart.HealthDrop);
        if (poison is { } vial)
        {
            parts.Add(vial);
        }

        return parts;
    }
}
