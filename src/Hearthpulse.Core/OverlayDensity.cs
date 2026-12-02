namespace Hearthpulse.Core;

/// <summary>A density preset for the whole overlay (D5): one choice instead of the size slider and each panel's tag.</summary>
public enum OverlayDensityPreset
{
    /// <summary>Smaller panels with short card rows without art.</summary>
    Compact,

    /// <summary>The overlay as it starts.</summary>
    Normal,

    /// <summary>Larger panels, for a big or distant screen.</summary>
    Large,
}

/// <summary>
/// Overlay density presets (D5): each sets <see cref="AppSettings.OverlayScale"/> and the compact card rows of the
/// <see cref="CompactPanels"/>, leaving each panel's own opacity alone. A size or a panel tag changed by hand
/// afterwards is simply no preset (<see cref="Of"/> returns null).
/// </summary>
public static class OverlayDensity
{
    /// <summary>
    /// The overlay panels a preset makes compact: every panel whose tag offers compact rows (<c>CanCompact</c> in both
    /// overlay views) but those in <see cref="OwnLookPanels"/>.
    /// </summary>
    public static readonly IReadOnlyList<string> CompactPanels =
        ["deck", "opponent", "graveyard", "opponent-deck", "bg-minion-pool", "bg-timewarp-pool"];

    /// <summary>
    /// Panels whose tag offers a compact look that no preset touches: the Battlegrounds bar's compact look drops the
    /// lobby's tribes and the turn, which the bar is there to show; the combat odds' compact look is the player's own
    /// choice of one row over two, not a matter of density.
    /// </summary>
    public static readonly IReadOnlyList<string> OwnLookPanels = ["bgbar", "odds"];

    /// <summary>The panels of <see cref="CompactPanels"/> before the two Battlegrounds pools joined it (version 1).</summary>
    private static readonly string[] CompactPanelsBefore = ["deck", "opponent", "graveyard", "opponent-deck"];

    /// <summary>The settings' <see cref="AppSettings.OverlayDensityVersion"/> this build writes.</summary>
    internal const int Version = 1;

    /// <summary>The overlay size a preset sets.</summary>
    public static double Scale(OverlayDensityPreset preset) => preset switch
    {
        OverlayDensityPreset.Compact => 0.85,
        OverlayDensityPreset.Large => 1.2,
        _ => 1.0,
    };

    /// <summary>The preset the settings match, or null when the size or a panel's rows were set by hand.</summary>
    public static OverlayDensityPreset? Of(AppSettings settings)
    {
        foreach (var preset in Enum.GetValues<OverlayDensityPreset>())
        {
            var compact = preset == OverlayDensityPreset.Compact;
            if (Math.Abs(settings.OverlayScale - Scale(preset)) < 0.001
                && CompactPanels.All(id => (settings.PanelLooks.GetValueOrDefault(id)?.Compact ?? false) == compact))
            {
                return preset;
            }
        }

        return null;
    }

    /// <summary>
    /// Brings settings of an older <see cref="AppSettings.OverlayDensityVersion"/> to this one: a player on the Compact
    /// preset of then (its size and the four panels of then compact) gets the new panels compact too and stays on it.
    /// </summary>
    internal static void Upgrade(AppSettings settings)
    {
        if (Math.Abs(settings.OverlayScale - Scale(OverlayDensityPreset.Compact)) < 0.001
            && CompactPanelsBefore.All(id => settings.PanelLooks.GetValueOrDefault(id)?.Compact == true))
        {
            Apply(settings, OverlayDensityPreset.Compact);
        }
    }

    /// <summary>Sets the size and the compact rows of <paramref name="preset"/>; a panel left with nothing set loses its entry.</summary>
    public static void Apply(AppSettings settings, OverlayDensityPreset preset)
    {
        settings.OverlayScale = Scale(preset);
        var compact = preset == OverlayDensityPreset.Compact;
        foreach (var id in CompactPanels)
        {
            var look = settings.PanelLooks.GetValueOrDefault(id) ?? new PanelLook();
            look.Compact = compact;
            if (look.IsDefault)
            {
                settings.PanelLooks.Remove(id);
            }
            else
            {
                settings.PanelLooks[id] = look;
            }
        }
    }
}
