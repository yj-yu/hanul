using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client;

public sealed partial class CommanderArt
{
    private readonly Dictionary<ImageTexture, ImageTexture> _misttowerIdleSources = new();
    private readonly Dictionary<bool, ImageTexture> _misttowerIdlePoses = new();

    /// <summary>The front-facing Misttower travel sprite's alternate resting poses.</summary>
    internal (ImageTexture? Sheet, Rect2 Source) TravellerIdle(ImageTexture? sheet, Rect2 source, float seconds, int personId)
    {
        if (sheet is null || !_misttowerIdleSources.TryGetValue(sheet, out ImageTexture? poses))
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

    internal void RegisterMisttowerIdle(Image sheet, ImageTexture texture, bool female)
    {
        if (!_misttowerIdlePoses.TryGetValue(female, out ImageTexture? poses))
        {
            poses = BuildMisttowerIdle(sheet, female);
            _misttowerIdlePoses.Add(female, poses);
        }
        _misttowerIdleSources.Add(texture, poses);
    }

    private ImageTexture BuildMisttowerIdle(Image sheet, bool female)
    {

        var region = new Rect2I(0, 0, _frameSize, _frameSize);
        using Image basePose = sheet.GetRegion(region);
        basePose.Convert(Image.Format.Rgba8);
        using Image poses = Image.CreateEmpty(_frameSize * 4, _frameSize, false, Image.Format.Rgba8);
        for (int i = 0; i < 4; i++)
        {
            using Image pose = (Image)basePose.Duplicate();
            // Each authored head position has a one-pixel eyelid change.
            bool closed = (i & 1) != 0;
            if (female && !closed)
            {
                pose.SetPixel(29, 10, basePose.GetPixel(29, 9).Darkened(0.25f));
            }
            else if (!female && closed)
            {
                pose.SetPixel(24, 9, basePose.GetPixel(21, 9));
            }

            if ((i & 2) != 0)
            {
                // Move a highlight inside the robe. The shoulders, outline and boots stay anchored.
                int x = female ? 28 : 19;
                pose.SetPixel(x, 24, basePose.GetPixel(x, 25));
                pose.SetPixel(x, 25, basePose.GetPixel(x, 24));
            }
            poses.BlitRect(pose, region, new Vector2I(i * _frameSize, 0));
        }
        return ImageTexture.CreateFromImage(poses);
    }
}
