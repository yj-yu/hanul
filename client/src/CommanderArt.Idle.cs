using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client;

public sealed partial class CommanderArt
{
    private readonly HashSet<ImageTexture> _misttowerIdleSources = new();
    private ImageTexture? _misttowerIdle;

    /// <summary>The front-facing Misttower travel sprite's alternate resting poses.</summary>
    internal (ImageTexture? Sheet, Rect2 Source) TravellerIdle(ImageTexture? sheet, Rect2 source, float seconds, int personId)
    {
        if (sheet is null || _misttowerIdle is not { } poses || !_misttowerIdleSources.Contains(sheet))
        {
            return (sheet, source);
        }

        // Separate the quiet cloth movement from the brief eyelid pose, with staggered timing for each person.
        float phase = seconds + (personId % 31) * 0.29f;
        float blink = phase % 10.6f;
        bool closed = !UiFx.Still && blink is (>= 3.12f and < 3.23f) or (>= 8.35f and < 8.46f);
        bool breath = !UiFx.Still && phase % 3.3f is >= 1.25f and < 2.1f;
        int at = (breath ? 2 : 0) + (closed ? 1 : 0);
        return (poses, new Rect2(at * _frameSize, 0, _frameSize, _frameSize));
    }

    internal void RegisterMisttowerIdle(Image sheet, ImageTexture texture)
    {
        _misttowerIdleSources.Add(texture);
        if (_misttowerIdle is not null)
        {
            return;
        }

        var region = new Rect2I(0, 0, _frameSize, _frameSize);
        using Image basePose = sheet.GetRegion(region);
        basePose.Convert(Image.Format.Rgba8);
        using Image poses = Image.CreateEmpty(_frameSize * 4, _frameSize, false, Image.Format.Rgba8);
        for (int i = 0; i < 4; i++)
        {
            using Image pose = (Image)basePose.Duplicate();
            // The new 40 px atlas has room for one eye pixel. The closed pose retains the painted eyelid below it.
            if ((i & 1) == 0)
            {
                pose.SetPixel(29, 10, basePose.GetPixel(29, 9).Darkened(0.25f));
            }

            if ((i & 2) != 0)
            {
                // Shift two highlights inside the robe, with no change to the silhouette or contact points.
                pose.SetPixel(28, 24, basePose.GetPixel(28, 25));
                pose.SetPixel(28, 25, basePose.GetPixel(28, 24));
                pose.SetPixel(29, 25, basePose.GetPixel(29, 24));
            }
            poses.BlitRect(pose, region, new Vector2I(i * _frameSize, 0));
        }
        _misttowerIdle = ImageTexture.CreateFromImage(poses);
    }
}
