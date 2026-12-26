using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private static ImageTexture? _emptySillBowl;
    private static readonly ImageTexture?[] WrappedBowls = new ImageTexture?[2];
    private static readonly ImageTexture?[] ReturnedStacks = new ImageTexture?[3];

    // The dark well and the crescent reflected in the glaze stay visible
    // above the cloth as the bowl moves from the doorstep to the tavern.
    private static readonly string[] EmptyRim =
    [
        "....kkkkkkk....",
        "...kwwwwwcck...",
        "..kwbbbbbccck..",
        "..kcbbbccdtwk..",
        "..kwwwwwwwwwk..",
    ];

    private static ImageTexture EmptyBowlArt() => _emptySillBowl ??= PaintPorcelain(
    [
        .. EmptyRim.Select(row => row[2..^2]),
        ".kcwcccbbk.",
        "..kccbbbk..",
        "...kkkkk...",
    ]);

    private static ImageTexture EmptyBowlInHand(BowlGrip grip)
    {
        // Match the full bowl's palm position in both the street and the window.
        bool left = grip == BowlGrip.Left;
        return WrappedBowls[left ? 0 : 1] ??= PaintPorcelain(
        [
            "...............",
            "...............",
            "...............",
            "...............",
            .. EmptyRim,
            left ? ".kfkcwcccbbkhk." : ".khkcwcccbbkfk.",
            left ? "kffakhhrrahrhkk" : "kkhrharrhhkaffk",
            left ? ".kaffkaaarhrak." : ".karhraaakffak.",
            left ? "..kkkkkkkkkhk.." : "..khkkkkkkkkk..",
        ]);
    }

    private static ImageTexture ReturnedBowlsArt(int count)
    {
        // The empty rack, cloth and bowls share one grounded silhouette,
        // so the legs, the gaps and both rims use the same depth and pick.
        if (ReturnedStacks[count] is { } cached) return cached;
        string[] top = count == 0 ?
        [
            "..kkkkkkkkkkkkkkk..",
            ".klllllllnnnlllnnk.",
            "klllnnnnnllllnnnnnk",
        ] :
        [
            .. EmptyRim.Select(row => $"..{row}.."),
            .. (count == 2 ? new[] { ".....kcwcccbbk.....", "....kckccbbbkck....", "....kwwkkkkkwwk...." } : Array.Empty<string>()),
            "...khkcwcccbbkrk...",
            "..khrhkccbbbkhrak..",
            "..kkrhrkkkkkarrkk..",
            ".klkkarhhrrhrakkmk.",
            "kllnnkkkkkkkkknnnnk",
        ];
        return ReturnedStacks[count] = PaintPorcelain(
        [
            .. top,
            "kllllllnnllllllnnnk",
            "knmmnmmmmmmmnmmmmmk",
            ".kkkkkkkkkkkkkkkkk.",
            "..knmk.......knmk..",
            "..knmkmmmmmmmknmk..",
            "..kmmkkkkkkkkkmmk..",
            "..kkkk.......kkkk..",
        ]);
    }

    private static ImageTexture PaintPorcelain(string[] rows) => PaintHandLoad(rows, "kwcbdthraflnm",
    [
        new("#241931"), new("#fffae6"), new("#62c8ed"), new("#315599"),
        new("#48aebd"), new("#b0f7ea"), new("#ff9466"), new("#e34542"),
        new("#912442"), new("#ffc59a"),
        new("#e5aa62"), new("#ad603e"), new("#66362d"),
    ]);
}
