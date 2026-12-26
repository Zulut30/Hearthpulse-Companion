using System.Net;
using System.Security.Authentication;
using System.Text;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI.Main;
using Microsoft.Extensions.Time.Testing;

namespace Hearthpulse.Tests;

/// <summary>The hsbg.cards supplement (second data source) parsing and merge rules.</summary>
public sealed class BgCardsTests
{
    private const string Single = """
        {"data":{"id":64038,"slug":"sellemental","name":"Sellemental","image":"/cards/sellemental.webp","imageGold":"/cards/sellemental_g.webp","text":"When you sell this, get a 3/3 Elemental.","attack":3,"health":3,"manaCost":0,"tier":2,"cardType":"minion","minionType":"Elemental","minionTypes":["Elemental"],"keywords":[],"keywordIds":[],"isHero":false,"isHeroSkin":false,"isQuest":false,"isReward":false,"isDuosOnly":false,"isTimewarped":false,"childIds":[],"parentId":120800,"pool":true,"categories":["tavern"],"externalId":"BGS_115","dbfIdGold":64041}}
        """;

    [Fact]
    public void Parses_single_card_response()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Single));
        var db = BgCardDb.Parse(stream);

        var card = db.Get("BGS_115");
        Assert.NotNull(card);
        Assert.Equal(64038, card!.Id);
        Assert.Equal(2, card.TechLevel);
        Assert.True(card.IsMinion);
        Assert.True(card.IsPoolCard);
        Assert.Equal(64041, card.GoldenDbfId);
        Assert.Equal(120800, card.ParentId);
        Assert.Equal("https://hsbg.cards/cards/sellemental.webp", db.ImageUrl("BGS_115"));
        Assert.Equal("https://hsbg.cards/cards/sellemental_g.webp", db.ImageUrl("BGS_115", golden: true));
    }

    [Fact]
    public void Bulk_page_keeps_valid_cards_and_marks_tokens_out_of_the_pool()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("""
            {"data":[
                {"id":1,"externalId":"","name":"No id","tier":1,"cardType":"minion","categories":["tavern"]},
                {"id":2,"externalId":"TOKEN_1","name":"Token","tier":1,"cardType":"minion","categories":["token"]},
                {"id":3,"externalId":"SPELL_1","name":"A Spell","tier":2,"cardType":"spell","categories":["tavern"]},
                "junk"
            ],"pagination":{"total":4,"limit":100,"offset":0,"nextOffset":4}}
            """));
        var db = BgCardDb.Parse(stream);

        Assert.Equal(2, db.Count);
        Assert.True(db.Get("SPELL_1")!.IsSpell);
        Assert.True(db.Get("SPELL_1")!.IsPoolCard);
        Assert.False(db.Get("TOKEN_1")!.IsPoolCard);
    }

    [Fact]
    public void Supplement_fills_missing_fields_on_known_cards()
    {
        var cards = ParseCards("""
            [ { "id": "BGS_115", "dbfId": 64038, "name": "Sellemental", "type": "MINION" } ]
            """);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Single));
        var db = BgCardDb.Parse(stream);

        cards = CardDb.ApplySupplement(cards, db);

        var card = Assert.Single(cards);
        Assert.Equal(2, card.TechLevel);
        Assert.True(card.IsBattlegroundsPoolMinion);
        Assert.Equal("ELEMENTAL", Assert.Single(card.Races));
        Assert.Equal(64041, card.BattlegroundsPremiumDbfId);
    }

    [Fact]
    public void Supplement_adds_current_patch_pool_cards_missing_from_hearthstonejson()
    {
        var cards = ParseCards("""
            [ { "id": "OLD_CARD", "dbfId": 1, "name": "Old", "type": "MINION", "techLevel": 1 } ]
            """);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("""
            {"data":[
                {"id":70000,"externalId":"NEW_MINION","name":"Brand New","text":"Shiny.","manaCost":0,"attack":4,"health":4,"tier":3,"cardType":"minion","minionTypes":["Murloc","Beast"],"keywords":["Divine Shield"],"tierX":0,"pool":true,"categories":["tavern"],"dbfIdGold":70001,"isTimewarped":false},
                {"id":70002,"externalId":"NEW_TOKEN","name":"Brand Token","tier":3,"cardType":"minion","pool":true,"categories":["token"]},
                {"id":70003,"externalId":"TIMEWARPED","name":"Warped","tier":3,"cardType":"minion","pool":true,"categories":["tavern"],"isTimewarped":true}
            ]}
            """));
        var db = BgCardDb.Parse(stream);

        cards = CardDb.ApplySupplement(cards, db);

        Assert.Equal(2, cards.Count);
        var card = Assert.Single(cards, c => c.Id == "NEW_MINION");
        Assert.True(card.IsBattlegroundsPoolMinion);
        Assert.Equal(3, card.TechLevel);
        Assert.Equal(70001, card.BattlegroundsPremiumDbfId);
        Assert.Contains("DIVINE_SHIELD", card.Mechanics);
        Assert.Contains("MURLOC", card.Races);
        Assert.DoesNotContain(cards, c => c.Id is "NEW_TOKEN" or "TIMEWARPED");
    }

    private static List<Card> ParseCards(string json)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return CardDb.ParseList(stream);
    }

    // The only test that loads the cached supplement file; the answers it gets are ones hsbg.cards could send.
    [Theory]
    [InlineData("[]")]
    [InlineData("""{"data":[{"id":3,"externalId":"SPELL_1","name":"A Spell","tier":2,"cardType":"spell","categories":["tavern"]}],"pagination":null}""")]
    [InlineData("""{"data":[{"id":3,"externalId":"SPELL_1","name":"A Spell","tier":2,"cardType":"spell","categories":["tavern"]}],"pagination":{"total":1.5,"nextOffset":1e12}}""")]
    public async Task An_odd_answer_from_hsbg_cards_does_not_throw(string answer)
    {
        ForgetSupplement();
        using var http = new HttpClient(new Answer(answer));

        var db = await BgCardDb.LoadAsync(http);

        Assert.NotNull(db);
    }

    /// <summary>
    /// The site presents another site's certificate (the owner's log, 25.12.2026): the kept copy serves, the player sees
    /// why, and the site is asked an hour later, then two, four and at most a day later, not at every start.
    /// </summary>
    [Fact]
    public async Task A_site_that_cannot_be_used_leaves_the_kept_copy_and_is_asked_less_and_less()
    {
        ForgetSupplement();
        var time = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var good = new HttpClient(new Answer("""{"data":[{"id":3,"externalId":"SPELL_1","name":"A Spell","tier":2,"cardType":"spell","categories":["tavern"]}]}"""));
        var fresh = await BgCardDb.LoadAsync(good, time);
        Assert.False(fresh.Source!.Unavailable);
        Assert.NotNull(fresh.Source.CopyDate);

        var site = new WrongCertificate();
        using var http = new HttpClient(site);
        time.Advance(TimeSpan.FromHours(13));
        foreach (var pause in new[] { 1, 2, 4, 8, 16, 24, 24 })
        {
            var asked = site.Requests;
            var db = await BgCardDb.LoadAsync(http, time);
            Assert.Equal(asked + 1, site.Requests);
            Assert.True(db.Source!.Unavailable);
            Assert.Equal(fresh.Source.CopyDate, db.Source.CopyDate);
            Assert.NotNull(db.Get("SPELL_1"));

            time.Advance(TimeSpan.FromHours(pause) - TimeSpan.FromMinutes(1));
            Assert.True((await BgCardDb.LoadAsync(http, time)).Source!.Unavailable);
            Assert.Equal(asked + 1, site.Requests);
            time.Advance(TimeSpan.FromMinutes(1));
        }

        Assert.False((await BgCardDb.LoadAsync(good, time)).Source!.Unavailable);
        ForgetSupplement();
    }

    [Fact]
    public async Task Without_a_copy_the_failed_site_leaves_an_empty_supplement()
    {
        ForgetSupplement();
        using var http = new HttpClient(new WrongCertificate());

        var db = await BgCardDb.LoadAsync(http);

        Assert.Equal(0, db.Count);
        Assert.Equal(new BgCardSourceState(null, Unavailable: true), db.Source);
        ForgetSupplement();
    }

    [Fact]
    public void The_data_status_says_which_copy_of_the_card_list_is_in_use()
    {
        var copy = new DateTime(2026, 12, 22, 0, 17, 0, DateTimeKind.Utc);

        Assert.Empty(MainViewModel.BgCardRows(null));
        var kept = Assert.Single(MainViewModel.BgCardRows(new BgCardSourceState(copy, Unavailable: true)));
        Assert.Equal((Loc.F("Source.Health.Date", copy.ToLocalTime()), Loc.T("Source.Health.BgCards.Copy"), true), (kept.Date, kept.State, kept.Attention));
        var none = Assert.Single(MainViewModel.BgCardRows(new BgCardSourceState(null, Unavailable: true)));
        Assert.Equal((Loc.T("Source.Health.BgCards.NoCopy"), true), (none.State, none.Attention));
        var fine = Assert.Single(MainViewModel.BgCardRows(new BgCardSourceState(copy, Unavailable: false)));
        Assert.Equal((Loc.T("Source.Health.State.Fresh"), false), (fine.State, fine.Attention));
    }

    private static void ForgetSupplement()
    {
        Directory.CreateDirectory(AppPaths.Cache);
        File.Delete(Path.Combine(AppPaths.Cache, "bgcards.hsbg.json.gz"));
        File.Delete(Path.Combine(AppPaths.Cache, "bgcards.hsbg.retry.json"));
    }

    private sealed class WrongCertificate : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            throw new HttpRequestException("The SSL connection could not be established, see inner exception.",
                new AuthenticationException("The remote certificate is invalid according to the validation procedure: RemoteCertificateNameMismatch"));
        }
    }

    private sealed class Answer(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
    }
}
