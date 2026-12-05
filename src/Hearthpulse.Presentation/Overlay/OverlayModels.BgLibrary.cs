using Hearthpulse.Core;
#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// The head band of a group in the Library's flat list (<c>OverlayViewModel.BrowserLines</c>): its tribe's emblem or the
/// pin, title and count of lines. <see cref="First"/> has no gap above it. Values only, so an unchanged head stays.
/// </summary>
public sealed record BrowserHead(string Title, string Tribe, bool Pinned, int Count, bool First) : IImmutableView
{
    public bool HasTribe => Tribe.Length > 0;
}

/// <summary>
/// A minion or tavern spell under its group's head in the Library's flat list. <see cref="GroupIndex"/> keeps a pinned
/// minion's line apart from its line in its tribe's group: a virtualizing list needs no two lines equal.
/// </summary>
public sealed record BrowserLine(BrowserCard Card, int GroupIndex) : IImmutableView;
