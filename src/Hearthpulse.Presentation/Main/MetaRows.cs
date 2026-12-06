using Hearthpulse.Core;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>One choice of a segment bar built from data (the mulligan rank, the Collection and Achievements filters).</summary>
public sealed record MetaChoice(string Key, string Label, bool Selected) : IImmutableView;
