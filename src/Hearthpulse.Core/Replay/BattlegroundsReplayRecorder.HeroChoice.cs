using System.Globalization;
using Hearthpulse.Core.Power;

namespace Hearthpulse.Core.Replay;

/// <summary>
/// The hero choice's reroll tokens (<c>H</c> lines, <c>docs/match-replay.md</c>). Tags as the 2026-12-05..08 logs print
/// them; a reroll is a CHANGE_ENTITY of the option, after our BACON_NUM_PAID_REROLLS_USED went up.
/// </summary>
public sealed partial class BattlegroundsReplayRecorder
{
    // Game entity: the lobby lets us reroll offered heroes, each at most this many times.
    private const string HeroRerollActive = "BACON_MULLIGAN_HERO_REROLL_ACTIVE";
    private const string RerollsPerHero = "BACON_NUM_MAX_REROLL_PER_HERO";

    // Our player: hero rerolls used in this game (0 before the first).
    private const string RerollsUsed = "BACON_NUM_PAID_REROLLS_USED";

    // An offered hero: the times its slot was rerolled, and locked (shown, not to be picked).
    private const string SlotRerolls = "BACON_NUM_MULLIGAN_REFRESH_USED";
    private const string LockedHero = "BACON_LOCKED_MULLIGAN_HERO";

    // The H line last written for each slot of the open hero choice.
    private readonly Dictionary<int, string> _heroSlots = new();

    /// <summary>
    /// Writes each slot of our open hero choice whose hero or reroll token changed since its last <c>H</c> line: when the
    /// choice is offered, when an option is rerolled (its CHANGE_ENTITY) and at the pick. Nothing in a lobby without hero
    /// rerolls or locked heroes: no token on screen.
    /// </summary>
    private void WriteHeroSlots(GameState game, OpenChoice choice)
    {
        if (choice.Type != "MULLIGAN")
        {
            return;
        }

        var options = choice.Options.Where(o => o.CardId.Length > 0).ToList();
        var rerolls = game.GameEntity?.GetInt(HeroRerollActive) == 1;
        if (!rerolls && !options.Exists(o => o.GetInt(LockedHero) == 1))
        {
            return;
        }

        var perHero = rerolls ? game.GameEntity!.GetInt(RerollsPerHero) : 0;
        var used = Math.Clamp(game.LocalPlayerEntity?.GetInt(RerollsUsed) ?? 0, 0, 99);
        for (var slot = 1; slot <= options.Count; slot++)
        {
            var option = options[slot - 1];
            var left = Math.Clamp(perHero - option.GetInt(SlotRerolls), 0, 99);
            var line = string.Create(CultureInfo.InvariantCulture, $"H {slot} {option.CardId} {left} {used} {(option.GetInt(LockedHero) == 1 ? 1 : 0)}");
            if (_heroSlots.GetValueOrDefault(slot) != line)
            {
                _heroSlots[slot] = line;
                Pending(line);
            }
        }
    }
}
