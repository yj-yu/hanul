using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // Keep the music and animation clocks cosmetic. Only proximity and a separate
    // confirmation can divide the pool. A still frame carries the same dialogue.
    private void DrawVein(Vector2 offset)
    {
        if (_vein is not { } v || _run is not { } run || _postcardFrame || InteractionOpen) return;
        bool still = UiFx.Still || GameOptions.LowGraphics;
        float age = _time - v.Start;
        float scale = SpatialActive ? Mathf.Clamp(_spatial!.FieldZoom, 0.85f, 1.4f) : 1;
        Vector2 altar = FieldPoint(v.Altar.Feet, offset) + new Vector2(11, -2) * scale;
        Vector2 jar = FieldPoint(v.Jar, offset), purse = FieldPoint(v.Purse, offset);
        Vector2 left = jar + new Vector2(-12, -3) * scale;
        Vector2 right = purse + new Vector2(12, -3) * scale;
        bool? song = v.Reply?.Song ?? v.Memory;
        var side = AtVessel(v);
        DrawPulseStones(altar, side == false || song == false ? right : left, age, scale);
        DrawVeinVessel(left, true, scale, song == true);
        if (song == null) DrawVeinVessel(right, false, scale, false);
        if (v.Escort is { } guard && _sprites != null)
        {
            // A few members of the same veteran formation, using its actual unit sheet.
            // Warm light from the party's lantern. The jar stays closed when the voices stop.
            var lamp = (left + new Vector2(-22, -4) * scale).Round();
            float flame = still ? 0.8f : 0.85f + 0.1f * Mathf.Sin(age * 5);
            DrawFieldLight(lamp, new Vector2(91, 48) * scale, new Color(1, 0.55f, 0.16f, 0.33f * flame));
            var sheet = _sprites.ForDirectionalUnit(guard.Unit, song == false) ?? _sprites.ForUnit(guard.Unit);
            if (sheet != null)
            {
                for (int i = 0; i < 3; i++)
                {
                    float t = Mathf.Max(0, age - 0.28f * i);
                    float response = still ? 1 : Mathf.SmoothStep(0, 1.5f, t);
                    Vector2 post = new(-16 + 16 * i, -10 - (i % 2) * 9);
                    if (song == true) post += new Vector2(9, 0) * response;
                    if (song == false) post += new Vector2(-12, -10) * response;
                    if (song == null) post += new Vector2(-11, -7) * (1f - response);
                    Vector2 feet = (left + post * scale).Round();
                    float sway = !still && song == true && age < 5.25f ? Mathf.Sin(t * Mathf.Tau / 1.5f) : 0;
                    WorldContactShadow.Draw(this, feet, PersonScale);
                    int step = !still && t > 0 && t < 1.5f ? UnitSprites.WalkFrame(14 * response, true) : 0;
                    Rect2 pose = _sprites.FrameRect(step, sheet, guard.Battle + i);
                    Color tone = song == false ? new Color("#9e99a3") : new Color("#ffedc4");
                    DrawTextureRectRegion(sheet, PersonDestination(feet - Vector2.Down * sway), pose, tone);
                }
            }
            WorldContactShadow.Draw(this, lamp, scale);
            DrawRect(new Rect2(lamp + new Vector2(-2, -7), new Vector2(5, 7)), new Color("#4b271c"));
            DrawRect(new Rect2(lamp + new Vector2(-1, -6), new Vector2(3, 5)), new Color("#ffbd4a"));
            DrawFieldGlow(lamp + Vector2.Up * 4, 14 * scale, new Color(1, 0.62f, 0.15f, flame));
            DrawRect(new Rect2(lamp + new Vector2(0, -5), new Vector2(1, 3)), new Color("#fffece"));
        }
        if (song == true)
        {
            DrawFieldGlow(left + new Vector2(-5, -14), 35 * scale, new Color(1, 0.65f, 0.24f, 0.38f));
            for (int i = 0; i < (still ? 3 : 10); i++)
            {
                float lift = still ? i / 3f : (age * 0.44f + i * 0.13f) % 1f;
                float x = Mathf.Sin(lift * 4.3f + i * 1.4f) * (8 + 20 * lift);
                var mote = left + new Vector2(x, -10 - 38 * lift) * scale;
                DrawRect(new Rect2(mote.Round(), new Vector2(2,1)), new Color(PulseGold, 1 - lift));
            }
        }
        if (song != false)
        {
            float flight = still || song == null ? 0f : Mathf.Sin(Mathf.Pi * Mathf.Clamp(age / 5.25f, 0, 1));
            var bird = altar - new Vector2(flight * 37, 15 + flight * 35) * scale;
            DrawTeaBird(bird, Vector2.Left, scale, flight > 0 ? 1 + ((int)(age * 6) & 1) : 0);
        }

        if (v.Offer is { } offer)
        {
            string line = age < 3 ? Loc.T("뫼어미 찬가   “이름을 다 부르고 나서 우리는 한 줄을 비워 둔다.”")
                : Loc.F("“{0}에서 돌아온 우리도 한 소절 보태면 안 됩니까?”", run.RegionName(offer.Battlefield));
            BirdCaption(new Vector2(Width / 2, 48), line);
            // The text for each prop stays on its side when the field turns.
            float sign = jar.X <= purse.X ? -1 : 1;
            float middle = Mathf.Clamp((jar.X + purse.X) / 2, 116, Width - 116);
            float y = Mathf.Min(Height - 63, Mathf.Max(jar.Y, purse.Y) + 20);
            v.JarHit = BirdCaption(new Vector2(middle + sign * 79, y),
                Loc.F("1  술독   병사 몫 {0}냥", offer.Jar.SoldiersShare));
            v.PurseHit = BirdCaption(new Vector2(middle - sign * 79, y),
                Loc.F("2  돈자루   내 몫 {0}냥", offer.Purse.Kept));
            v.JarCentre = left - Vector2.Down * (5 * scale);
            v.PurseCentre = right - Vector2.Down * (5 * scale);
            v.Answer = side;
            v.AnswerHit = default;
            if (side is bool share)
            {
                var q = share ? offer.Jar : offer.Purse;
                var change = share
                    ? Loc.F("피로 {0} → {1}", q.FatigueBefore.FloorToInt(), q.FatigueAfter.FloorToInt())
                    : Loc.F("사기 {0} → {1}", q.MoraleBefore.FloorToInt(), q.MoraleAfter.FloorToInt());
                BirdCaption(new Vector2(Width / 2, Height - 38),
                    Loc.F("병사 {0}냥   장수 {1}냥     {2}", q.SoldiersShare, q.Kept, change));
                v.AnswerHit = BirdCaption(new Vector2(Width / 2, Height - 15),
                    share ? Loc.T("E  막걸리를 나누고 노래를 새긴다") : Loc.T("E  돈자루를 챙기고 정적을 새긴다"));
            }
            else
            {
                BirdCaption(new Vector2(Width / 2, Height - 15),
                    Loc.F("전리품 {0}냥   곁으로 가서 E로 결정   Esc 보류", offer.Jar.Pool.Silver));
            }
            return;
        }
        var verse = song == true
            ? Loc.T("“산이여, 한 줄만 빌려다오. 우리 돌아갈 길을 쓰게.”")
            : Loc.T("술독 뚜껑이 닫혔다. 메아리가 돌아오지 않는다.");
        if (v.Hungry && age >= 5.25f)
            verse = song == true
                ? Loc.T("“장군, 제 잔은 돌리셔도 됩니다. 자정에 나눌 쌀이 모자랍니다.”")
                : Loc.T("“자정이면 쌀이 모자랍니다. 그 돈으로 사 주실 겁니까?”");
        BirdCaption(new Vector2(Width / 2, 48), verse);
        if (v.Reply is { } result)
        {
            var mark = result.Marked ? Loc.T("깃발에 남았다") : Loc.T("연대기에 남았다");
            BirdCaption(new Vector2(Width / 2, Height - 38),
                Loc.F("병사 {0}냥   장수 {1}냥     {2}", result.Shared, result.Kept, mark));
        }
        BirdCaption(new Vector2(Width / 2, Height - 15),
            song == true ? Loc.T("E  돌에 남은 노래 듣기    Esc  떠나기") : Loc.T("E  땅의 맥박 듣기    Esc  떠나기"));
    }

    private void DrawVeinVessel(Vector2 foot, bool wine, float scale, bool open)
    {
        WorldContactShadow.Draw(this, foot, scale);
        void Row(int x, int y, int width, int height, string ink) =>
            DrawRect(new Rect2((foot + new Vector2(x, y) * scale).Round(),
                new Vector2(width, height) * scale), new Color(ink));
        Row(-4, -10, 8, 10, "#301f28");
        Row(-6, -8, 12, 6, "#301f28");
        Row(-5, -7, 10, 5, wine ? "#743933" : "#855139");
        Row(-4, -8, 7, 6, wine ? "#bd6141" : "#bc803d");
        Row(-4, -7, 2, 4, wine ? "#df9460" : "#eaba64");
        Row(-5, -6, 10, 1, wine ? "#ebcf8c" : "#894230");
        if (wine)
        {
            Row(-4, -10, 8, 2, open ? "#f4eac6" : "#ab3427");
            if (!open) Row(-3, -11, 6, 1, "#eb8063");
            Row(-2, -6, 4, 3, "#fff5c6");
            Row(-1, -5, 2, 1, "#903a2d");
        }
        else
        {
            Row(-3, -11, 6, 2, "#ecd188");
            Row(-3, -9, 6, 1, "#9b3022");
            Row(4, -2, 5, 2, "#d39435");
            Row(5, -3, 3, 1, "#fff0a3");
        }
    }
}
