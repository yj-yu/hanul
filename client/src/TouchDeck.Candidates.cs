using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.Story;
using Hanul.Sim.Campaign;

namespace Hanul.Client;

public partial class TouchDeck
{
    private HeroSetupScene.Candidate? _originalHero;
    private HeroSetupScene.Candidate? _newHero;

    private void DrawCandidates(HeroSetupScene hero)
    {
        if (_originalHero is not { } current || _newHero is not { } candidate) return;
        Bar(Loc.T("후보 비교"), BackPage);
        ButtonAt(new(249,_top + 6,103,44), Loc.T("다시 뽑기"),
            () => _newHero = hero.PreviewCandidate(current), icon:Glyph.Reroll, size:14);

        float bottom = _bottom - 70;
        float step = Mathf.Clamp((Available - 365) / 5, 36, 62);
        float table = bottom - 10 - step * 5;
        float top = _top + 68;
        float h = table - top - 7;
        void Card(float x, HeroSetupScene.Candidate person, string caption, Color accent)
        {
            var frame = new Rect2(x, top, 160, h);
            Box(frame, Slate, accent, 10);
            Type(caption, x + 80, top + 18, 14, accent, 148, true);
            var vista = new Rect2(x + 2, top + 35, 156, h - 119);
            ImageAt(KeyArt.HeroCreation, vista, .52f, .37f);
            Wash(vista, new("10132340"), Slate, true);
            if (person.Portrait is { } tex)
            {
                float scale = Math.Min(147f / tex.GetWidth(), vista.Size.Y / tex.GetHeight());
                var size = tex.GetSize() * scale;
                ImageAt(tex, new(x + 80 - size.X / 2, vista.End.Y - size.Y, size.X, size.Y));
            }
            Type(person.Name, x + 80, frame.End.Y - 61, 19, Paper, 144, true, face:PixelFont.Title);
            Type(person.Background, x + 80, frame.End.Y - 37, 13, Muted, 144, true);
            Type(person.Traits, x + 80, frame.End.Y - 16, 14, accent, 144, true);
        }
        Card(16,current,Loc.T("현재 인물"),Teal);
        Card(184,candidate,Loc.T("새 후보"),Gilt);
        for (int i = 0; i < current.Stats.Length; i++)
        {
            int before = current.Stats[i], after = candidate.Stats[i];
            float y = table + (i + .5f) * step;
            if (i > 0) DrawLine(new(18,y-step/2),new(342,y-step/2),Edge,1);
            Color ink = AbilityInk[i];
            Type(hero.PhoneCaption(i+7), 180, y, 13, ink, 82, true);
            float left = before * 83f / HeroSetup.MaxStart;
            float right = after * 83f / HeroSetup.MaxStart;
            Box(new(46,y-4,83,8),Slate,Clear,4);
            Box(new(129-left,y-4,left,8),ink,Clear,4);
            Box(new(231,y-4,83,8),Slate,Clear,4);
            Box(new(231,y-4,right,8),ink,Clear,4);
            Type(before.ToString(),39,y,16,before > after ? Paper : Muted,29,right:true);
            Type(after.ToString(),320,y,16,after > before ? Paper : Muted,29);
        }
        ButtonAt(new(16,bottom,160,54),Loc.T("현재 유지"),BackPage,icon:Glyph.Back);
        ButtonAt(new(184,bottom,160,54),Loc.T("후보 선택"),() =>
        {
            hero.ChooseCandidate(candidate);
            BackPage();
        },true,Glyph.Check);
    }
}
