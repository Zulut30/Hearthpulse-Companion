using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// The "odds" panel: two rows, the win and loss shares with the share bar between them, then the damage both ways with
/// the tie share between; compact, the second row is the damage and the kill chances alone, numbers with glyphs. The
/// mark for odds that are not exact, a "≈" after the loss share: effects that did not run
/// (<see cref="CombatOdds.Unsimulated"/>), values the player cannot see or the client has not given yet that the fight
/// ran on an estimate of (<see cref="CombatOdds.Estimated"/>), or both. Its tooltip says which. The hero damage cap is a
/// glyph by the damage it cuts, only while the damage shown reaches it (<see cref="CapReached"/>).
/// </summary>
public sealed partial class OverlayViewModel
{
    private bool _oddsEstimated;
    private string _oddsEstimatedTip = string.Empty;
    private int _oddsFight;
    private bool _oddsFightOpen;
    private string _oddsTieShare = string.Empty;
    private string _oddsWinLine = string.Empty;
    private string _oddsLossLine = string.Empty;
    private string _oddsDealt = string.Empty;
    private string _oddsTaken = string.Empty;
    private bool _oddsCompactLine;
    private bool _oddsDealtCapped;
    private bool _oddsTakenCapped;
    private bool _oddsWinGap;
    private bool _oddsTieGap;

    /// <summary>Counts the fights whose odds arrived: on each new one the panel's bar grows in once (refinements do not).</summary>
    public int OddsFight { get => _oddsFight; private set => Set(ref _oddsFight, value); }

    /// <summary>The tie share under the bar ("Tie 34%").</summary>
    public string OddsTieShare { get => _oddsTieShare; private set => Set(ref _oddsTieShare, value); }

    /// <summary>Under the win share: the damage you deal ("You deal 8–16"), or "Win" when no fight is won.</summary>
    public string OddsWinLine { get => _oddsWinLine; private set => Set(ref _oddsWinLine, value); }

    /// <summary>Under the loss share: the damage you take ("You take 9–17"), or "Loss" when no fight is lost.</summary>
    public string OddsLossLine { get => _oddsLossLine; private set => Set(ref _oddsLossLine, value); }

    /// <summary>The damage you deal as numbers alone ("8–16"), empty without a won fight: the compact look's line.</summary>
    public string OddsDealt { get => _oddsDealt; private set => Set(ref _oddsDealt, value); }

    /// <summary>The damage you take as numbers alone (<see cref="OddsDealt"/>).</summary>
    public string OddsTaken { get => _oddsTaken; private set => Set(ref _oddsTaken, value); }

    /// <summary>
    /// The compact look has a line under the shares: damage or a kill chance either way. Without any the compact panel
    /// stays one row.
    /// </summary>
    public bool OddsCompactLine { get => _oddsCompactLine; private set => Set(ref _oddsCompactLine, value); }

    /// <summary>The hero damage cap cuts the damage you deal shown: the cap's glyph by it, the cap in its tooltip (<see cref="OddsNote"/>).</summary>
    public bool OddsDealtCapped { get => _oddsDealtCapped; private set => Set(ref _oddsDealtCapped, value); }

    /// <summary>The hero damage cap cuts the damage you take shown (<see cref="OddsDealtCapped"/>).</summary>
    public bool OddsTakenCapped { get => _oddsTakenCapped; private set => Set(ref _oddsTakenCapped, value); }

    /// <summary>A gap on the bar after the win share: it and a later share are both there.</summary>
    public bool OddsWinGap { get => _oddsWinGap; private set => Set(ref _oddsWinGap, value); }

    /// <summary>A gap on the bar after the tie share: it and the loss share are both there.</summary>
    public bool OddsTieGap { get => _oddsTieGap; private set => Set(ref _oddsTieGap, value); }

    /// <summary>
    /// The odds are not exact: some effects were not simulated or some inputs were estimated. The "≈" mark at the share
    /// bar's end.
    /// </summary>
    public bool OddsEstimated { get => _oddsEstimated; private set => Set(ref _oddsEstimated, value); }

    /// <summary>
    /// The mark's tooltip: how many effects were not simulated, then a line saying the odds include estimates and what was
    /// estimated, by name only. Never the value used: during the game the player may know only that something of the
    /// opponent's was estimated.
    /// </summary>
    public string OddsEstimatedTip { get => _oddsEstimatedTip; private set => Set(ref _oddsEstimatedTip, value); }

    /// <summary>The hero damage cap cuts the damage range shown: its upper end (8 fights in 10) reaches the cap.</summary>
    internal static bool CapReached(CombatOdds odds) => CapCuts(odds, odds.DamageTaken) || CapCuts(odds, odds.DamageDealt);

    private static bool CapCuts(CombatOdds odds, DamageSpread? damage) => odds.DamageCap > 0 && damage?.High >= odds.DamageCap;

    /// <summary>
    /// The panel from the fight's odds. Outside combat the panel is hidden, and the next odds open a new fight
    /// (<see cref="OddsFight"/>); a fight's refinements change the numbers in place.
    /// </summary>
    private void UpdateOdds(BattlegroundsView view)
    {
        if (view.CombatOdds is not { } odds)
        {
            _oddsFightOpen = false;
            return;
        }

        if (!_oddsFightOpen)
        {
            _oddsFightOpen = true;
            OddsFight++;
        }

        OddsWin = OddsPercent(odds.Win, odds.Runs);
        OddsTie = OddsPercent(odds.Tie, odds.Runs);
        OddsLoss = OddsPercent(odds.Loss, odds.Runs);
        OddsTieShare = Loc.F("Overlay.Odds.TieShare", OddsTie);
        SetOddsShares(odds.Win, odds.Tie, odds.Loss);
        OddsWinGap = odds.Win > 0 && (odds.Tie > 0 || odds.Loss > 0);
        OddsTieGap = odds.Tie > 0 && odds.Loss > 0;
        // The cap's glyph only by a range the hero damage cap cuts: a cap the damage never reaches says nothing (O-24).
        // Unsimulated effects are in the "≈" tooltip.
        OddsDealtCapped = CapCuts(odds, odds.DamageDealt);
        OddsTakenCapped = CapCuts(odds, odds.DamageTaken);
        OddsNote = CapReached(odds) ? Loc.F("Overlay.Odds.CapOnly", odds.DamageCap) : string.Empty;
        UpdateOddsEstimate(odds, view.CombatEstimates);

        // Damage as the range of 8 fights in 10 ("You deal 8–16"); without one the result's name, so colour is never the
        // only sign of which side is which.
        OddsDealt = CombatOddsText.Damage(odds.DamageDealt);
        OddsTaken = CombatOddsText.Damage(odds.DamageTaken);
        OddsDamageWin = OddsDealt.Length > 0 ? Loc.F("Overlay.Odds.DamageDealt", OddsDealt) : string.Empty;
        OddsDamageWinTip = CombatOddsText.DamageTip(odds.DamageDealt, dealt: true);
        OddsDamageLoss = OddsTaken.Length > 0 ? Loc.F("Overlay.Odds.DamageTaken", OddsTaken) : string.Empty;
        OddsDamageLossTip = CombatOddsText.DamageTip(odds.DamageTaken, dealt: false);
        OddsWinLine = OddsDamageWin.Length > 0 ? OddsDamageWin : Loc.T("Overlay.Odds.Win");
        OddsLossLine = OddsDamageLoss.Length > 0 ? OddsDamageLoss : Loc.T("Overlay.Odds.Loss");
        OddsLethal = odds.LethalTaken is > 0 and var lethal ? OddsPercent(lethal, odds.Runs) : string.Empty;
        OddsKill = odds.LethalDealt is > 0 and var kill ? OddsPercent(kill, odds.Runs) : string.Empty;
        LethalDanger = OddsLethal.Length > 0;
        OddsCompactLine = OddsDealt.Length > 0 || OddsTaken.Length > 0 || OddsKill.Length > 0 || LethalDanger;
    }

    private void UpdateOddsEstimate(CombatOdds odds, IReadOnlyList<EstimatedItem> estimates)
    {
        OddsEstimated = odds.Estimated > 0 || odds.Approximate;
        OddsEstimatedTip = OddsEstimated ? EstimatedTip(odds, estimates) : string.Empty;
    }

    /// <summary>
    /// The effects not simulated, then the header and one line per estimated input (two trinkets or both sides' lobby
    /// tribes make one line).
    /// </summary>
    private static string EstimatedTip(CombatOdds odds, IReadOnlyList<EstimatedItem> estimates)
    {
        var lines = new List<string>();
        if (odds.Approximate)
        {
            lines.Add(Loc.P("Overlay.Odds.Unsimulated", odds.Unsimulated));
        }

        if (odds.Estimated > 0)
        {
            lines.Add(Loc.T("Overlay.Odds.EstimatedTip"));
            lines.AddRange(estimates.Select(EstimateName).Distinct(StringComparer.Ordinal).Select(name => "• " + name));
        }

        return string.Join('\n', lines);
    }

    private static string EstimateName(EstimatedItem item) => item.Input switch
    {
        SimInputs.DeityStats => Loc.T("Overlay.Odds.Estimated.Deity"),
        SimInputs.BeetleStats => Loc.T("Overlay.Odds.Estimated.Beetles"),
        SimInputs.BloodGemBonus => Loc.T("Overlay.Odds.Estimated.BloodGems"),
        SimInputs.TavernSpellBonus => Loc.T("Overlay.Odds.Estimated.TavernSpells"),
        SimInputs.TrinketValue => Loc.T("Overlay.Odds.Estimated.Trinket"),
        SimInputs.LobbyTribes => Loc.T("Overlay.Odds.Estimated.LobbyTribes"),
        // A second board never seen is not in the odds at all: the line says so, not "last seen".
        SimInputs.DuosOpponentTeammate => Loc.T(SimInputs.IsUnseenBoard(item)
            ? "Overlay.Odds.Estimated.DuosOpponentTeammateUnseen" : "Overlay.Odds.Estimated.DuosOpponentTeammate"),
        SimInputs.DuosPartnerBoard => Loc.T(SimInputs.IsUnseenBoard(item)
            ? "Overlay.Odds.Estimated.DuosPartnerBoardUnseen" : "Overlay.Odds.Estimated.DuosPartnerBoard"),
        SimInputs.OpponentSecrets => Loc.T("Overlay.Odds.Estimated.OpponentSecrets"),
        SimInputs.ProgressLeft => Loc.T("Overlay.Odds.Estimated.ProgressLeft"),
        SimInputs.HeroPowerUsed => Loc.T("Overlay.Odds.Estimated.HeroPowerUsed"),
        _ => Loc.T("Overlay.Odds.Estimated.Other"),
    };
}
