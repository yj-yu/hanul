using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private static readonly ImageTexture?[] PorterLoads = new ImageTexture?[4];

    internal static Texture2D PorterTexture(bool grain, bool lead) =>
        PorterLoads[(grain ? 2 : 0) + (lead ? 1 : 0)] ??= PaintPorterLoad(grain, lead);

    // World pixels, including for TrySpritePixel and the flat street. The hand is
    // beside the belt and the staff passes outside the face on either walk frame.
    // Both loads centre at the same height. The lamp hangs two pixels lower and
    // the lead pennant adds eight pixels above, leaving the grip fixed.
    internal static Vector2 PorterOffset(bool grain, bool lead) => new(8f, lead ? -13f : -9f);

    internal void ShowPorter(Vector2 feet, bool grain, bool lead)
    {
        Texture2D load = PorterTexture(grain, lead);
        // Bias only in camera depth. The hand and the carrier share the same footing,
        // but the shoulder strap must not fight the actor's cutout in the depth buffer.
        Basis camera = _camera.GlobalTransform.Basis;
        Vector3 hand = SpriteOrigin(feet) + camera.Z * .25f;
        if (grain)
            AddContact(feet + GroundOffset(camera.X) * 7f, field: _fieldRelief != null, scale: .56f);
        AddBillboard(load, new Rect2(Vector2.Zero, load.GetSize()), hand, PorterOffset(grain, lead),
            grain ? new Color(.84f, .84f, .88f) : Colors.White, flip: false, markOcclusion: false);
    }

    private static ImageTexture? _postedLamp;
    internal static ImageTexture PostedLampTexture =>
        _postedLamp ??= PaintPorterLoad(grain: false, lead: true, posted: true);

    private static ImageTexture PaintPorterLoad(bool grain, bool lead, bool posted = false)
    {
        // The front bearer flies a split silk pennant. The bundled rice and the
        // caged paper light also differ in silhouette at night and in still mode.
        string[] pennant =
        [
            ".....g........",
            "....ghg.......",
            "....kwkcccttt.",
            "....kwthgcsscc",
            "....kwthscs..s",
            "....kwcthhcss.",
            "....kwsssssccs",
            "....kwk.....ss",
        ];
        string[] load = grain ?
        [
            "....kgk.gk....",
            "...kwhgggwk...",
            "....kcttck....",
            "...kwghggwk...",
            "..kghhghgawk..",
            ".kwgggggggawk.",
            ".kwaaaaaaaawk.",
            ".kctsssssstck.",
            ".kbccccccccbk.",
            "kffaaaaaaaafk.",
            ".kkbdwwwwdbk..",
            "...kkkkkkkk...",
        ] :
        [
            "....kgkkkkkk..",
            "....kwawwwwak.",
            "....kwk..gk...",
            "....kwk.kggk..",
            "....kwkkdbbdk.",
            "....kwkdgaagd.",
            "....kwkahhhga.",
            "....wwdagggad.",
            "...kwdkahhhga.",
            "..kwk.kghhhga.",
            ".khak.dagggad.",
            ".kwk..kdbbbdk.",
            ".kk.....kgk...",
            "........trc...",
            ".......rc.s...",
            ".......s......",
        ];
        // Stand the staff upright in a bronze foot. The loose cord
        // hangs above the base instead of touching the paving.
        if (posted) load =
        [
            .. load[..7],
            "....kwkagggad.",
            "....kwkahhhga.",
            "....kwkghhhga.",
            "....kwkagggad.",
            "....kwkdbbbdk.",
            "....kwk.kgk...",
            "....kwk.trc...",
            "....kwkrc.s...",
            "....kwks......",
            "....kwk.......",
            "...kagakk.....",
            "..kdwggadk....",
            ".kkbbbbbbkk...",
            "..kkkkkkkk....",
        ];
        const string ink = "kbdwaghtcsrf";
        Color[] colours =
        [
            new("#19182b"), new("#502837"), new("#894032"), new("#cb7941"),
            grain ? new("#ac6639") : new("#f9ab46"),
            grain ? new("#d19b59") : new("#ffdb76"),
            grain ? new("#ead1a1") : new("#fff8c6"),
            grain ? new("#80c2ba") : new("#ff8760"),
            grain ? new("#34778e") : new("#f33435"),
            grain ? new("#21566b") : new("#98203d"), new("#f7552d"), new("#f3b681")
        ];
        using var art = Image.CreateEmpty(load[0].Length, load.Length + (lead ? pennant.Length : 0), false, Image.Format.Rgba8);
        int y = 0;
        if (lead) Stamp(pennant);
        if (posted)
        {
            // Keep the road pennant. Only the paper below has gone dark.
            colours[ink.IndexOf('a')] = new("#9d5d42");
            colours[ink.IndexOf('g')] = new("#c49164");
            colours[ink.IndexOf('h')] = new("#e1c295");
        }
        Stamp(load);
        return RallyArt(art);

        void Stamp(string[] rows)
        {
            foreach (string row in rows)
            {
                for (int x = 0; x < row.Length; x++)
                    if (row[x] != '.') art.SetPixel(x, y, colours[ink.IndexOf(row[x])]);
                y++;
            }
        }
    }
}
