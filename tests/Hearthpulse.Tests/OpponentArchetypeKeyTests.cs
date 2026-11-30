using Hearthpulse.Core.Accounts;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Constructed;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.GameStats;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Stats;

namespace Hearthpulse.Tests;

/// <summary>
/// The opponent's archetype of a history row is its English HSGuru key whatever the interface language, and so is what
/// the game record (<c>oarch</c>) and the profile event (<c>opponentArchetype</c>) carry; the pages show it in the
/// interface language. A row saved earlier with a Russian label shows as before.
/// </summary>
[Collection(nameof(GlobalLanguage))]
public sealed class OpponentArchetypeKeyTests
{
    /// <summary>Community stats as the Russian interface loads them: the shown name is Russian, the key HSGuru's.</summary>
    private static ConstructedMeta RussianMeta() => new("standard", "all", "past_week", DateTime.UtcNow, 10_000,
        [new MetaArchetype(1, "Control Priest", "Контроль Жрец", "PRIEST", 1000, 520, 0.52, 0.05, 0, 0, 0, 0, ["PRIEST_X", "PRIEST_Y", "PRIEST_Z"], [])], []);

    [Fact]
    public void A_game_under_the_russian_interface_is_saved_and_sent_with_the_english_key()
    {
        Loc.Instance.SetLanguage(Loc.Russian);
        try
        {
            var record = DeckPageTests.ParseRanked(RussianMeta()).Record;

            Assert.Equal("Control Priest", record.OpponentArchetype);
            var history = HistoryStore.InMemory();
            Assert.True(history.Add(record));
            Assert.Equal("Control Priest", history.Game(record.Key)!.OpponentArchetype);
            Assert.Equal("Control Priest", (string?)GameStatsRecord.Build(record, "id", null, null, null, null)!["oarch"]);
            Assert.Equal("Control Priest", (string?)ProfileEvents.ForGame(record)!.Payload["opponentArchetype"]);
        }
        finally
        {
            Loc.Instance.SetLanguage(Loc.English);
        }
    }

    [Fact]
    public void A_saved_key_is_shown_in_the_interface_language_and_an_old_label_as_before()
    {
        var game = new GameRecord { Key = "k", Mode = "Ranked", GameType = "GT_RANKED", Format = "FT_STANDARD", OpponentClass = "PRIEST", OpponentArchetype = "Control Priest" };
        var old = game with { OpponentArchetype = "Контроль Жрец" };
        try
        {
            Loc.Instance.SetLanguage(Loc.Russian);
            Shows("Контроль Жрец", game);
            Shows("Контроль Жрец", old);

            Loc.Instance.SetLanguage(Loc.English);
            Shows("Control Priest", game);
            Shows("Контроль Жрец", old);
        }
        finally
        {
            Loc.Instance.SetLanguage(Loc.English);
        }

        // The deck page's matchup and the match page's header.
        static void Shows(string expected, GameRecord g)
        {
            Assert.Equal(expected, DeckDetails.OpponentArchetype(g, null));
            Assert.Equal(expected, MatchPage.Load(g, (string?)null, CardDb.Empty, null).Header.Facts.Single(f => f.Label == Loc.T("Match.Fact.OpponentDeck")).Value);
        }
    }
}
