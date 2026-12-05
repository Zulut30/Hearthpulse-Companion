using Hearthpulse.Core.Cards;

namespace Hearthpulse.Core.Battlegrounds;

/// <summary>What a Battlegrounds minion token marks, bottom up as TokenGeometry draws them.</summary>
[Flags]
public enum FaceMarks
{
    None = 0,
    Taunt = 1 << 0,
    DivineShield = 1 << 1,
    Windfury = 1 << 2,
    MegaWindfury = 1 << 3,   // when set, Windfury is not
    Reborn = 1 << 4,
    Poisonous = 1 << 5,
    Venomous = 1 << 6,       // when Poisonous is set, Venomous is not
    Stealth = 1 << 7,
    Deathrattle = 1 << 8,    // the card's printed DEATHRATTLE mechanic
}

/// <summary>How a stat number is coloured: as printed, above the card's base, or damaged (health only).</summary>
public enum StatTone { Plain, Buffed, Damaged }

/// <summary>A Battlegrounds minion as its token draws it.</summary>
public sealed record MinionFace(string CardId, int Attack, int Health, bool Golden) : IImmutableView
{
    public static MinionFace None { get; } = new(string.Empty, 0, 0, false);

    public bool Shown => CardId.Length > 0;

    /// <summary>The card's printed attack; -1 when the card is not in CardDb.</summary>
    public int BaseAttack { get; init; } = -1;

    /// <summary>The card's printed health; -1 when the card is not in CardDb.</summary>
    public int BaseHealth { get; init; } = -1;

    public bool Damaged { get; init; }

    public FaceMarks Marks { get; init; }

    /// <summary>Tavern tier on the token's shield, 0 for none.</summary>
    public int Tier { get; init; }

    public bool Has(FaceMarks mark) => (Marks & mark) == mark;

    public StatTone AttackTone => BaseAttack >= 0 && Attack > BaseAttack ? StatTone.Buffed : StatTone.Plain;

    public StatTone HealthTone => Damaged ? StatTone.Damaged
        : BaseHealth >= 0 && Health > BaseHealth ? StatTone.Buffed : StatTone.Plain;
}

public static class MinionFaces
{
    /// <summary>
    /// Base stats and printed Deathrattle from <paramref name="cards"/>, added to <paramref name="marks"/>. A golden
    /// minion under its normal card's id is measured against the golden card (its BattlegroundsPremiumDbfId), or twice
    /// the normal card's stats when that card is not in <paramref name="cards"/>; a card missing from it has no base.
    /// </summary>
    public static MinionFace Build(CardDb cards, string cardId, int attack, int health, bool golden,
        FaceMarks marks, bool damaged = false, int tier = 0)
    {
        ArgumentNullException.ThrowIfNull(cards);
        var card = cards.Get(cardId);
        var (baseAttack, baseHealth) = card switch
        {
            null => (-1, -1),
            { BattlegroundsPremiumDbfId: > 0 } when golden => cards.Get(card.BattlegroundsPremiumDbfId) is { } premium
                ? (premium.Attack, premium.Health)
                : (card.Attack * 2, card.Health * 2),
            _ => (card.Attack, card.Health),
        };
        if (card is not null && card.Mechanics.Contains("DEATHRATTLE", StringComparer.Ordinal))
        {
            marks |= FaceMarks.Deathrattle;
        }

        return new MinionFace(cardId, attack, health, golden)
        {
            BaseAttack = baseAttack,
            BaseHealth = baseHealth,
            Damaged = damaged,
            Marks = Exclusive(marks),
            Tier = tier,
        };
    }

    /// <summary>GameTag names (TAUNT, DIVINE_SHIELD, WINDFURY, MEGA_WINDFURY, REBORN, POISONOUS, VENOMOUS, STEALTH) to marks; unknown names ignored.</summary>
    public static FaceMarks MarksOf(IEnumerable<string> tags)
    {
        ArgumentNullException.ThrowIfNull(tags);
        var marks = FaceMarks.None;
        foreach (var tag in tags)
        {
            marks |= tag switch
            {
                "TAUNT" => FaceMarks.Taunt,
                "DIVINE_SHIELD" => FaceMarks.DivineShield,
                "WINDFURY" => FaceMarks.Windfury,
                "MEGA_WINDFURY" => FaceMarks.MegaWindfury,
                "REBORN" => FaceMarks.Reborn,
                "POISONOUS" => FaceMarks.Poisonous,
                "VENOMOUS" => FaceMarks.Venomous,
                "STEALTH" => FaceMarks.Stealth,
                _ => FaceMarks.None,
            };
        }

        return Exclusive(marks);
    }

    // The game shows one wind and one poison: Mega-Windfury over Windfury, Poisonous over Venomous.
    private static FaceMarks Exclusive(FaceMarks marks)
    {
        if ((marks & FaceMarks.MegaWindfury) != 0)
        {
            marks &= ~FaceMarks.Windfury;
        }

        if ((marks & FaceMarks.Poisonous) != 0)
        {
            marks &= ~FaceMarks.Venomous;
        }

        return marks;
    }
}
