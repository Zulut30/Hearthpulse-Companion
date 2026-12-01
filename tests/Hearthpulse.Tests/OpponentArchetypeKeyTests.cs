using Hearthpulse.Core;
using Hearthpulse.Core.Accounts;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Constructed;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.GameStats;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Stats;
using Hearthpulse.UI.Main;

namespace Hearthpulse.Tests;

/// <summary>
/// The opponent's archetype of a history row is its English HSGuru key whatever the interface language, and so is what
/// the game record (<c>oarch</c>) and the profile event (<c>opponentArchetype</c>) carry. The pages show it, and an older
/// row's Russian label, in the interface language and count it by the key; archetypes of one label carry their English name.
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
    public void A_saved_key_is_shown_in_the_interface_language_and_so_is_an_old_label_of_one_archetype()
    {
        var game = Opponent("k", "PRIEST", "Control Priest");
        var old = game with { OpponentArchetype = "Контроль Жрец" };
        // Archmage Paladin's and Pure Paladin's: no telling which, so it stays as saved.
        var shared = game with { OpponentClass = "PALADIN", OpponentArchetype = "Чистый Паладин" };
        try
        {
            Loc.Instance.SetLanguage(Loc.Russian);
            Shows("Контроль Жрец", game);
            Shows("Контроль Жрец", old);
            Shows("Чистый Паладин", shared);

            Loc.Instance.SetLanguage(Loc.English);
            Shows("Control Priest", game);
            Shows("Control Priest", old);
            Shows("Чистый Паладин", shared);
        }
        finally
        {
            Loc.Instance.SetLanguage(Loc.English);
        }

        // The deck page's matchup and the match page's header.
        static void Shows(string expected, GameRecord g)
        {
            Assert.Equal(expected, DeckDetails.OpponentArchetype(g, null));
            Assert.Equal(expected, Header(g));
        }
    }

    [Theory]
    [InlineData(Loc.Russian, "Контроль Жрец", "Чистый Паладин (Archmage Paladin)")]
    [InlineData(Loc.English, "Control Priest", "Archmage Paladin")]
    public void Deck_page_matchups_without_stats_count_an_archetype_once_however_its_games_saved_it(string language, string priest, string paladin)
    {
        // Older games hold the label their Russian stats gave (for Archmage Paladin, beside Pure Paladin, the "label (name)"
        // form), newer ones the key: one row per archetype.
        IReadOnlyList<GameRecord> games =
        [
            Opponent("o1", "PRIEST", "Контроль Жрец"),
            Opponent("o2", "PRIEST", "Контроль Жрец"),
            Opponent("n1", "PRIEST", "Control Priest") with { Result = "Loss" },
            Opponent("o3", "PALADIN", "Чистый Паладин (Archmage Paladin)"),
            Opponent("n2", "PALADIN", "Archmage Paladin") with { Result = "Loss" },
        ];
        try
        {
            Loc.Instance.SetLanguage(language);
            var rows = DeckDetails.ByOpponentArchetype(games, null);

            Assert.Equal([(priest, new WinLoss(3, 2, 1)), (paladin, new WinLoss(2, 1, 1))], rows.Select(r => (r.Archetype!, r.Record)));
            Assert.Equal(["o1", "o2", "n1"], DeckDetails.Filter(games, rows[0].Key, null).Select(g => g.Key));
            Assert.Equal(["o3", "n2"], DeckDetails.Filter(games, rows[1].Key, null).Select(g => g.Key));
        }
        finally
        {
            Loc.Instance.SetLanguage(Loc.English);
        }
    }

    [Fact]
    public void Deck_page_matchups_without_stats_keep_archetypes_of_one_label_apart()
    {
        // Archmage and Pure Paladin are both «Чистый Паладин» in Russian, Mug and Zee Shaman both «Граб'Зи Шаман»; an older
        // game that saved the bare label may be either and keeps a row of its own.
        IReadOnlyList<GameRecord> games =
        [
            Opponent("a", "PALADIN", "Archmage Paladin"),
            Opponent("p", "PALADIN", "Pure Paladin"),
            Opponent("o", "PALADIN", "Чистый Паладин"),
            Opponent("m", "SHAMAN", "Mug Shaman"),
            Opponent("z", "SHAMAN", "Zee Shaman"),
        ];
        try
        {
            foreach (var (language, names) in new[]
            {
                (Loc.Russian, new[] { "Чистый Паладин (Archmage Paladin)", "Чистый Паладин (Pure Paladin)", "Чистый Паладин", "Граб'Зи Шаман (Mug Shaman)", "Граб'Зи Шаман (Zee Shaman)" }),
                (Loc.English, new[] { "Archmage Paladin", "Pure Paladin", "Чистый Паладин", "Mug Shaman", "Zee Shaman" }),
            })
            {
                Loc.Instance.SetLanguage(language);
                var rows = DeckDetails.ByOpponentArchetype(games, null);

                Assert.Equal(names, rows.Select(r => r.Archetype));
                Assert.Equal(games.Select(g => g.Key), rows.Select(r => Assert.Single(DeckDetails.Filter(games, r.Key, null)).Key));
            }
        }
        finally
        {
            Loc.Instance.SetLanguage(Loc.English);
        }
    }

    [Fact]
    public async Task The_match_header_and_the_history_card_tell_archetypes_of_one_label_apart()
    {
        // A History card shows the archetype its replay file's header saved (an Imported or Saved file): lists read
        // games without it.
        string[] saved = ["Archmage Paladin", "Pure Paladin", "Чистый Паладин"];
        var root = TestDataFolder.Scratch("hp-archetype-labels");
        var files = new ReplayLibrary(new ReplayStore(Path.Combine(root, "replays")), Path.Combine(root, "saved"), Path.Combine(root, "imported"));
        Directory.CreateDirectory(files.Imported.Directory);
        for (var i = 0; i < saved.Length; i++)
        {
            ReplayImportTests.Write(Path.Combine(files.Imported.Directory, FormattableString.Invariant($"2026112812000{i}-labels00000{i}.hpr")),
                ReplayImportTests.Constructed(summary: ReplayImportTests.ConstructedSummary with { OpponentArchetype = saved[i] }));
        }

        try
        {
            Loc.Instance.SetLanguage(Loc.Russian);
            string[] russian = ["Чистый Паладин (Archmage Paladin)", "Чистый Паладин (Pure Paladin)", "Чистый Паладин"];
            Assert.Equal(russian, saved.Select(s => Header(Opponent("k", "PALADIN", s))));

            var vm = new MainViewModel(HistoryStore.InMemory(), new AppSettings(), TestDataFolder.App) { LibraryFiles = files };
            await vm.RefreshAsync();
            await vm.LibraryIdleAsync();
            vm.Library.SetTab.Execute("Imported");
            await vm.LibraryIdleAsync();
            Assert.Equal(russian.Order(StringComparer.Ordinal), vm.Library.Cards.Select(c => c.OpponentArchetype).Order(StringComparer.Ordinal));

            Loc.Instance.SetLanguage(Loc.English);
            Assert.Equal(saved, saved.Select(s => Header(Opponent("k", "PALADIN", s))));
        }
        finally
        {
            Loc.Instance.SetLanguage(Loc.English);
            TestDataFolder.TryDelete(root);
        }
    }

    [Fact]
    public void The_downloaded_names_give_the_key_of_a_label_only_they_have_and_mark_one_they_share()
    {
        var names = ArchetypeTranslations.Parse("""
            {"items": [{"name_en": "Quiet Test Mage", "name_ru": "Тихий тестовый маг"}, {"name_en": "No Hand Hunter", "name_ru": "Фейс Охотник"}]}
            """);

        // A label only the list has: an older game of it joins the newer ones on the pages.
        Assert.Null(ArchetypeNames.KeyOf("Тихий тестовый маг"));
        Assert.Equal("Quiet Test Mage", names.KeyOf("Тихий тестовый маг"));
        Assert.Equal("No Hand Hunter", names.KeyOf("Фейс Охотник (No Hand Hunter)"));
        // A label the site gives Face Hunter stays Face Hunter's (review m1, a stated limit), as when it is sent.
        Assert.Equal("Face Hunter", names.KeyOf("Фейс Охотник"));
        Assert.Equal(ArchetypeNames.KeyOf("Фейс Охотник"), names.KeyOf("Фейс Охотник"));

        try
        {
            Loc.Instance.SetLanguage(Loc.Russian);
            Assert.Equal("Тихий тестовый маг", names.DisplaySaved("Тихий тестовый маг"));
            Assert.Equal("Тихий тестовый маг", names.DisplaySaved("Quiet Test Mage"));
            // The list labels No Hand Hunter as the site labels Face Hunter: the list's name carries its English name, the
            // site's keeps its label (marking it for every retired name the list labels alike would mark most archetypes).
            Assert.Equal("Фейс Охотник (No Hand Hunter)", names.DisplaySaved("No Hand Hunter"));
            Assert.Equal("Фейс Охотник", names.DisplaySaved("Face Hunter"));
        }
        finally
        {
            Loc.Instance.SetLanguage(Loc.English);
        }
    }

    private static GameRecord Opponent(string key, string opponentClass, string archetype) => new()
    {
        Key = key,
        Mode = "Ranked",
        GameType = "GT_RANKED",
        Format = "FT_STANDARD",
        Result = "Win",
        OpponentClass = opponentClass,
        OpponentArchetype = archetype,
    };

    /// <summary>The opponent's deck in the match page's header.</summary>
    private static string Header(GameRecord game) =>
        MatchPage.Load(game, (string?)null, CardDb.Empty, null).Header.Facts.Single(f => f.Label == Loc.T("Match.Fact.OpponentDeck")).Value;
}
