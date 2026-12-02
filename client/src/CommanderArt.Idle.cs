using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Faces;

namespace Hanul.Client;

public sealed partial class CommanderArt
{
    private readonly Dictionary<ImageTexture, ImageTexture> _idleSources = new();
    private readonly record struct IdlePixels(Vector2I Eye, Vector2I Lid, Vector2I Cloth, bool PaintOpen = false, bool AnimateBlink = true);

    /// <summary>Alternate resting poses for front-facing travellers with authored eyelids.</summary>
    internal (ImageTexture? Sheet, Rect2 Source) TravellerIdle(ImageTexture? sheet, Rect2 source, float seconds, int personId)
    {
        if (sheet is null || !_idleSources.TryGetValue(sheet, out ImageTexture? poses))
        {
            return (sheet, source);
        }

        // Separate the quiet cloth movement from the brief eyelid pose, with staggered timing for each person.
        float phase = seconds + (personId % 31) * 0.29f;
        float blink = phase % 10.6f;
        bool closed = !UiFx.Still && blink is (>= 3.12f and < 3.23f) or (>= 8.35f and < 8.46f);
        bool breath = !UiFx.Still && phase % 3.3f is >= 1.25f and < 2.1f;
        int at = (breath ? 2 : 0) + (closed ? 1 : 0);
        return (poses, new Rect2(at * _frameSize, source.Position.Y, _frameSize, _frameSize));
    }

    internal void RegisterTravellerIdle(Image sheet, ImageTexture texture, string key)
    {
        // The generic UnitSprites loader can also call this method with a battle atlas.
        // Validate at the registration boundary, not only in the story-sheet loader.
        if (!TravellerIdlePolicy.HasTravelGeometry(_frameSize, sheet.GetWidth(), sheet.GetHeight()))
        {
            return;
        }

        IdlePixels? pixels = key switch
        {
            "misttower_f_front" => new(default, default, new(28, 24), AnimateBlink: false),
            "misttower_m_front" => new(new(24, 9), new(21, 9), new(19, 24)),
            "barga_clans_f_front" => new(new(27, 8), new(26, 8), new(21, 21), PaintOpen: true),
            "barga_clans_m_front" => new(new(14, 12), new(14, 13), new(12, 21)),
            "dueok_fireisles_f_front" => new(new(27, 9), new(26, 8), new(24, 22), PaintOpen: true),
            "dueok_fireisles_m_front" => new(new(16, 10), new(17, 10), new(18, 28)),
            "yeoubi_markets_m_front" => new(new(22, 11), new(22, 12), new(18, 22), PaintOpen: true),
            "moraeiri_pack_f_front" => new(new(23, 13), new(22, 13), new(19, 23), PaintOpen: true),
            "haein_tidecourt_m_front" => new(new(23, 10), new(22, 10), new(16, 22), PaintOpen: true),
            "dolme_deephold_f_front" => new(new(24, 14), new(25, 13), new(21, 23)),
            "black_sails_m_front" => new(new(23, 10), new(22, 10), new(18, 23)),
            "garam_thrones_m_front" => new(new(21, 12), new(21, 13), new(16, 22)),
            "eldmark_f_front" => new(new(21, 10), new(20, 11), new(21, 22)),
            "seorihol_m_front" => new(new(24, 11), new(24, 10), new(19, 24)),
            "byeotnuri_m_front" => new(new(24, 11), new(24, 10), new(24, 23)),
            "mahadipa_f_front" => new(new(22, 13), new(22, 12), new(17, 27)),
            "solbaram_greatwood_m_front" => new(new(20, 12), new(20, 11), new(20, 26)),
            _ => null,
        };
        if (pixels is { } authored)
        {
            _idleSources.Add(texture, BuildTravellerIdle(sheet, authored));
        }
    }

    private ImageTexture BuildTravellerIdle(Image sheet, IdlePixels pixels)
    {
        var region = new Rect2I(0, 0, _frameSize, _frameSize);
        using Image poses = Image.CreateEmpty(_frameSize * 4, sheet.GetHeight(), false, Image.Format.Rgba8);
        for (int y = 0; y < sheet.GetHeight(); y += _frameSize)
        {
            using Image basePose = sheet.GetRegion(new Rect2I(0, y, _frameSize, _frameSize));
            basePose.Convert(Image.Format.Rgba8);
            for (int i = 0; i < 4; i++)
            {
                using Image pose = (Image)basePose.Duplicate();
                bool closed = (i & 1) != 0;
                if (pixels.AnimateBlink && closed != pixels.PaintOpen)
                {
                    Color eye = basePose.GetPixelv(pixels.Eye);
                    Color lid = basePose.GetPixelv(pixels.Lid);
                    if (TravellerIdlePolicy.CanMoveDetail(eye.A, lid.A))
                    {
                        pose.SetPixelv(pixels.Eye, pixels.PaintOpen ? lid.Darkened(0.25f) : lid);
                    }
                }

                if ((i & 2) != 0)
                {
                    // Move a highlight inside the robe. The shoulders, outline and boots stay anchored.
                    Vector2I below = pixels.Cloth + Vector2I.Down;
                    Color cloth = basePose.GetPixelv(pixels.Cloth);
                    Color next = basePose.GetPixelv(below);
                    if (TravellerIdlePolicy.CanMoveDetail(cloth.A, next.A))
                    {
                        pose.SetPixelv(pixels.Cloth, next);
                        pose.SetPixelv(below, cloth);
                    }
                }
                poses.BlitRect(pose, region, new Vector2I(i * _frameSize, y));
            }
        }
        return ImageTexture.CreateFromImage(poses);
    }
}
