using System.Globalization;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Tests;

/// <summary>
/// The stat numbers of a Battlegrounds minion token (AC4 of TASK-2026-12-05-bg-board-tokens): whole up to 999, then at most
/// four signs with the language's suffix (English k / M / B, Russian Cyrillic к / М / Б), rounded to the nearest (halves up,
/// in decimal), a carry moving up a unit; the decimal sign is the number culture's.
/// </summary>
[Collection(nameof(GlobalLanguage))]
public sealed class StatNumberTests
{
    [Theory]
    [InlineData(0L, "0", "0")]
    [InlineData(9L, "9", "9")]
    [InlineData(999L, "999", "999")]
    [InlineData(1_000L, "1k", "1к")]
    [InlineData(1_383L, "1.4k", "1,4к")]
    [InlineData(1_950L, "2k", "2к")]
    [InlineData(9_449L, "9.4k", "9,4к")]
    [InlineData(9_960L, "10k", "10к")]
    [InlineData(9_999L, "10k", "10к")]
    [InlineData(12_345L, "12k", "12к")]
    [InlineData(12_500L, "13k", "13к")]
    [InlineData(999_499L, "999k", "999к")]
    [InlineData(999_500L, "1M", "1М")]
    [InlineData(999_999L, "1M", "1М")]
    [InlineData(1_234_567L, "1.2M", "1,2М")]
    [InlineData(999_500_000L, "1B", "1Б")]
    [InlineData(2_147_483_647L, "2.1B", "2,1Б")]
    [InlineData(-5L, "-5", "-5")]
    [InlineData(-1_383L, "-1.4k", "-1,4к")]
    public void Short_keeps_a_badge_to_four_signs(long value, string english, string russian)
    {
        Assert.Equal(english, In(Loc.English, "en-US", () => StatNumber.Short(value)));
        Assert.Equal(russian, In(Loc.Russian, "ru-RU", () => StatNumber.Short(value)));
    }

    [Fact]
    public void Short_never_throws_on_the_extremes()
    {
        var all = In(Loc.English, "en-US", () => new[] { long.MinValue, int.MinValue, long.MaxValue, int.MaxValue }.Select(StatNumber.Short).ToList());
        Assert.All(all, text => Assert.False(string.IsNullOrEmpty(text)));
        Assert.Equal("-2.1B", all[1]);
    }

    [Fact]
    public void A_token_keeps_the_whole_number_in_words()
    {
        var token = In(Loc.English, "en-US", () => new LobbyMinion("BG_X", "Brann", 1_234_567, int.MaxValue, false, 5));
        Assert.Equal(("1.2M", "2.1B"), In(Loc.English, "en-US", () => (token.AttackText, token.HealthText)));
        Assert.Equal("Brann, 1234567/2147483647", In(Loc.English, "en-US", () => token.Spoken));
    }

    /// <summary>The replay library's final board writes its badges by the same rule.</summary>
    [Theory]
    [InlineData(1_383, "1.4k", "1,4к")]
    [InlineData(1_950, "2k", "2к")]
    [InlineData(int.MaxValue, "2.1B", "2,1Б")]
    public void The_library_board_uses_the_same_rule(int value, string english, string russian)
    {
        var minion = new Hearthpulse.UI.Main.Match.LibraryMinion("m", "s", false, false, false, "tip", value, 1);
        Assert.Equal(english, In(Loc.English, "en-US", () => minion.Attack));
        Assert.Equal(russian, In(Loc.Russian, "ru-RU", () => minion.Attack));
    }

    private static T In<T>(string language, string culture, Func<T> read)
    {
        var (before, beforeCulture) = (Loc.Instance.Language, CultureInfo.CurrentCulture);
        Loc.Instance.SetLanguage(language);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            return read();
        }
        finally
        {
            CultureInfo.CurrentCulture = beforeCulture;
            Loc.Instance.SetLanguage(before);
        }
    }
}
