using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private bool IsVisitingHand(Npc person) => person == VisitingWorker(_inside);

    private string RoomHandName(Npc person) => person.Id >= 0 ? _run!.PersonName(person.Id) : FolkName(person);

    private string RoomHandAction(Npc person)
    {
        if (_callingHand == person && _workContact >= 0)
        {
            string contact = _run!.PersonName(_workContact);
            if (_workRelease > _run.World.Tick) return WaitForName(contact, _workRelease);
            return Loc.IsEnglish ? $"E Meet {contact}" : $"E {contact} 만나러 가기";
        }
        var name = RoomHandName(person);
        if (VisitingInn(person, _inside)) return "E " + TakeSeatAction(person);
        if (_callingHand == person && person.Id >= 0 && IsVisitingHand(person))
            return Loc.IsEnglish ? $"E Talk to {name}" : $"E {name} 대화";
        return Loc.IsEnglish ? $"E Call {name}" : $"E {name} 부르기";
    }

    // A second call while the answer is visible meets this person, just
    // like talking at the supper table. The first call starts no history.
    private void MeetWorkingResident(Npc person)
    {
        if (!AcceptsWorldInput || !ResidentStillHere(person)) return;
        _callingHand = null;
        Input.SetDefaultCursorShape(Input.CursorShape.Arrow);
        GameAudio.Play("select_001", -12f, 150);
        MeetInRoom(person, WorkReply(_inside?.Venue));
    }

    private static string WorkReply(string? venue) => (venue, Loc.IsEnglish) switch
    {
        ("tavern", true) => "Warm up by the fire. I'll fetch a jug.",
        ("tavern", false) => "화덕 곁에서 쉬어요. 술병은 제가 챙길게요.",
        ("market", true) => "I'll mind the stall. How was the road?",
        ("market", false) => "좌판은 제가 볼게요. 오는 길은 어땠어요?",
        ("office", true) => "Which road should I mark on the map?",
        ("office", false) => "지도에 어느 길을 표시할까요?",
        ("school", true) => "Tell the children how you found your way.",
        ("school", false) => "아이들에게 길 찾은 얘기 좀 해 줘요.",
        ("temple", true) => "One lamp for each traveller still out there.",
        ("temple", false) => "아직 길에 있는 분들 몫도 밝혀 둬야죠.",
        (_, true) => "Stay a moment. I can listen while I work.",
        _ => "잠깐 있어요. 일하면서 들을게요.",
    };
}
