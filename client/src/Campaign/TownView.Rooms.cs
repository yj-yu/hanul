using Godot;

namespace Hanul.Client.Campaign;

/// <summary>
/// What makes a room lived in, laid over its working furniture: woven rugs on the floor, kegs and wine shelves in the
/// tavern, books and a painted screen in the school, incense and blossom in the temple, a cat asleep by the fire.
/// Pieces come from the Higgsfield streets sheet (ir_*); a missing piece is simply left out. Presentation only.
/// </summary>
public sealed partial class TownView
{
    private readonly List<Adornment> _adornments = new();

    /// <summary>Lays the venue's rugs and small things; x is from the room's left, y from the top of the floor.</summary>
    private void Adorn(RoomLayout layout, string venue)
    {
        float mid = RoomWidth / 2f;
        void Rug(string piece, float x, float y) => layout.Adornments.Add(new Adornment("ir_" + piece, new Vector2(x, RoomWall + y), Flat: true));
        void Add(string piece, float x, float y) => layout.Adornments.Add(new Adornment("ir_" + piece, new Vector2(x, RoomWall + y), Flat: false));
        void OnWall(string piece, float x) => layout.Adornments.Add(new Adornment("ir_" + piece, new Vector2(x, RoomWall - 4), Flat: false));
        switch (venue)
        {
            case "home":
                Rug("rug_long", mid - 39, 73);
                Rug("rug_round", mid + 48, 77);
                Add("screen", mid - 39, 38);
                Add("bookcase", mid + 35, 12);
                Add("pot", 22, 21);
                Add("vase", mid - 71, 41);
                Add("cat", 47, 39);
                Add("plant", 16, 126);
                Add("cushions", mid + 48, 98);
                Add("tea", mid + 91, 83);
                OnWall("herbs", 72);
                break;
            case "tavern":
                Rug("rug_round", 190, 96);
                Add("kegs", RoomWidth - 78, 16);
                OnWall("wine_shelf", 150);
                OnWall("herbs", RoomWidth - 104);
                Add("pot", RoomWidth - 18, 34);
                Add("cat", RoomWidth - 64, 40);
                Add("plant", 14, 132);
                if (_sheets?.Culture is "eldmark" or "seorihol")
                {
                    Add("lantern_stand", RoomWidth - 24, 91);
                }
                break;
            case "market":
                Rug("rug_long", mid, 84);
                Add("sacks", MarketPile.X, MarketPile.Y - RoomWall);
                Add("kegs", RoomWidth - 30, 128);
                OnWall("herbs", 100);
                OnWall("herbs", RoomWidth - 100);
                Add("vase", mid, 18);
                break;
            case "smithy":
                OnWall("spears", 90);
                OnWall("spears", RoomWidth - 90);
                Add("kegs", 22, 70);
                Add("sacks", RoomWidth - 22, 70);
                break;
            case "temple":
                Rug("rug_long", mid, 110);
                Add("incense", mid - 70, 40);
                Add("incense", mid + 70, 40);
                Add("vase", 24, 30);
                Add("vase", RoomWidth - 24, 30);
                Add("cushions", mid - 30, 120);
                Add("cushions", mid + 30, 120);
                break;
            case "school":
                Add("bookcase", 80, 16);
                Add("bookcase", RoomWidth - 80, 16);
                Add("screen", mid + 50, 18);
                Add("plant", 14, 132);
                Add("tea", RoomWidth - 30, 130);
                OnWall("birdcage", mid - 50);
                break;
            case "yard":
                OnWall("spears", 120);
                Add("sacks", RoomWidth - 24, 130);
                Add("kegs", 24, 130);
                break;
            case "office":
                Rug("rug_long", mid, 70);
                Add("screen", mid, 6);
                Add("bookcase", 84, 16);
                OnWall("spears", RoomWidth - 90);
                Add("vase", RoomWidth - 20, 120);
                Add("plant", 16, 120);
                break;
            case "barracks":
                OnWall("spears", 150);
                OnWall("spears", 180);
                Add("pot", RoomWidth - 40, 110);
                Add("sacks", 30, 130);
                Add("chest_brass", 140, 30);
                break;
            case "harbour":
                Add("kegs", 30, 130);
                Add("sacks", 80, 132);
                OnWall("birdcage", 120);
                Add("plant", RoomWidth - 16, 132);
                break;
            default:
                Rug("rug_round", 110, 70);
                Rug("rug_round", 220, 70);
                Add("kegs", 100, 16);
                Add("lantern_stand", RoomWidth - 20, 120);
                Add("cushions", 160, 120);
                Add("cat", 30, 120);
                break;
        }
    }

    private TownSprite? RoomAdornment(Adornment adornment, StreetProps props) =>
        _sheets?.Piece(adornment.Piece) ?? props.Sprite(adornment.Piece);

    /// <summary>The rugs, under everyone.</summary>
    private void PaintRugs(Node2D canvas, StreetProps props)
    {
        foreach (Adornment a in _adornments)
        {
            if (a.Flat && RoomAdornment(a, props) is { } sprite)
            {
                var at = new Vector2(Mathf.Round(a.Feet.X - sprite.Width / 2f), Mathf.Round(a.Feet.Y - sprite.Height / 2f));
                canvas.DrawTextureRectRegion(sprite.Sheet, new Rect2(at, sprite.Source.Size), sprite.Source);
            }
        }
    }

    /// <summary>The standing pieces, sorted in with the furniture and the people by where their feet are.</summary>
    private void QueueAdornments(Node2D canvas, StreetProps props, List<(float Y, Action Draw)> order)
    {
        foreach (Adornment a in _adornments)
        {
            if (a.Flat || RoomAdornment(a, props) is not { } sprite)
            {
                continue;
            }

            Adornment piece = a;
            order.Add((piece.Feet.Y, () =>
            {
                var at = new Vector2(Mathf.Round(piece.Feet.X - sprite.Width / 2f), Mathf.Round(piece.Feet.Y - sprite.Height));
                canvas.DrawTextureRectRegion(sprite.Sheet, new Rect2(at, sprite.Source.Size), sprite.Source);
            }));
        }
    }

    /// <summary>A small thing in a room: a rug lies flat under everything, the rest stand.</summary>
    private readonly record struct Adornment(string Piece, Vector2 Feet, bool Flat);
}
