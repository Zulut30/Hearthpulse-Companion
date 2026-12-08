using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Secrets;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Tests;

/// <summary>The opponent's Secrets panel across Secrets that come and go during a game.</summary>
[Collection(nameof(GlobalLanguage))]
public sealed class OverlaySecretsPanelTests
{
    private static readonly SecretRow[] Pool =
        [.. Enumerable.Range(1, 8).Select(i => new SecretRow($"S{i}", $"S{i}", $"Secret {i}", 2, "MAGE", 1, false, false))];

    private static LiveSnapshot Snapshot(SecretsView? secrets) => LiveSnapshot.Empty with
    {
        Scene = "GAMEPLAY",
        HearthstoneRunning = true,
        InGame = true,
        GameType = "GT_RANKED",
        Constructed = new ConstructedView(5, "Deck", true, "HERO_08", "MAGE", "HERO_08", "MAGE", "Rival#1", [], 20, 4, [], [], 20, 4, secrets is null ? 0 : 1, null, null)
        {
            Secrets = secrets,
        },
    };

    [Fact]
    public void A_new_secret_folds_its_list_again_after_the_last_one_was_unfolded()
    {
        var model = new OverlayViewModel();
        var settings = new AppSettings();
        var secret = new SecretsView([new SecretSlot(70, "MAGE", 5, 3, null, null, 8)], Pool);
        model.Update(Snapshot(secret), CardDb.Empty, settings, null);
        Assert.Equal(OverlayViewModel.SecretsFoldedRows, model.SecretTiles.Count);

        model.ToggleSecretsExpanded.Execute(null);
        Assert.Equal(Pool.Length, model.SecretTiles.Count);

        // The Secret fires; the opponent plays another one of the same class: the panel opens folded, as it says.
        model.Update(Snapshot(null), CardDb.Empty, settings, null);
        Assert.False(model.ShowSecrets);
        model.Update(Snapshot(secret with { Slots = [new SecretSlot(71, "MAGE", 6, 3, null, null, 8)] }), CardDb.Empty, settings, null);
        Assert.True(model.ShowSecrets);
        Assert.Equal(OverlayViewModel.SecretsFoldedRows, model.SecretTiles.Count);

        model.ToggleSecretsExpanded.Execute(null);
        Assert.Equal(Pool.Length, model.SecretTiles.Count);
    }
}
