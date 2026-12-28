using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private Rect2 _speechBounds;
    private (int Person, string Words)? _introduction;
    private string? _spokenReply;

    private bool AtSpeech(Vector2 at) => !Inside && Chatting && !RoadTalkActive && _speechBounds.HasPoint(at);

    // A greeting is an introduction to this conversation only. It isn't a new
    // history turn and must never be carried into another person's meeting.
    private void ContinueStreetTalk(Npc speaker, string words)
    {
        _introduction = (speaker.Id, words);
        try { PersonMet?.Invoke(speaker.Id); }
        finally { _introduction = null; }
    }

    internal string? SpokenIntroduction(int person) =>
        _introduction is { } line && line.Person == person && _streetSpeaker?.Id == person ? line.Words : null;

    // System notices, directions on the cards and replies that need scrolling
    // stay in the dialogue panel. Only quote words the person actually said.
    internal bool ShowSpokenReply(string text)
    {
        _spokenReply = null;
        if (_streetSpeaker == null || text.Length < 3 || text[0] != '“' || text[^1] != '”'
            || StreetSpeechTip() == null) return false;

        _font ??= PixelFont.Small;
        _fontSize = PixelFont.SmallSize;
        string words = text[1..^1];
        float height = _font.GetMultilineStringSize(words, HorizontalAlignment.Left, 210f, _fontSize).Y;
        if (height > 2f * _font.GetHeight(_fontSize)) return false;

        _spokenReply = words;
        return true;
    }

    private void PaintStreetReply(Node2D canvas)
    {
        if (_streetSpeaker is not { } speaker || _spokenReply == null || StreetSpeechTip() is not { } at) return;
        DrawBubble(canvas, ToLocal(at), _spokenReply, _run!.PersonName(speaker.Id),
            210f, 1f, CaptionClock?.CaptionBoundsIn(this) ?? default);
    }
}
