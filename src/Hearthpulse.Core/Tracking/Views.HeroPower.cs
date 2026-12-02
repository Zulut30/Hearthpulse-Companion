namespace Hearthpulse.Core.Tracking;

/// <summary>
/// One press of the player's own hero power in the tavern: the Battlegrounds round (as in <see cref="TierStep"/>) and the
/// hero power's card id. A press is the PLAY block of a hero power the local player controls, outside combat; a passive
/// hero power, or one that goes off by itself (start of turn, start of combat), opens no PLAY block and is not one.
/// </summary>
public sealed record BgHeroPower(int Turn, string CardId);
