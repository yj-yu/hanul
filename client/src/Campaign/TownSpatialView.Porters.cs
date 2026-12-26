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
        Vector3 hand = SpriteOrigin(feet) + _camera.GlobalTransform.Basis.Z * .25f;
        AddBillboard(load, new Rect2(Vector2.Zero, load.GetSize()), hand, PorterOffset(grain, lead),
            Colors.White, flip: false, markOcclusion: false);
    }

    private static ImageTexture PaintPorterLoad(bool grain, bool lead)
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
            "....kwgggk....",
            "....kcttsk....",
            "....khghgtk...",
            "...khggtchakt.",
            "..khghtcggakcs",
            ".kgggtcggawk.s",
            ".kgatcgagaak..",
            "khwtcggaawwk..",
            "kwdcaawwddk...",
            ".kbbddddbk....",
            "...kkkkkk.....",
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
        const string ink = "kbdwaghtcsr";
        Color[] colours =
        [
            new("#19182b"), new("#502837"), new("#894032"), new("#cb7941"),
            new("#f9ab46"), new("#ffdb76"), new("#fff8c6"),
            grain ? new("#86fff3") : new("#ff8760"),
            grain ? new("#2eaadb") : new("#f33435"),
            grain ? new("#1d4687") : new("#98203d"), new("#f7552d")
        ];
        using var art = Image.CreateEmpty(load[0].Length, load.Length + (lead ? pennant.Length : 0), false, Image.Format.Rgba8);
        int y = 0;
        if (lead) Stamp(pennant);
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
