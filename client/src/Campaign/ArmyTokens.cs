using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// Campaign-map army tokens, kept small so a crowded front still reads: the commanding general's own chibi
/// (CommanderArt, dressed like their portrait) before the realm's heraldic banner (Heraldry) flying from a pole, on a
/// soft shadow. A levy shows only its banner. The strength plaque is drawn by the scene under the feet.
/// </summary>
public sealed partial class ArmyTokens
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
    public void Draw(CanvasItem canvas, CampaignWorld world, Army army, Vector2 at, Color banner, bool marching, bool facingLeft, bool afloat, bool rear, float walked)
    {
        ulong now = Time.GetTicksMsec();
        float seconds = now / 1000f + army.Id * 0.41f;
        if (!afloat)
        {
            canvas.DrawRect(new Rect2(at.X - 7, at.Y + 2, 14, 2), Ground);
            canvas.DrawRect(new Rect2(at.X - 5, at.Y + 1, 10, 1), Ground);
        }

        // The banner: the general's house arms with the realm's colour at the hoist, or the realm's own (its ruling house's).
        bool levy = army.Militia;
        Color light = Colors.White;
        if (Column is { } lead && lead.Army == army && lead.Feet == at)
        {
            facingLeft = lead.Left;
            rear = lead.Rear;
            // The map's night wash is inherited through the clip. Light this
            // file like its counterpart on the road, leaving the land in shade.
            if (canvas.GetParent() is CanvasItem clip)
                light = new Color(1f / clip.Modulate.R, 1f / clip.Modulate.G, 1f / clip.Modulate.B);
            DrawColumn(canvas, lead, walked, seconds, light);
        }
        else
        {
            Standard standard = StandardAt(at, army, facingLeft, afloat);
            ImageTexture cloth = Heraldry.Shared.ArmyBanner(world, army, banner, standard.Width, standard.Height);
            Heraldry.DrawPole(canvas, standard.Foot, standard.PoleHeight, mobile: true);
            // Marching it streams out behind; at rest it hangs back over the general's shoulder and stirs.
            Heraldry.DrawFlying(canvas, cloth, standard.Hoist, seconds, marching ? 1.6f : 1f, standard.ToLeft, mobile: true);
        }
        if (levy)
        {
            return;
        }

        var person = army.General < 0 ? null : world.CharacterById(army.General);
        ImageTexture? directional = _sprites.ForCampaignCommander(world, army.Culture, person, rear);
        ImageTexture? sheet = directional ?? _sprites.Commanders.Of(world, person) ?? _sprites.ForGeneral(army.Culture);
        if (sheet is not null)
        {
            int frame = marching && !afloat
                ? UnitSprites.WalkFrame(walked, directional is not null, phaseOffset: army.Id & 3)
                : 0;
            Rect2 source = _sprites.CommanderFrameRect(frame, sheet, world, person);
            (ImageTexture? shown, Rect2 shownSource) = frame == 0 && person is not null
                ? _sprites.Commanders.TravellerIdle(sheet, source, now / 1000f, person.Id)
                : (sheet, source);
            DrawFigure(canvas, shown ?? sheet, shownSource, at + new Vector2(0, afloat ? -3 : 0), _sprites.FrameSize, facingLeft, light);
        }
    }

    internal bool Covers(Vector2 cursor, Vector2 at, Army army, bool facingLeft, bool afloat)
    {
        bool levy = army.Militia;
        if (!levy && !afloat && Column is { } lead && lead.Feet == at)
        {
            if (lead.Flag.HasPoint(cursor) || lead.Pole.HasPoint(cursor)) return true;
            foreach (var file in Files)
                if (file.Bounds.HasPoint(cursor)) return true;
            return new Rect2(at.X - 6, at.Y - 21, 12, 23).HasPoint(cursor);
        }
        Standard standard = StandardAt(at, army, facingLeft, afloat);
        Vector2 hoist = standard.Hoist;
        float flagLeft = standard.ToLeft ? hoist.X - standard.Width - 1f : hoist.X - 1f;
        // Include Woven's one-pixel border, the wave and the finial.
        var flag = new Rect2(flagLeft, hoist.Y - 3f, standard.Width + 2f, standard.Height + 6f);
        var pole = new Rect2(standard.Foot.X - 2f, hoist.Y - 4f, 4f, standard.PoleHeight + 3f);
        const float scale = UnitSprites.PersonDisplayScale;
        float feet = at.Y - (afloat ? 3f : 0f);
        var figure = new Rect2(at.X - 9f * scale, feet - (_sprites.FrameSize - 4f) * scale, 18f * scale, _sprites.FrameSize * scale);
        return flag.HasPoint(cursor) || pole.HasPoint(cursor) || (!levy && figure.HasPoint(cursor));
    }

    internal static bool ShortStandard(Army army) =>
        army.Node >= 0 && !army.Militia && army.State != ArmyState.InBattle;

    private Standard StandardAt(Vector2 at, Army army, bool facingLeft, bool afloat)
    {
        // The garrison's colours stand beside the officer. Keep the tall
        // standard on the road, in battle and on the deck of a ship.
        if (!afloat && ShortStandard(army))
            return new Standard(at + Vector2.Left * 8, 20, 13, 15, true);
        bool levy = army.Militia;
        int size = _sprites.FrameSize;
        // Rise above the commander's head and hold the banner behind the figure.
        Vector2 foot = levy
            ? at + new Vector2(0f, afloat ? -2f : 1f)
            : at + new Vector2((4 + size / 6) * (facingLeft ? 1f : -1f), afloat ? -3f : 0f);
        return new Standard(foot, levy ? 19 : Math.Max(27, size - 2), levy ? 8 : 13, levy ? 10 : 15, !facingLeft);
    }

    private readonly record struct Standard(Vector2 Foot, int PoleHeight, int Width, int Height, bool ToLeft)
    {
        public Vector2 Hoist => new(Foot.X + (ToLeft ? -1f : 1f), Foot.Y - PoleHeight + 1f);
    }

    internal static void DrawFigure(CanvasItem canvas, Texture2D sheet, Rect2 source, Vector2 feet, int frameSize, bool facingLeft, Color? light = null)
    {
        const float scale = UnitSprites.PersonDisplayScale;
        float size = frameSize * scale;
        var rect = new Rect2(feet.X - size / 2f, feet.Y - size + 4f * scale, facingLeft ? -size : size, size);
        // Godot 4 flips the UVs in place for a negative width. Moving the
        // rectangle as well put westbound riders a full frame off their feet.
        canvas.DrawTextureRectRegion(sheet, rect, source, light);
    }
}
