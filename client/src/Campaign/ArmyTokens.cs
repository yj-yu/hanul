using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// Campaign-map army tokens: a small company of the army's own soldiers (as many figures as its strength earns, drawn
/// from its squads' sheets) behind a standard in the faction's colour, led by the commanding general's own chibi (CommanderArt), dressed
/// like their portrait, so each general reads as themself even at map size.
/// </summary>
public sealed class ArmyTokens
{
    // Figure places behind a right-facing leader, nearest rank first (feet offsets in pixels).
    private static readonly Vector2[] Ranks =
    {
        new(-13, -5), new(-15, 4),
        new(-25, -8), new(-27, 1), new(-25, 9),
        new(-37, -4), new(-39, 5), new(-49, 0),
    };

    private static readonly Color Ink = new("#241c1a");
    private static readonly Color Pole = new("#5a3c24");
    private static readonly Color Finial = new("#e0b63c");
    private static readonly Color Ground = new(0f, 0f, 0f, 0.22f);

    private readonly UnitSprites _sprites;

    public ArmyTokens(UnitSprites sprites)
    {
        _sprites = sprites;
    }

    /// <summary>
    /// Draws one army standing with its feet on <paramref name="at"/>: the company and standard behind, the general in
    /// front (a levy has only the company and standard). Walking frames play while it marches.
    /// </summary>
    public void Draw(CanvasItem canvas, CampaignWorld world, Army army, Vector2 at, Color banner, bool marching, bool facingLeft, bool afloat)
    {
        int size = _sprites.FrameSize;
        ulong now = Time.GetTicksMsec();
        float dir = facingLeft ? -1f : 1f;
        int figures = afloat ? 0 : Math.Clamp(1 + army.Strength / 40, 2, Ranks.Length);
        var company = new List<(Vector2 Feet, ImageTexture Sheet, int Frame, int Look)>();
        if (figures > 0)
        {
            ContentId[] units = Companies(army, figures);
            for (int i = 0; i < units.Length; i++)
            {
                if (_sprites.ForUnit(units[i]) is not { } sheet)
                {
                    continue;
                }

                int frame = marching ? 1 + (int)((now / 150 + (ulong)(army.Id * 3 + i * 2)) % 4) : 0;
                var place = new Vector2(Ranks[i].X * dir, Ranks[i].Y);
                company.Add((at + place, sheet, frame, i));
            }

            canvas.DrawRect(new Rect2(at.X + (facingLeft ? -2 : -54), at.Y + 1, 56, 4), Ground);
        }

        // The standard rises from the middle rank: a pole, a gilt finial, and a two-tone flag that ripples by colour.
        Vector2 foot = at + new Vector2(-31 * dir, afloat ? -2 : -1);
        canvas.DrawRect(new Rect2(foot.X, foot.Y - 30, 1, 30), Pole);
        canvas.DrawRect(new Rect2(foot.X - 1, foot.Y - 32, 3, 2), Finial);
        bool ripple = (now / 260 + (ulong)army.Id) % 2 == 0;
        var flag = new Rect2(foot.X + (facingLeft ? -9 : 1), foot.Y - 30, 9, 7);
        canvas.DrawRect(flag.Grow(1), Ink);
        canvas.DrawRect(flag, banner);
        canvas.DrawRect(new Rect2(flag.Position.X, flag.Position.Y + 5, 9, 2), banner.Darkened(0.25f));
        canvas.DrawRect(new Rect2(flag.Position.X + (ripple ? 3 : 5), flag.Position.Y, 2, 7), banner.Lightened(0.18f));

        company.Sort((a, b) => a.Feet.Y.CompareTo(b.Feet.Y));
        foreach ((Vector2 feet, ImageTexture sheet, int frame, int k) in company)
        {
            Blit(canvas, sheet, _sprites.FrameRect(frame, sheet, army.Id * 7 + k), feet, size, facingLeft, new Color(0.92f, 0.92f, 0.92f));
        }

        if (army.Militia)
        {
            return;
        }

        int lead = marching && !afloat ? 1 + (int)((now / 150 + (ulong)army.Id) % 4) : 0;
        if (Commander(world, army) is { } commander)
        {
            Blit(canvas, commander, _sprites.FrameRect(lead), at + new Vector2(0, afloat ? -3 : 0), size, facingLeft, Colors.White);
        }
        else if (_sprites.ForGeneral(army.Culture) is { } general)
        {
            Blit(canvas, general, _sprites.FrameRect(lead), at + new Vector2(0, afloat ? -3 : 0), size, facingLeft, Colors.White);
        }
    }

    /// <summary>The army's figures by unit, the larger squads getting more of them, in a steady order.</summary>
    private static ContentId[] Companies(Army army, int figures)
    {
        var squads = army.Squads.Where(s => s.Count > 0).OrderByDescending(s => s.Count).ThenBy(s => s.Unit.Value, StringComparer.Ordinal).ToList();
        if (squads.Count == 0)
        {
            return Array.Empty<ContentId>();
        }

        int total = squads.Sum(s => s.Count);
        var picked = new List<ContentId>(figures);
        foreach (ArmySquad squad in squads)
        {
            int share = Math.Max(1, (int)Math.Round(figures * (double)squad.Count / total));
            for (int k = 0; k < share && picked.Count < figures; k++)
            {
                picked.Add(squad.Unit);
            }
        }

        while (picked.Count < figures)
        {
            picked.Add(squads[0].Unit);
        }

        // Interleave so the front rank shows the biggest squads and the kinds mix along the ranks.
        return picked.Select((unit, i) => (unit, i)).OrderBy(p => p.i % 2).ThenBy(p => p.i).Select(p => p.unit).ToArray();
    }

    /// <summary>The general's own chibi, matching their portrait (CommanderArt), or null for a levy.</summary>
    private ImageTexture? Commander(CampaignWorld world, Army army) =>
        army.General < 0 ? null : _sprites.Commanders.Of(world, army.General);

    private static void Blit(CanvasItem canvas, Texture2D sheet, Rect2 source, Vector2 feet, int size, bool facingLeft, Color modulate)
    {
        var rect = new Rect2(feet.X - size / 2f, feet.Y - size + 4, facingLeft ? -size : size, size);
        if (facingLeft)
        {
            rect.Position += new Vector2(size, 0);
        }

        canvas.DrawTextureRectRegion(sheet, rect, source, modulate);
    }
}
