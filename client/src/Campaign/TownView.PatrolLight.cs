using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private void StagePatrolLight(TownSpatialView view, Npc npc, bool left)
    {
        if (npc == _gateHost || (npc.Role != NpcRole.Watch && !npc.CarriesNewsLight)) return;
        float lift = npc.Moving && !UiFx.Still && !GameOptions.LowGraphics
            ? Mathf.Sin(npc.Walked * Mathf.Tau / 24f) : 0f;
        view.HangPaperLight(left, npc.CarriesNewsLight, lift);
    }
}

internal sealed partial class TownSpatialView
{
    // Offsets and ink are in the actor's atlas pixels, measured from the feet.
    // Keep them with the *drawn* pose. A skipped frame must not move the target.
    private readonly record struct ActorAttachment(string[]? Dots, Vector2 Centre, bool Left)
    {
        public float Bias => Dots == null ? 0 : .08f;

        public bool Covers(Vector2 at)
        {
            if (Dots == null) return false;
            Vector2 pixel = at - Centre + new Vector2(Dots[0].Length, Dots.Length) * .5f;
            if (pixel.X < 0 || pixel.Y < 0 || pixel.Y >= Dots.Length || pixel.X >= Dots[0].Length) return false;
            int x = (int)pixel.X;
            return Dots[(int)pixel.Y][Left ? Dots[0].Length - 1 - x : x] != '.';
        }
    }

    internal bool WindowAttachmentAt(int index, Vector2 feet, Vector2 screen, out float depth)
    {
        depth = 0;
        if ((uint)index >= (uint)_visibleBillboards) return false;
        var actor = _billboards[index];
        if (actor.Attachment.Dots is not { } dots) return false;
        var size = new Vector2(dots[0].Length, dots.Length) * actor.PixelSize;
        var centre = actor.Attachment.Centre * actor.PixelSize;
        Vector2 sample = ((screen * _renderDensity).Floor() + Vector2.One * .5f) / _renderDensity;
        if (!TrySpritePixel(sample, feet, size, centre, out var pixel, out depth)) return false;
        depth -= actor.Attachment.Bias;
        return actor.Attachment.Covers((pixel + centre - size * .5f) / actor.PixelSize);
    }

    // A very small depth bias brings a held object in front of its own sleeve.
    // Scale about the eye as well, so the colour and pick still occupy precisely
    // the same pixels, even at the near edge of a perspective street.
    private Transform3D AttachToActor(BillboardSlot actor, ActorAttachment piece)
    {
        actor.Attachment = piece;
        Transform3D eye = _camera.GlobalTransform;
        float scale = actor.PixelSize;
        Vector3 origin = actor.Feet;
        float bias = piece.Bias;
        if (RoomView) origin += eye.Basis.Z * bias;
        else
        {
            Vector3 ray = origin - eye.Origin;
            float ratio = 1f - bias / Mathf.Max(CameraNear, -ray.Dot(eye.Basis.Z));
            origin = eye.Origin + ray * ratio;
            scale *= ratio;
        }
        Basis axes = eye.Basis.Scaled(Vector3.One * scale);
        return new Transform3D(axes, origin + axes.X * piece.Centre.X - axes.Y * piece.Centre.Y);
    }

    // One shared stencil for the guard's ochre paper and the messenger's
    // jade silk. Only the opaque part of the 14 x 24 print belongs to a click.
    private static readonly string[] PaperDots =
    [
        "....bb........",
        "....bwwwbb....",
        "....kb..kb....",
        "....kb..bb....",
        "....kb.bwwb...",
        "....kkkbbbbkk.",
        "...kbwgggggwbk",
        "...kbghhhghgbk",
        "...kbghhhghgbk",
        "...kbghhhghgbk",
        "...kbghhhghgbk",
        "...kbwgggggwbk",
        "...kkkkbbbbkk.",
        "...kb..bwwb...",
        "...kb...rr....",
        "...kb...gr....",
        "..kb....rr....",
        "..kb....rrr...",
        "..kb....r.r...",
        ".kb.......r...",
        ".kb...........",
        ".kb...........",
        "kb............",
        "kk............",
    ];

    private static readonly Lazy<QuadMesh> PaperQuad = new(() =>
    {
        int width = PaperDots[0].Length, height = PaperDots.Length;
        using var silk = Image.CreateEmpty(width * 2, height, false, Image.Format.Rgba8);
        silk.Fill(Colors.Transparent);
        const string keys = "kbwghr";
        Color[] amber = [new("#261b29"), new("#77432b"), new("#de823d"), new("#ffcb65"), new("#fff5ba"), new("#cc4722")];
        Color[] jade = [new("#201e2e"), new("#754328"), new("#238568"), new("#4beed3"), new("#e7fff0"), new("#fe6343")];
        for (int y = 0; y < height; ++y)
        for (int x = 0; x < width; ++x)
        {
            int key = keys.IndexOf(PaperDots[y][x]);
            if (key < 0) continue;
            silk.SetPixel(x, y, amber[key]);
            silk.SetPixel(x + width, y, jade[key]);
        }
        var material = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode unshaded, cull_disabled, depth_prepass_alpha;
                    uniform sampler2D paper : source_color, filter_nearest, repeat_disable;
                    varying vec3 design;

                    void vertex() {
                        design = INSTANCE_CUSTOM.rgb;
                    }

                    void fragment() {
                        vec2 size = vec2(textureSize(paper, 0)) * vec2(.5, 1.0);
                        vec2 p = (UV - .5) * 48.0;
                        vec2 cell = floor(p + size * .5);
                        vec4 ink = vec4(0.0);
                        if (all(greaterThanEqual(cell, vec2(0.0))) && all(lessThan(cell, size))) {
                            if (design.y > .5) cell.x = size.x - 1.0 - cell.x;
                            vec2 at = (cell + .5) / size;
                            ink = texture(paper, vec2((at.x + design.x) * .5, at.y));
                        }
                        // The soft edge tests the same depth as the paper, but
                        // never writes over the background in the depth prepass.
                        vec2 glow = (p - vec2(mix(1.5, -1.5, design.y), -3.0)) / 20.0;
                        float fade = max(0.0, 1.0 - length(glow));
                        vec3 flame = mix(vec3(1.0, .58, .17), vec3(.14, 1.0, .74), design.x);
                        ALBEDO = mix(flame, ink.rgb, ink.a);
                        ALPHA = max(ink.a, fade * fade * design.z);
                    }
                    """,
            },
        };
        material.SetShaderParameter("paper", ImageTexture.CreateFromImage(silk));
        return new QuadMesh { Size = Vector2.One * 48f, Material = material };
    });

    private readonly List<(Transform3D Pose, Color Design)> _paperLights = new();
    private MultiMesh? _paperBatch;

    internal void HangPaperLight(bool left, bool news, float lift)
    {
        var actor = _billboards[_used - 1];
        var centre = new Vector2(left ? -12 : 12, (news ? -21 : -18) + lift);
        var pose = AttachToActor(actor, new ActorAttachment(PaperDots, centre, left));
        float strength = news ? .47f : .38f * (RoomView ? BeyondDoor.Moon : _streetMoon);
        _paperLights.Add((pose, new Color(news ? 1f : 0f, left ? 1f : 0f, strength, 1f)));
    }

    // One batch per viewport, shared by every visible hand. No individual
    // lights, sprite nodes, separate silhouettes or per-frame image readbacks.
    private void PresentPaperLights()
    {
        int count = _paperLights.Count;
        if (_paperBatch == null)
        {
            if (count == 0) return;
            _paperBatch = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseCustomData = true,
                Mesh = PaperQuad.Value,
            };
            _viewport.AddChild(new MultiMeshInstance3D
            {
                Multimesh = _paperBatch,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }
        if (_paperBatch.InstanceCount < count) _paperBatch.InstanceCount = Math.Max(8, count * 2);
        for (int i = 0; i < count; ++i)
        {
            var item = _paperLights[i];
            _paperBatch.SetInstanceTransform(i, item.Pose);
            _paperBatch.SetInstanceCustomData(i, item.Design);
        }
        if (_paperBatch.VisibleInstanceCount != count) _paperBatch.VisibleInstanceCount = count;
    }
}
