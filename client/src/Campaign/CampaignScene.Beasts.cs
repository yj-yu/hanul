using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>The beasts settled on the map: each monster stands painted beside its region, breathing, with its name under it.</summary>
public partial class CampaignScene
{
    private static readonly Color BeastShadow = new(0f, 0f, 0f, 0.35f);
    private static readonly Color BeastName = new("#ffb48a");
    private static readonly Color BeastTag = new(0.06f, 0.04f, 0.08f, 0.72f);

    private void DrawMonsters(CanvasItem canvas)
    {
        float zoomed = _fitScale * _zoom;
        if (zoomed < 0.4f || World.Monsters.Count == 0)
        {
            return;
        }

        // About a town's size: grows a little with the zoom but never swamps the map.
        float side = Mathf.Clamp(28f * zoomed, 24f, 56f);
        float now = (float)Time.GetTicksMsec() / 1000f;
        foreach (Monster monster in World.Monsters)
        {
            if (monster.Region < 0 || monster.Region >= _regionPixels.Length)
            {
                continue;
            }

            MonsterDef def = World.DefOf(monster);
            Vector2 foot = Screen(_regionPixels[monster.Region]) + new Vector2(44f, 4f);
            if (!MapFrame.Grow(side).HasPoint(foot))
            {
                continue;
            }

            canvas.DrawSetTransform(foot, 0f, new Vector2(1f, 0.35f));
            canvas.DrawCircle(Vector2.Zero, side * 0.36f, BeastShadow);
            canvas.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
            // A slow breath: the body swells a pixel and settles, each beast on its own beat.
            float breath = 1f + 0.035f * Mathf.Sin(now * 2.2f + monster.Id * 1.7f);
            var size = new Vector2(side, side * breath);
            if (Bestiary.Shared.Monster(def.Id, _sprites, monster.Id) is { } art)
            {
                canvas.DrawTextureRect(art, new Rect2(foot - new Vector2(size.X / 2f, size.Y), size), false);
            }
            else
            {
                canvas.DrawCircle(foot - new Vector2(0, side * 0.4f), side * 0.3f, BeastName);
            }

            if (zoomed >= 0.7f)
            {
                // The name rides above the beast, clear of the town's own label below it.
                string name = def.Names.Local();
                Vector2 text = PixelFont.Small.GetStringSize(name, HorizontalAlignment.Left, -1, PixelFont.SmallSize);
                var tag = new Vector2(foot.X - text.X / 2f, foot.Y - size.Y - 3f);
                canvas.DrawRect(new Rect2(tag - new Vector2(3f, text.Y - 2f), text + new Vector2(6f, 2f)), BeastTag);
                canvas.DrawString(PixelFont.Small, tag, name, HorizontalAlignment.Left, -1, PixelFont.SmallSize, BeastName);
            }
        }
    }
}
