using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// Campaign-map army tokens, kept small so a crowded front still reads: the commanding general's own chibi
/// (CommanderArt, dressed like their portrait) before the realm's heraldic banner (Heraldry) flying from a pole, on a
/// soft shadow. A levy shows only its banner. The strength plaque is drawn by the scene under the feet.
/// </summary>
public sealed class ArmyTokens
{
    private static readonly Color Ground = new(0f, 0f, 0f, 0.24f);

    private readonly UnitSprites _sprites;

    public ArmyTokens(UnitSprites sprites)
    {
        _sprites = sprites;
    }

    /// <summary>
    /// Draws one army standing with its feet on <paramref name="at"/>: the banner behind, flying away from the way it
    /// faces, and the general in front. Walking frames play while it marches.
    /// </summary>
    public void Draw(CanvasItem canvas, CampaignWorld world, Army army, Vector2 at, Color banner, bool marching, bool facingLeft, bool afloat)
    {
        int size = _sprites.FrameSize;
        ulong now = Time.GetTicksMsec();
        float dir = facingLeft ? -1f : 1f;
        float seconds = now / 1000f + army.Id * 0.41f;
        if (!afloat)
        {
            canvas.DrawRect(new Rect2(at.X - 7, at.Y + 2, 14, 2), Ground);
            canvas.DrawRect(new Rect2(at.X - 5, at.Y + 1, 10, 1), Ground);
        }

        // The banner: a realm's charge on its colour, a free band or outlaw keyed past the realms.
        int key = army.Faction >= 0 ? army.Faction : 100000 + army.Id;
        bool levy = army.Militia;
        int clothW = levy ? 8 : 13;
        int clothH = levy ? 10 : 15;
        // The standard rises a head above the general (the figure fills most of its frame), so the cloth flies clear.
        int poleHeight = levy ? 19 : Math.Max(27, size - 2);
        Vector2 foot = levy ? at + new Vector2(0, afloat ? -2 : 1) : at + new Vector2(-(4 + size / 6) * dir, afloat ? -3 : 0);
        Heraldry heraldry = Heraldry.Shared;
        ImageTexture cloth = heraldry.Banner(world, key, army.Culture, banner, clothW, clothH);
        Heraldry.DrawPole(canvas, foot, poleHeight);
        // Marching it streams out behind; at rest it hangs back over the general's shoulder and stirs.
        bool toLeft = !facingLeft;
        var hoist = new Vector2(foot.X + (toLeft ? -1 : 1), foot.Y - poleHeight + 1);
        Heraldry.DrawFlying(canvas, cloth, hoist, seconds, marching ? 1.6f : 1f, toLeft);
        if (levy)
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
