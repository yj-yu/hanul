using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private DelvePassage? _passage;
    internal bool InPassage => _passage is { Visible: true };

    private void PresentPassage(Site site, SiteCategory category, Explorer explorer, int rooms, int? risk)
    {
        if (_passage == null)
        {
            _passage = new DelvePassage { Visible = false };
            _card!.AddChild(_passage);
            _card.MoveChild(_passage, 0);
        }
        if (!InPassage)
        {
            // Keep the existing buttons, tooltips and keyboard bindings. In a
            // chamber the retreat and advance buttons align with their doors.
            QueueRedraw();
            _cardActions!.MoveChild(_cardLeave!, 0);
            _cardActions.MoveChild(_cardPress!, -1);
            _cardActions.Alignment = BoxContainer.AlignmentMode.Center;
        }
        _passage.CanAdvance = !_cardPress!.Disabled;
        int style = category switch { SiteCategory.Cave => 1, SiteCategory.Lair or SiteCategory.Tomb => 2, _ => 0 };
        _passage.ShowRoom(new(site.Id, style, unchecked((int)_run!.World.Seed), explorer.DelveRoom, rooms,
            explorer.DelveWounds, explorer.HaulSilver, explorer.HaulItems.Count, risk ?? 0));

        _card!.Position = Vector2.Zero;
        _card.Size = new(Width, Height);
        _cardBody!.Hide();
        _cardTitle!.Size = new(330, 15);
        _cardTitle.Position = new(10, 1);
        _cardSub!.Position = new(10, 17);
        _cardSub.Size = new(340, 14);
        _cardState!.Position = new(10, 159);
        _cardState.Size = new(Width - 20, 27);
        _cardWhy!.Position = new(Width - 212, 186);
        _cardWhy.Size = new(202, 14);
        _cardWhy.HorizontalAlignment = HorizontalAlignment.Right;
        _cardActions!.Position = new(6, 201);
        _cardActions.Size = new(Width - 12, 29);
        if (_cardDetour!.Visible)
        {
            _cardDetour.Position = new(8, 181);
            _cardDetourTradeoff!.Position = new(15 + _cardDetour.GetCombinedMinimumSize().X, 186);
        }
    }

    private void LeavePassage()
    {
        if (!InPassage) return;
        _passage!.Suspend();
        _cardActions!.MoveChild(_cardPress!, 0);
        _cardActions.MoveChild(_cardLeave!, 2);
        _cardActions.Alignment = BoxContainer.AlignmentMode.Begin;
        _cardWhy!.HorizontalAlignment = HorizontalAlignment.Left;
        _cardTitle!.Position = new(12, 7);
        _cardSub!.Position = new(12, 26);
        QueueRedraw();
    }

    private (ImageTexture? Sheet, Rect2 Source) DelveTraveller(float stride, bool walking)
    {
        var hero = _run!.Hero!;
        return FieldPersonArt(_run.World, hero.Culture, hero, stride, walking, rear: false);
    }

    private void CrossPassage(float delta)
    {
        if (!InPassage) return;
        if (!AcceptsWorldInput || _run?.Explorer?.DelveSite != _cardSite?.Id)
        {
            _passage!.CancelWalk();
            return;
        }
        Vector2 direction = ManualDirection();
        float axis = direction.X != 0 ? direction.X : -direction.Y;
        int door = _passage!.Walk(delta, axis, DelveTraveller);
        if (door < 0) WalkOut();
        if (door > 0) PressOn();
    }
}
