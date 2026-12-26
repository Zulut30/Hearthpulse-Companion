using Hearthpulse.Core;
using Hearthpulse.Core.Localization;

#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
namespace Hearthpulse.App.Overlay;
#else
using Hearthpulse.UI.Infrastructure;
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>The details a token of the overlay opens under it, by the panel's id; the choice is kept in the settings.</summary>
public sealed partial class OverlayViewModel
{
    private const string ArchetypeId = "opponent-archetype";
    private const string GraveyardId = "graveyard";
    private const string ArenaId = "arena-draft";

    private AppSettings? _detailsSettings;
    private RelayCommand? _toggleDetails;
    private bool _archetypeOpen;
    private bool _graveyardOpen;
    private bool _arenaOpen;

    public bool ArchetypeOpen
    {
        get => _archetypeOpen;
        private set
        {
            if (Set(ref _archetypeOpen, value))
            {
                Raise(nameof(ArchetypeTip));
            }
        }
    }

    public bool GraveyardOpen
    {
        get => _graveyardOpen;
        private set
        {
            if (Set(ref _graveyardOpen, value))
            {
                Raise(nameof(GraveyardTip));
            }
        }
    }

    public bool ArenaOpen
    {
        get => _arenaOpen;
        private set
        {
            if (Set(ref _arenaOpen, value))
            {
                Raise(nameof(ArenaTip));
            }
        }
    }

    /// <summary>What a click on the token does now.</summary>
    public string ArchetypeTip => DetailsTip(ArchetypeOpen);

    public string GraveyardTip => DetailsTip(GraveyardOpen);

    public string ArenaTip => DetailsTip(ArenaOpen);

    /// <summary>Opens or closes the details of the token whose panel's id is the parameter.</summary>
    public RelayCommand ToggleDetails => _toggleDetails ??= new RelayCommand(parameter =>
    {
        if (parameter is not string id || _detailsSettings is not { } settings)
        {
            return;
        }

        if (!settings.OpenDetails.Remove(id))
        {
            settings.OpenDetails.Add(id);
        }

        UpdateDetails(settings);
        BgHubChanged?.Invoke();
    });

    private static string DetailsTip(bool open) => Loc.T(open ? "Overlay.Details.Close" : "Overlay.Details.Open");

    private void UpdateDetails(AppSettings settings)
    {
        _detailsSettings = settings;
        ArchetypeOpen = settings.OpenDetails.Contains(ArchetypeId);
        GraveyardOpen = settings.OpenDetails.Contains(GraveyardId);
        ArenaOpen = settings.OpenDetails.Contains(ArenaId);
        ShareColumn(settings);
    }
}
