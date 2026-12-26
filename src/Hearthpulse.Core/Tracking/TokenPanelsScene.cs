using Hearthpulse.Core.Arena;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Constructed;

namespace Hearthpulse.Core.Tracking;

/// <summary>One frame of <see cref="TokenPanelsScene"/>.</summary>
/// <param name="Snapshot">The state at a moment: the turn clock runs from it.</param>
/// <param name="Open">The panels whose details are open (<see cref="AppSettings.OpenDetails"/>).</param>
public sealed record TokenPanelsFrame(string Name, Func<DateTime, LiveSnapshot> Snapshot, IReadOnlyList<string> Open, double Scale = 1, int Width = 1920, DeckStyle Style = DeckStyle.List);

/// <summary>
/// <c>HEARTHPULSE_RENDER_ONLY=tokens</c>: a made-up game with every Constructed panel at once (both decks, the likely archetype
/// and deck, the graveyard, the turn timers), the ladder session in the menus and the Arena draft, with the details closed and
/// open, on 16:9 and 4:3 and on a large overlay; <c>tokens-crowded</c> adds the counters of <see cref="CrowdedScene"/>. No logs needed.
/// </summary>
public static class TokenPanelsScene
{
    private static readonly string[] InGame = ["opponent-archetype", "graveyard"];

    private static readonly string[] Draft = ["arena-draft"];

    public static IReadOnlyList<TokenPanelsFrame> Frames(CardDb cards, ConstructedMeta? meta, ArenaMeta arena)
    {
        Func<DateTime, LiveSnapshot> Game(bool rope) => now => LiveSnapshot.Empty with
        {
            Scene = "GAMEPLAY", HearthstoneRunning = true, InGame = true, GameType = "GT_RANKED",
            Constructed = WidgetScene.InGame(DeckLooksScene.Build(cards, string.Empty), meta, cards, now, rope) with
            {
                Graveyard = GraveyardView.Sample(cards),
                OpponentDeck = LikelyDeckView.Sample(cards),
            },
        };
        Func<DateTime, LiveSnapshot> Crowded(bool rope) => now => Game(rope)(now) is { Constructed: { } view } game ? game with { Constructed = CrowdedScene.With(view, cards) } : LiveSnapshot.Empty;
        Func<DateTime, LiveSnapshot> Pick(ArenaDraftView view) => _ => LiveSnapshot.Empty with { Scene = "DRAFT", HearthstoneRunning = true, ArenaDraft = view };
        var card = Pick(ArenaDraftScene.CardPick(arena, cards));
        return
        [
            new("tokens-game", Game(rope: true), []),
            new("tokens-game-open", Game(rope: false), InGame),
            new("tokens-game-tiles", Game(rope: true), [], Style: DeckStyle.Tiles),
            new("tokens-game-capsules", Game(rope: true), [], Style: DeckStyle.Capsules),
            new("tokens-game-4x3", Game(rope: true), [], Width: 1440),
            new("tokens-game-4x3-open", Game(rope: false), InGame, Width: 1440),
            new("tokens-game-s16", Game(rope: true), InGame, 1.6),
            new("tokens-crowded", Crowded(rope: true), []),
            new("tokens-crowded-open", Crowded(rope: false), InGame),
            new("tokens-crowded-4x3", Crowded(rope: true), [], Width: 1440),
            new("tokens-crowded-s16", Crowded(rope: true), [], 1.6),
            new("tokens-crowded-4x3-s16", Crowded(rope: true), [], 1.6, 1440),
            new("tokens-crowded-4x3-s16-open", Crowded(rope: false), InGame, 1.6, 1440),
            new("tokens-ladder", now => LiveSnapshot.Empty with { Scene = "HUB", HearthstoneRunning = true, Ladder = WidgetScene.Ladder(now) }, []),
            new("tokens-arena", card, []),
            new("tokens-arena-open", card, Draft),
            new("tokens-arena-tiles", card, [], Style: DeckStyle.Tiles),
            new("tokens-arena-hero", Pick(ArenaDraftScene.HeroPick(arena, cards)), Draft),
            new("tokens-arena-4x3", card, [], Width: 1440),
        ];
    }
}
