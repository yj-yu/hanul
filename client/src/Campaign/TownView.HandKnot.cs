using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private const string HandKnotInk = "PIV";
    private static readonly Color KnotCloth = new("#ff672e");
    private static readonly Color KnotSilk = new("#fff3c6");
    private static readonly Color KnotFold = new("#732039");

    // Tie the cloth before extending the grip and mirroring the tool.
    // The iron head, flame, book label and shield boss stay uncovered.
    private static void TieToolKnot(string[] rows, string? trade)
    {
        var (x, y) = trade switch
        {
            "smithy" => (2, 4),
            "harbour" => (3, 8),
            "school" => (2, 7),
            "temple" or "barracks" => (3, 7),
            _ => (3, 6),
        };
        TieHandKnot(rows, x, y, bowl: false);
    }

    // Two persimmon loops, an ivory binding and one longer end. Tuck
    // that end under the bowl. Recolour only existing opaque pixels on
    // a cache miss so both cameras keep the original silhouette and grip.
    private static void TieHandKnot(string[] rows, int x, int y, bool bowl)
    {
        Fold(0, bowl ? "P...P" : "PV.VP");
        Fold(1, "VPIPV");
        Fold(2, bowl ? ".I.P." : ".IVP.");
        if (!bowl) Fold(3, "...I.");

        void Fold(int line, string stitch)
        {
            var pixels = rows[y + line].ToCharArray();
            for (int i = 0; i < stitch.Length; ++i)
                if (stitch[i] != '.' && pixels[x + i] != '.') pixels[x + i] = stitch[i];
            rows[y + line] = new string(pixels);
        }
    }
}
