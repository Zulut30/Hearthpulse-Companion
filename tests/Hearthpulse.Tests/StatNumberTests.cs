using System.Globalization;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Tests;

/// <summary>
/// The stat badges of a Battlegrounds minion token: whole numbers up to 9999, then at most four signs with the language's
/// short suffix, rounded down; the decimal sign is the number culture's.
/// </summary>
[Collection(nameof(GlobalLanguage))]
public sealed class StatNumberTests
{
    [Theory]
    [InlineData(0L, "0", "0")]
    [InlineData(9L, "9", "9")]
    [InlineData(99L, "99", "99")]
    [InlineData(999L, "999", "999")]
    [InlineData(9_999L, "9999", "9999")]
    [InlineData(10_000L, "10K", "10К")]
    [InlineData(12_345L, "12K", "12К")]
    [InlineData(99_999L, "99K", "99К")]
    [InlineData(999_999L, "999K", "999К")]
    [InlineData(1_000_000L, "1M", "1М")]
    [InlineData(1_234_567L, "1.2M", "1,2М")]
    [InlineData(1_999_999L, "1.9M", "1,9М")]
    [InlineData(12_345_678L, "12M", "12М")]
    [InlineData(2_147_483_647L, "2.1B", "2,1Б")]
    [InlineData(-5L, "-5", "-5")]
    [InlineData(-12_345L, "-12K", "-12К")]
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
