using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private string? _keeperLine;
    private float _keeperUntil, _parcelUntil;
    private bool _counterGift;

    private void ResetKeeperSpeech()
    {
        _keeperLine = null;
        _served = null;
        _keeperUntil = _parcelUntil = 0f;
        if (_counterCard is not { Visible: true } || _run?.Hero is not { } hero) return;
        bool en = Loc.IsEnglish;
        string? greeting = _inside?.Venue switch
        {
            "tavern" when _run.World.HomeOf(hero) == _region =>
                en ? "Back home? Soup's ready." : "돌아오셨군요. 국은 데워 뒀어요.",
            "tavern" when _run.World.DailyOf(hero.Id) is { Hunger: >= 50 } =>
                en ? "Come warm up. I'll get a bowl." : "속부터 데우세요. 한 그릇 낼까요?",
            "tavern" => en ? "A bed or a meal?" : "주무실래요, 드실래요?",
            "market" when _roomPartner is { Leaving: false } =>
                en ? "Leave the sacks by the wall." : "짐은 벽 쪽에 두시오.",
            "market" when _personalLoad && StoredSack != null =>
                en ? "We have your grain. Thank you." : "옮겨 준 곡식, 잘 받았소.",
            "market" when _run.World.MarketFoodAt(_region).InCrisis =>
                en ? "Our baskets are nearly empty." : "광이 거의 비었소.",
            "market" => en ? "What will you take on the road?" : "길에 뭘 챙겨 가시겠소?",
            "yard" or "school" when _run.World.CourseOf(hero.Id) is { } course && course.Region == _region =>
                en ? "Back for practice?" : "오늘도 연습하러 왔나?",
            "yard" => en ? "Let me see your stance." : "어디, 자세 좀 볼까.",
            "school" => en ? "Come sit by the window." : "이리 와 창가에 앉게.",
            _ => null,
        };
        if (greeting != null) KeeperSays(greeting);
    }

    internal void KeeperSays(string line)
    {
        if (!Inside || !NearKeeper || _counterCard is not { Visible: true }) return;
        _keeperLine = line;
        _keeperUntil = _time + 4f;
    }

    internal void KeeperTrade(bool donate, string text)
    {
        if (_inside?.Venue != "market" || _counterCard is not { Visible: true }) return;
        KeeperSays(text);
        _counterGift = donate;
        _parcelUntil = _time + 0.72f;
    }

    // Either person can stand behind the counter in screen space. Keep
    // the pointer over the speaker but clear both heads, including during
    // the zoom between the talk key and the first reply.
    private Vector2 KeeperCaptionTip(TownSpatialView room, Vector2 at)
    {
        const float height = TownActorAtlasSize * RoomPersonScale;
        Vector2 tip = room.ProjectRoomSpeech(at, height);
        tip.Y = Mathf.Min(tip.Y, room.ProjectRoomSpeech(_hero, height).Y);
        return tip;
    }

    private void PaintKeeperSpeech(Node2D canvas)
    {
        PaintHandAnswer(canvas);
        PaintClerk(canvas);
        if (_keeperLine == null || _keeperUntil <= _time || _nearKeeperFeet is not { } at
            || _counterCard is not { Visible: true } || CameraView is not { } room) return;
        Vector2 tip = KeeperCaptionTip(room, at);
        if (tip.X > 212f || tip.Y < HeaderHeight + 24f) return;
        _font ??= PixelFont.Small;
        _fontSize = PixelFont.SmallSize;
        canvas.DrawSetTransformMatrix(canvas.Transform.AffineInverse());
        DrawBubble(canvas, tip, _keeperLine, null, 154f, 1f, CaptionClock?.CaptionBoundsIn(this) ?? default);
        canvas.DrawSetTransformMatrix(Transform2D.Identity);
    }
}
