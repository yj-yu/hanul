using Godot;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;

namespace Hanul.Client;

public sealed partial class BattleFx
{
    private const float FormationArtSeconds = 0.95f;

    private static bool UsesFormationArt(GeneralSkillKind kind) =>
        kind is GeneralSkillKind.Bulwark or GeneralSkillKind.FieldAid or GeneralSkillKind.BreakCharge;

    private static void DrawFormationArt(CanvasItem canvas, SkillBurst burst, BattleRelief? relief, float zoom)
    {
        float t = burst.Age / FormationArtSeconds;
        if (t >= 1f)
            return;

        BattleAbilityEffect primary = burst.Kind == GeneralSkillKind.BreakCharge
            ? BattleAbilityEffect.Disrupt : BattleAbilityEffect.Support;
        bool affected = false;
        if (burst.Targets is { } targets)
        {
            foreach (BattleAbilityTarget target in targets)
            {
                if ((target.Effect & primary) == 0)
                    continue;
                affected = true;
                DrawAt(Pixels(target.Position), opacity: 1f);
            }
        }
        if (!affected)
            DrawAt(burst.Origin, opacity: 0.48f);

        void DrawAt(Vector2 position, float opacity)
        {
            float fade = Mathf.SmoothStep(0f, 0.18f, t) * (1f - Mathf.SmoothStep(0.42f, 1f, t)) * opacity;
            float unit = 1f / zoom;
            Vector2 foot = (relief?.ProjectBattleFoot(position) ?? position).Round();
            Vector2 centre = foot + new Vector2(0, -9f * unit);
            Color edge = new(burst.Tint, fade);
            Color shade = new(0.12f, 0.12f, 0.17f, fade * 0.92f);

            void Stroke(Vector2 from, Vector2 to)
            {
                Vector2 a = centre + from * unit;
                Vector2 b = centre + to * unit;
                canvas.DrawLine(a, b, shade, 4f * unit, true);
                canvas.DrawLine(a, b, edge, 2f * unit, true);
            }

            switch (burst.Kind)
            {
                case GeneralSkillKind.Bulwark:
                    float spacing = Mathf.Lerp(19f, 11f, Mathf.SmoothStep(0f, 0.32f, t));
                    for (int i = -1; i <= 1; i++)
                    {
                        Vector2 shield = new(i * spacing, Mathf.Abs(i) * 4f);
                        Vector2 top = shield + new Vector2(0, -13);
                        Vector2 left = shield + new Vector2(-6, -8);
                        Vector2 right = shield + new Vector2(6, -8);
                        Vector2 tip = shield + new Vector2(0, 5);
                        Stroke(left, top);
                        Stroke(top, right);
                        Stroke(right, right + new Vector2(-1, 8));
                        Stroke(right + new Vector2(-1, 8), tip);
                        Stroke(tip, left + new Vector2(1, 8));
                        Stroke(left + new Vector2(1, 8), left);
                    }
                    break;
                case GeneralSkillKind.FieldAid:
                    for (int i = -1; i <= 1; i++)
                    {
                        float height = 20f * t + (i == 0 ? 5f : -3f);
                        Vector2 plus = new(i * (9f + 14f * t), -height);
                        float half = i == 0 ? 5.5f : 3.5f;
                        Stroke(plus + new Vector2(-half, 0), plus + new Vector2(half, 0));
                        Stroke(plus + new Vector2(0, -half), plus + new Vector2(0, half));
                    }
                    break;
                case GeneralSkillKind.BreakCharge:
                    float split = 6f + t * 24f;
                    float fall = t * 10f;
                    Stroke(new(-split - 9f, -12f - fall), new(-split, -5f - fall));
                    Stroke(new(-split, -5f - fall), new(-split - 9f, 2f - fall));
                    Stroke(new(split + 9f, -12f + fall), new(split, -5f + fall));
                    Stroke(new(split, -5f + fall), new(split + 9f, 2f + fall));
                    Stroke(new(2, -15 - fall), new(-3, -6));
                    Stroke(new(-3, -6), new(3, -1));
                    Stroke(new(3, -1), new(-2, 7 + fall));
                    break;
            }
        }
    }
}
