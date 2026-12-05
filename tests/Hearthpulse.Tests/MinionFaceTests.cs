using System.Text;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;

namespace Hearthpulse.Tests;

/// <summary>
/// The Battlegrounds token's data (<see cref="MinionFace"/>): stat tones against the card's base, the golden base,
/// the printed Deathrattle and the keyword marks, as <see cref="MinionFaces"/> builds them from open card data.
/// </summary>
public sealed class MinionFaceTests
{
    // BGS_071 3/2 and its golden card 6/4; BG19_010 has a Deathrattle and a golden dbf missing from the data.
    private static readonly CardDb Cards = CardDb.Parse("enUS", new MemoryStream(Encoding.UTF8.GetBytes("""
        [
          {"id":"BGS_071","dbfId":1001,"name":"Deflect-o-Bot","attack":3,"health":2,"type":"MINION","techLevel":3,"battlegroundsPremiumDbfId":1002},
          {"id":"TB_BaconUps_123","dbfId":1002,"name":"Deflect-o-Bot","attack":6,"health":4,"type":"MINION","techLevel":3,"battlegroundsNormalDbfId":1001},
          {"id":"BG_ZERO","dbfId":1004,"name":"Dozy Whelp","attack":0,"health":3,"type":"MINION","techLevel":1},
          {"id":"BG19_010","dbfId":1003,"name":"Sinrunner Blanchy","attack":3,"health":3,"type":"MINION","techLevel":4,"mechanics":["DEATHRATTLE","REBORN"],"battlegroundsPremiumDbfId":9999}
        ]
        """)));

    [Fact]
    public void Stats_above_the_card_s_base_are_buffed()
    {
        var face = MinionFaces.Build(Cards, "BGS_071", 574, 527, false, FaceMarks.None);

        Assert.Equal((3, 2), (face.BaseAttack, face.BaseHealth));
        Assert.Equal((StatTone.Buffed, StatTone.Buffed), (face.AttackTone, face.HealthTone));
    }

    [Fact]
    public void A_printed_zero_attack_is_a_base_too()
    {
        var face = MinionFaces.Build(Cards, "BG_ZERO", 2, 3, false, FaceMarks.None);

        Assert.Equal((StatTone.Buffed, StatTone.Plain), (face.AttackTone, face.HealthTone));
    }

    [Theory]
    [InlineData(3, 2)]
    [InlineData(1, 1)]
    public void Stats_equal_to_or_below_the_base_are_plain(int attack, int health)
    {
        var face = MinionFaces.Build(Cards, "BGS_071", attack, health, false, FaceMarks.None);

        Assert.Equal((StatTone.Plain, StatTone.Plain), (face.AttackTone, face.HealthTone));
    }

    [Fact]
    public void A_golden_minion_under_its_normal_id_is_measured_against_the_golden_card()
    {
        var printed = MinionFaces.Build(Cards, "BGS_071", 6, 4, true, FaceMarks.None);
        var buffed = MinionFaces.Build(Cards, "BGS_071", 7, 5, true, FaceMarks.None);

        Assert.Equal((6, 4), (printed.BaseAttack, printed.BaseHealth));
        Assert.Equal((StatTone.Plain, StatTone.Plain), (printed.AttackTone, printed.HealthTone));
        Assert.Equal((StatTone.Buffed, StatTone.Buffed), (buffed.AttackTone, buffed.HealthTone));
    }

    [Fact]
    public void A_golden_minion_under_the_golden_card_s_id_takes_that_card_s_stats()
    {
        var face = MinionFaces.Build(Cards, "TB_BaconUps_123", 6, 5, true, FaceMarks.None);

        Assert.Equal((6, 4), (face.BaseAttack, face.BaseHealth));
        Assert.Equal((StatTone.Plain, StatTone.Buffed), (face.AttackTone, face.HealthTone));
    }

    [Fact]
    public void A_golden_minion_whose_golden_card_is_missing_doubles_the_normal_card()
    {
        var face = MinionFaces.Build(Cards, "BG19_010", 6, 7, true, FaceMarks.None);

        Assert.Equal((6, 6), (face.BaseAttack, face.BaseHealth));
        Assert.Equal((StatTone.Plain, StatTone.Buffed), (face.AttackTone, face.HealthTone));
    }

    [Fact]
    public void A_card_missing_from_the_data_has_no_base_and_plain_stats()
    {
        var face = MinionFaces.Build(Cards, "BG99_NEW", 50, 50, false, FaceMarks.None);

        Assert.Equal((-1, -1), (face.BaseAttack, face.BaseHealth));
        Assert.Equal((StatTone.Plain, StatTone.Plain), (face.AttackTone, face.HealthTone));
        Assert.False(face.Has(FaceMarks.Deathrattle));
        Assert.True(face.Shown);
    }

    [Theory]
    [InlineData(10, 527)]
    [InlineData(1, 1)]
    public void Damaged_health_is_red_over_buffed_and_leaves_the_attack_alone(int attack, int health)
    {
        var face = MinionFaces.Build(Cards, "BGS_071", attack, health, false, FaceMarks.None, damaged: true);

        Assert.Equal(StatTone.Damaged, face.HealthTone);
        Assert.Equal(attack > 3 ? StatTone.Buffed : StatTone.Plain, face.AttackTone);
    }

    [Fact]
    public void Damaged_on_a_card_missing_from_the_data_is_still_red()
    {
        Assert.Equal(StatTone.Damaged, MinionFaces.Build(Cards, "BG99_NEW", 1, 1, false, FaceMarks.None, damaged: true).HealthTone);
    }

    [Fact]
    public void The_printed_deathrattle_comes_from_the_card_data()
    {
        var blanchy = MinionFaces.Build(Cards, "BG19_010", 3, 3, false, FaceMarks.Taunt);
        var golden = MinionFaces.Build(Cards, "BG19_010", 6, 6, true, FaceMarks.None);
        var bot = MinionFaces.Build(Cards, "BGS_071", 3, 2, false, FaceMarks.None);

        Assert.Equal(FaceMarks.Taunt | FaceMarks.Deathrattle, blanchy.Marks);
        Assert.True(golden.Has(FaceMarks.Deathrattle));
        Assert.Equal(FaceMarks.None, bot.Marks);
        // The card's other printed mechanics (REBORN here) are not marks: those come from the minion's own tags.
        Assert.False(blanchy.Has(FaceMarks.Reborn));
    }

    [Fact]
    public void Tag_names_map_to_marks_and_unknown_names_are_ignored()
    {
        Assert.Equal(
            FaceMarks.Taunt | FaceMarks.DivineShield | FaceMarks.Windfury | FaceMarks.Reborn | FaceMarks.Venomous | FaceMarks.Stealth,
            MinionFaces.MarksOf(["TAUNT", "DIVINE_SHIELD", "WINDFURY", "REBORN", "VENOMOUS", "STEALTH", "LIFESTEAL", "DEATHRATTLE", ""]));
        Assert.Equal(FaceMarks.None, MinionFaces.MarksOf([]));
    }

    [Fact]
    public void Mega_windfury_hides_windfury_and_poisonous_hides_venomous()
    {
        Assert.Equal(FaceMarks.MegaWindfury | FaceMarks.Poisonous,
            MinionFaces.MarksOf(["WINDFURY", "MEGA_WINDFURY", "VENOMOUS", "POISONOUS"]));
        Assert.Equal(FaceMarks.MegaWindfury | FaceMarks.Poisonous | FaceMarks.Deathrattle,
            MinionFaces.Build(Cards, "BG19_010", 3, 3, false, FaceMarks.Windfury | FaceMarks.MegaWindfury | FaceMarks.Venomous | FaceMarks.Poisonous).Marks);
    }

    [Fact]
    public void Build_keeps_the_identity_stats_damage_and_tier_it_was_given()
    {
        var face = MinionFaces.Build(Cards, "BGS_071", 4, 1, true, FaceMarks.Stealth, damaged: true, tier: 3);

        Assert.Equal(("BGS_071", 4, 1, true, true, 3), (face.CardId, face.Attack, face.Health, face.Golden, face.Damaged, face.Tier));
        Assert.Equal(FaceMarks.Stealth, face.Marks);
    }

    [Fact]
    public void The_empty_face_is_not_shown()
    {
        Assert.False(MinionFace.None.Shown);
        Assert.Equal((-1, -1, FaceMarks.None, 0), (MinionFace.None.BaseAttack, MinionFace.None.BaseHealth, MinionFace.None.Marks, MinionFace.None.Tier));
    }
}
