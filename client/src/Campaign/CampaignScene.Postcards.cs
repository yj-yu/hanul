using Godot;
using Hanul.Shared.Presentation;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private bool _capturingPostcard;

    private async void CapturePostcard()
    {
        if (_run is not { } run || _capturingPostcard)
        {
            return;
        }
        FieldView? field = _fieldView is { Visible: true, Active: true, InteractionOpen: false } shownField ? shownField : null;
        TownView? town = _townView is { Visible: true, Active: true, InnOpen: false } shownTown ? shownTown : null;
        CanvasItem? view = (CanvasItem?)town ?? field;
        if (view is null)
        {
            run.Note(Loc.T("마을이나 들판을 걷는 중에 풍경을 담을 수 있다."));
            return;
        }

        int region = town?.Region ?? field!.Region;
        var caption = new PostcardArchive.Caption(run.RegionName(region), run.Clock(run.World.Tick), run.World.RegionData(region).Id.Value);
        _capturingPostcard = true;
        _hudView?.CloseMenu();
        bool flat = !(town?.HasPostcardViewport ?? field!.HasPostcardViewport);
        CanvasLayer? hud = flat ? _hudLayer : null;
        bool hudWasVisible = hud is { Visible: true };
        (Control Item, Color Tint)[] overlays = flat
            ? view.GetChildren().OfType<Control>().Select(item => (item, item.Modulate)).ToArray()
            : Array.Empty<(Control, Color)>();
        try
        {
            if (flat)
            {
                if (hud is not null)
                {
                    hud.Visible = false;
                }
                field?.SetPostcardFrame(true);
                foreach ((Control item, Color tint) in overlays)
                {
                    item.Modulate = new Color(tint, 0f);
                }
            }
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || !GodotObject.IsInstanceValid(view) ||
                !view.IsVisibleInTree() || _run != run || (town?.Region ?? field!.Region) != region)
            {
                return;
            }
            Vector2 layout = town is null ? new Vector2(FieldView.Width, FieldView.Height) : new Vector2(TownView.Width, TownView.Height);
            using Image? image = town?.PostcardImage() ?? field?.PostcardImage() ?? FlatPostcardImage(view, layout);
            bool saved = image is not null && !image.IsEmpty() && TravelPostcards.Save(image, caption);
            run.Note(saved ? Loc.F("{0}의 풍경을 여행 일지에 담았다.", caption.Place) : Loc.T("풍경을 보관하지 못했다."));
        }
        finally
        {
            if (flat)
            {
                if (GodotObject.IsInstanceValid(hud))
                {
                    hud!.Visible = hudWasVisible;
                }
                if (GodotObject.IsInstanceValid(field))
                {
                    field!.SetPostcardFrame(false);
                }
                foreach ((Control item, Color tint) in overlays)
                {
                    if (GodotObject.IsInstanceValid(item))
                    {
                        item.Modulate = tint;
                    }
                }
            }
            _capturingPostcard = false;
        }
    }

    private Image? FlatPostcardImage(CanvasItem view, Vector2 layout)
    {
        Viewport viewport = GetViewport();
        using Image frame = viewport.GetTexture().GetImage();
        if (frame.IsEmpty())
        {
            return null;
        }

        Vector2 scale = (Vector2)frame.GetSize() / viewport.GetVisibleRect().Size;
        Transform2D transform = view.GetGlobalTransformWithCanvas();
        Vector2 top = transform.Origin;
        Vector2 bottom = transform * layout;
        var area = (Rect2I)new Rect2(top * scale, (bottom - top) * scale);
        area = area.Intersection(new Rect2I(Vector2I.Zero, frame.GetSize()));
        return area.HasArea() ? frame.GetRegion(area) : null;
    }
}
