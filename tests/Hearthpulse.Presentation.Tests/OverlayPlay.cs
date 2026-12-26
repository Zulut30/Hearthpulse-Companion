using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Constructed;
using Hearthpulse.Core.Secrets;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Presentation.Tests;

/// <summary>What both overlays are checked on in play: the fullest game (<see cref="CrowdedScene"/>) and the parts of the game's screen the overlay leaves alone.</summary>
internal static class OverlayPlay
{
    /// <summary>A box on a 1080 high screen.</summary>
    internal readonly record struct Box(double Left, double Top, double Right, double Bottom)
    {
        /// <summary>The boxes share more than a pixel of rounding.</summary>
        public bool Meets(Box other) => Left < other.Right - 1 && Right > other.Left + 1 && Top < other.Bottom - 1 && Bottom > other.Top + 1;

        public override string ToString() => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"[{Left:0} {Top:0} {Right:0} {Bottom:0}]");
    }

    /// <summary>16:9 and 4:3, the overlay at 1 and 1.6, the details closed and open, the numbers in the lists and apart from them.</summary>
    public static TheoryData<int, double, bool, DeckStyle> Screens()
    {
        var screens = new TheoryData<int, double, bool, DeckStyle>();
        foreach (var look in new[] { DeckStyle.List, DeckStyle.Capsules })
        {
            foreach (var width in new[] { 1920, 1440 })
            {
                foreach (var scale in new[] { 1.0, 1.6 })
                {
                    screens.Add(width, scale, false, look);
                    screens.Add(width, scale, true, look);
                }
            }
        }

        return screens;
    }

    public static Box EndTurn(double width) => new((width / 2) + 545, 448, (width / 2) + 665, 545);

    /// <summary>Points over a box, 10 apart.</summary>
    public static IEnumerable<(double X, double Y)> Over(Box box)
    {
        for (var x = box.Left + 1; x < box.Right; x += 10)
        {
            for (var y = box.Top + 1; y < box.Bottom; y += 10)
            {
                yield return (x, y);
            }
        }
    }

    public static AppSettings Settings(double scale, bool open, DeckStyle look = DeckStyle.List) => new()
    {
        OverlayScale = scale, DeckStyle = look, ShowGraveyard = true, ShowLikelyDeck = true, ShowTurnTimer = true, OpenDetails = open ? ["opponent-archetype", "graveyard"] : [],
    };

    /// <param name="secrets">The opponent has a Secret: the likely deck and the Graveyard share the room beside it.</param>
    public static LiveSnapshot Constructed(bool secrets = true)
    {
        var cards = Enumerable.Range(0, 32).Select(i => new DeckCardRow($"X_{i}", $"Исследовательница Света и Тьмы {i}", i / 3, i % 3, 2, "RARE", 0.1, false)).ToList();
        var view = DeckLooksScene.Build(CardDb.Empty, "Жрец тьмы") with
        {
            Deck = cards,
            OpponentPlayed = [.. Enumerable.Range(0, 21).Select(i => new PlayedCard($"P_{i}", $"Ледяная стрела {i}", i / 3, 1, 1 + i, false))],
            Secrets = !secrets ? null : new SecretsView([new SecretSlot(70, "MAGE", 3, 3, null, null, 1)], [new SecretRow("EX1_287", "EX1_287", "Антимагия", 3, "MAGE", 1, false, false)]),
            Graveyard = GraveyardView.Sample(CardDb.Empty),
            OpponentDeck = LikelyDeckView.Sample(CardDb.Empty),
        };
        return LiveSnapshot.Empty with
        {
            Scene = "GAMEPLAY", HearthstoneRunning = true, InGame = true, GameType = "GT_RANKED",
            Constructed = CrowdedScene.With(WidgetScene.InGame(view, null, CardDb.Empty, DateTime.Now, localRope: true), CardDb.Empty),
        };
    }

    /// <summary>Whether a card list still fits between the Secrets and the player's deck.</summary>
    public static bool FitsBesideSecrets(int width, double scale) => width == 1920 && scale == 1;

    /// <summary>The pairs of panels that lie on each other, or nothing; the capsules of one list overlap by design.</summary>
    public static string Meetings(IReadOnlyDictionary<string, Box> panels) => string.Join("; ",
        panels.SelectMany(a => panels.Where(b => string.CompareOrdinal(a.Key, b.Key) < 0 && !(a.Key.StartsWith("deck row", StringComparison.Ordinal) && b.Key.StartsWith("deck row", StringComparison.Ordinal)) && a.Value.Meets(b.Value)).Select(b => $"{a.Key} {a.Value} on {b.Key} {b.Value}")));
}
