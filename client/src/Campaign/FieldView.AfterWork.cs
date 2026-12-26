using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // Belongs to the paid stop, not this field instance. A map glance,
    // a save, or an interrupted walk may all recreate the field.
    private bool WorkReturnActive => OnWay && _march == null && !_postcardFrame
        && _run?.RoadFooting is { ReturnAfterWork: > 0 } stop && stop.Way == _way;

    private SavedRoadFooting? WorkReturnOffer(Character hero)
    {
        if (!CanUseRoadControls || _march != null || _resuming || _waySea || _run!.Autoplay
            || _run.Sleeping || _run.ReadyAfterRoadWake || _workedNode == null
            || _workUntil <= _run.World.Tick || _run.RoadFooting is not { } site
            || site.Way != _way || site.Gather != _workedNode.Def) return null;
        var plan = site with { ReturnAfterWork = _workUntil };
        return plan.CanReturnAfterWork(_run.World, hero.Id) ? plan : null;
    }

    private void SetWorkReturn(SavedRoadFooting? site)
    {
        _run!.RoadFooting = site;
        _spatial?.RefreshFieldPicture();
        QueueRedraw();
    }

    private void CancelWorkReturn()
    {
        if (_run?.RoadFooting is not { ReturnAfterWork: > 0 } site) return;
        if (_turnAtRoad != null) CancelFieldWalk();
        SetWorkReturn(site with { ReturnAfterWork = 0 });
    }

    private void UpdateWorkReturn(Character hero, bool manual)
    {
        if (!WorkReturnActive || _run!.RoadFooting is not { } site) return;
        var world = _run.World;
        if (manual || _run.Autoplay || _run.Sleeping || _run.ReadyAfterRoadWake
            || _workedNode?.Def != site.Gather || _workUntil != site.ReturnAfterWork
            || !site.CanReturnAfterWork(world, hero.Id))
        {
            CancelWorkReturn();
            return;
        }
        if (world.Tick < site.ReturnAfterWork || _resuming || !CanUseRoadControls) return;

        // Recheck after work. This only starts the local walk. A second
        // quote at the roadside still governs the actual reversal.
        if (world.QuoteRoadReturn(hero) is { } turn && CanReturnToWay(hero) && ReturnToWay())
            _turnAtRoad = turn;
        else CancelWorkReturn();
    }

    private (int Home, string Lang, bool Chosen)? _workCaption;

    private bool ShowWorkReturn(Character hero)
    {
        bool chosen = WorkReturnActive;
        if (!CanUseRoadControls || !chosen && WorkReturnOffer(hero) == null) return false;
        _roadReturnButton?.Hide();
        var button = TurnButton();
        button.Show();
        var stamp = (_wayFrom, Loc.Language, chosen);
        if (_workCaption == stamp && _turnCaption == null) return true;
        _workCaption = stamp;
        _turnCaption = null;
        string home = _run!.RegionName(_wayFrom);
        string words = Loc.IsEnglish
            ? chosen ? $"Cancel return to {home}  [Esc]" : $"Return to {home} after work  [Backspace]"
            : chosen ? $"{home} 복귀 취소  [Esc]" : $"일 마치고 {home} 복귀  [Backspace]";
        button.Text = button.TooltipText = words;
        return true;
    }
}
