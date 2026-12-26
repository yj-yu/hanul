using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private RoadReturn? _turnAtRoad;
    private Button? _turnButton;
    private (RoadReturn Offer, string Lang)? _turnCaption;

    // Both choices use the same path to the actual stop. Committing the
    // reversal here would teleport the rider across the wilds and skip hazards.
    private void WalkHome()
    {
        if (_run?.Hero is not { } hero || !CanUseRoadControls) return;
        if (WorkReturnActive) { CancelWorkReturn(); return; }
        if (WorkReturnOffer(hero) is { } plan)
        {
            CancelFieldWalk();
            SetWorkReturn(plan);
            return;
        }
        if (!CanReturnToWay(hero) || _run.Autoplay
            || _run.World.QuoteRoadReturn(hero) is not { } offer || offer.Way != _way
            || !ReturnToWay()) return;
        _turnAtRoad = offer;
    }

    private Button TurnButton()
    {
        if (_turnButton == null)
        {
            _turnButton = Widgets.Button("", Vector2.Zero, new Vector2(0, 16), small: true);
            _turnButton.Name = "TurnForHome";
            _turnButton.Pressed += WalkHome;
            RoadActionRow().AddChild(_turnButton);
            RoadActionRow().MoveChild(_turnButton, 0);
        }
        return _turnButton;
    }

    private void UpdateTurnButton(Character hero)
    {
        if (_run!.Autoplay || _run.World.QuoteRoadReturn(hero) is not { } offer)
        {
            _turnButton?.Hide();
            return;
        }
        var button = TurnButton();
        button.Show();
        var stamp = (offer, Loc.Language);
        if (_turnCaption == stamp) return;
        _turnCaption = stamp;
        string origin = _run.RegionName(offer.Home);
        string caption = Loc.IsEnglish ? $"Back to {origin}" : $"{origin} 복귀";
        button.Text = caption;
        button.TooltipText = $"{caption}  ·  {TimeText.Duration(offer.ReturnTicks)}  [Backspace]";
    }
}
