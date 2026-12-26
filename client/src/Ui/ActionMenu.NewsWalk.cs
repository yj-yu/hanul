using Godot;

namespace Hanul.Client.Ui;

public partial class ActionMenu
{
    private Button? _newsWalk;
    private bool _recalledNews;

    private void ClearNewsWalk()
    {
        if (_newsWalk is not { Visible: true }) return;
        _newsWalk.Hide();
        _street?.EndNewsPreview();
    }

    private void PlaceNewsWalk()
    {
        if (_newsWalk is { Visible: true })
            _newsWalk.Position = _choices!.Position + new Vector2(0, -29);
    }

    private void OfferNewsWalk()
    {
        if (_context?.Person is not { } speaker || _street?.NewsWalk(speaker.Id, preview: true) is not { } action) return;
        if (_newsWalk == null)
        {
            _newsWalk = Widgets.Button("", Vector2.Zero, new Vector2(CardWidth + 16, 25), primary: true, small: true);
            _newsWalk.ClipText = true;
            _newsWalk.Pressed += TakeNewsWalk;
            // Keep the full history above every street control.
            AddChild(_newsWalk);
            MoveChild(_newsWalk, _choices!.GetIndex() + 1);
        }
        _newsWalk.Text = $"G   {action}";
        _newsWalk.TooltipText = action;
        _newsWalk.Show();
        PlaceNewsWalk();
    }

    private void TakeNewsWalk()
    {
        if (_newsWalk is not { Visible: true } || _context?.Person is not { } speaker || _street == null) return;
        if (_street.NewsWalk(speaker.Id, preview: false) != null) Close();
        else
        {
            ClearNewsWalk();
            _run?.Note(Loc.IsEnglish ? "That lead has gone cold." : "그 소식은 이제 옛말이다.");
        }
    }
}
