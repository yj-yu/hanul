using Godot;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private Texture2D? _cairnSprite;
    private bool _cairnSpriteLoaded;

    private void OrderFlatCairns(List<(float Y, Action Draw)> order, Vector2 offset)
    {
        if (SpatialActive || _mountainRelief is not { } relief)
        {
            return;
        }
        if (!_cairnSpriteLoaded)
        {
            _cairnSpriteLoaded = true;
            using var image = new Image();
            const string path = "res://assets/town/outdoors/mountain-cairn.png";
            if (image.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(path)) == Error.Ok)
            {
                _cairnSprite = ImageTexture.CreateFromImage(image);
            }
        }
        if (_cairnSprite is not { } sprite)
        {
            return;
        }

        foreach (FieldRelief.Cairn cairn in relief.Cairns)
        {
            if (InView(cairn.Feet, 30f))
            {
                Vector2 size = sprite.GetSize() * cairn.Scale;
                var rect = new Rect2((cairn.Feet + offset - new Vector2(size.X / 2f, size.Y - 2f)).Round(), size.Round());
                order.Add((FieldDepth(cairn.Feet), () => DrawTextureRect(sprite, rect, tile: false)));
            }
        }
    }
}
