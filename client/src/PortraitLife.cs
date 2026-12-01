using System.Runtime.CompilerServices;
using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Faces;

namespace Hanul.Client;

/// <summary>What a portrait needs to come alive: whose it is (a seed for its own rhythm), its hair colour, how grey and
/// lined their years make it, and the eye band found on the bust (in the bust's pixels).</summary>
public sealed record PortraitMeta(EyeBand? Eyes, Color Hair, int Seed, float Grey, float Lines)
{
    /// <summary>A healed scar across the cheek and eye (a battle mark the person carries).</summary>
    public bool Scar { get; init; }

    /// <summary>A patch over a lost eye.</summary>
    public bool LostEye { get; init; }

    /// <summary>The person has died: the portrait is kept as a still, faded ink-wash likeness.</summary>
    public bool Departed { get; init; }

    /// <summary>An optional lower-garment region that can catch a quiet changing light.</summary>
    public Rect2? Fabric { get; init; }
}

/// <summary>
/// Living portraits with no extra art: one shader keeps the face anchored, closes the eye band found by
/// <see cref="PortraitEyes"/>, moves the lips as the person speaks, greys the hair and lines the face with the person's years, and lights the
/// silhouette with a warm key and a cool fill like the lit portraits of current games. Dialogue screens can tint it
/// with a mood (joy, anger, sorrow), dim the one not speaking and float a few motes of light behind it; a portrait
/// dissolves in when it first appears, and the portrait of someone who has died is kept still, in a faded ink wash.
/// </summary>
public static class PortraitLife
{
    private const string ShaderCode = """
        shader_type canvas_item;

        uniform vec4 region = vec4(0.0, 0.0, 1.0, 1.0);
        uniform vec2 px = vec2(64.0, 80.0);
        uniform vec4 eyes = vec4(0.0);
        uniform vec4 mouth = vec4(0.0);
        uniform float talk = 0.0;
        uniform vec3 skin = vec3(0.9, 0.75, 0.6);
        uniform vec3 hair = vec3(0.2, 0.15, 0.12);
        uniform float seed = 0.0;
        uniform float grey = 0.0;
        uniform float lines = 0.0;
        uniform float scar = 0.0;
        uniform float patch = 0.0;
        uniform float departed = 0.0;
        uniform float joy = 0.0;
        uniform float anger = 0.0;
        uniform float sorrow = 0.0;
        uniform float appear = 1.0;
        uniform float dim = 0.0;
        uniform float motes = 0.0;
        uniform float rim = 0.55;
        uniform vec3 key_light = vec3(1.0, 0.82, 0.55);
        uniform vec3 fill_light = vec3(0.55, 0.7, 1.0);
        uniform float life = 1.0;
        uniform float clock = -1.0;
        uniform vec4 fabric = vec4(0.0);

        float hash(vec2 p) {
            return fract(sin(dot(p, vec2(12.9898, 78.233)) + seed * 0.731) * 43758.5453);
        }

        // Same hue and about the same brightness, judged on chromaticity so light and shade both count.
        bool near(vec3 c, vec3 t, float tol) {
            float sc = c.r + c.g + c.b + 0.003;
            float st = t.r + t.g + t.b + 0.003;
            return distance(c.rg / sc, t.rg / st) < tol && sc > st * 0.45 && sc < st * 1.9;
        }

        // TEXTURE is only seen inside fragment(), so the lookup is a macro.
        #define AT(q) texture(TEXTURE, region.xy + (clamp((q), vec2(0.0), px - 1.0) + 0.5) / px * region.zw)

        varying vec2 portrait_uv;

        void vertex() {
            portrait_uv = (UV - region.xy) / region.zw;
        }

        void fragment() {
            // Interpolate inside this portrait in its own coordinates, independent of atlas height.
            vec2 local = floor(portrait_uv * px + vec2(0.002));
            vec2 p = local;
            float animation_time = clock >= 0.0 ? clock : TIME;
            float t = animation_time + seed * 7.31;
            bool hasEyes = eyes.z > 0.0;
            float neck = hasEyes ? eyes.y + eyes.w + 12.0 : px.y * 0.62;

            vec4 c = AT(p);

            // A slow breath catches a little light on the cloth while the face and silhouette stay fixed.
            if (life > 0.0 && fabric.z > 0.0 && c.a > 0.5) {
                vec2 sleeve = (p - fabric.xy + vec2(0.5)) / fabric.zw;
                if (sleeve.x > 0.0 && sleeve.x < 1.0 && sleeve.y > 0.0 && sleeve.y < 1.0) {
                    vec2 falloff = 4.0 * sleeve * (1.0 - sleeve);
                    c.rgb *= 1.0 + 0.028 * falloff.x * falloff.y * sin(t * 1.4);
                }
            }

            // A short eyelid motion leaves the face and bust in place.
            if (life > 0.0 && hasEyes && c.a > 0.5 && p.x >= eyes.x && p.x < eyes.x + eyes.z && p.y >= eyes.y && p.y < eyes.y + eyes.w) {
                float period = 3.6 + fract(seed * 0.618) * 2.8;
                float phase = mod(t, period);
                bool shut = phase < 0.11;
                bool halfway = phase < 0.028 || phase > 0.082;
                bool bottom = p.y >= eyes.y + eyes.w - 1.0;
                if (shut && (!halfway || p.y < eyes.y + 1.0) && !near(c.rgb, skin, 0.035)) {
                    vec3 lid = vec3(-1.0);
                    for (float d = 1.0; d <= 4.0; d += 1.0) {
                        vec4 above = AT(vec2(p.x, eyes.y - d));
                        if (above.a > 0.5 && near(above.rgb, skin, 0.05)) {
                            lid = above.rgb;
                            break;
                        }
                    }
                    for (float d = 0.0; d <= 2.0 && lid.r < 0.0; d += 1.0) {
                        vec4 below = AT(vec2(p.x, eyes.y + eyes.w + d));
                        if (below.a > 0.5 && near(below.rgb, skin, 0.05)) {
                            lid = below.rgb * 0.96;
                        }
                    }
                    // No lid skin above or below (hair or a hat brim at the band's end): leave the pixel open.
                    if (lid.r >= 0.0) {
                        vec3 closed = bottom ? mix(lid, c.rgb, 0.52) : lid;
                        c.rgb = mix(c.rgb, closed, halfway ? 0.54 : 0.86);
                    }
                }
            }

            // Only the skin just below the lips shifts when a dialogue portrait is speaking.
            bool inMouth = mouth.z <= 3.0 ? p.x >= mouth.x && p.x < mouth.x + mouth.z : p.x > mouth.x && p.x < mouth.x + mouth.z - 1.0;
            if (life > 0.0 && mouth.z > 0.0 && p.y == mouth.y + 1.0 && inMouth) {
                float beat = sin(animation_time * 11.0 + seed) * sin(animation_time * 4.3 + seed * 2.0);
                if (talk > 0.0 && beat > 0.12) {
                    vec4 lip = AT(vec2(p.x, mouth.y));
                    if (lip.a > 0.5 && !near(lip.rgb, skin, 0.04) && near(c.rgb, skin, 0.06)) {
                        c.rgb = mix(lip.rgb, vec3(0.28, 0.07, 0.1), 0.45);
                    }
                }
            }

            bool isSkin = c.a > 0.5 && near(c.rgb, skin, 0.04);

            // Years: hair greys in salt and pepper over the head, and fine lines come under the eyes and on the brow.
            if (grey > 0.0 && c.a > 0.5 && !near(c.rgb, skin, 0.08) && near(c.rgb, hair, 0.055) && p.y < neck + 6.0) {
                float l = dot(c.rgb, vec3(0.3, 0.59, 0.11));
                vec3 silver = vec3(0.4 + l * 0.6) * vec3(0.97, 0.98, 1.0);
                float streak = 0.7 + 0.3 * hash(vec2(floor(p.x / 2.0), floor(p.y / 3.0)));
                c.rgb = mix(c.rgb, silver, clamp(grey * streak, 0.0, 1.0));
            }
            if (lines > 0.0 && hasEyes && isSkin && p.x >= eyes.x + 1.0 && p.x < eyes.x + eyes.z - 1.0) {
                if (p.y == eyes.y + eyes.w + 1.0 && mod(p.x, 3.0) < 2.0) {
                    c.rgb *= 1.0 - 0.12 * lines;
                }
                if (lines > 0.45 && (p.y == eyes.y - 5.0 || p.y == eyes.y - 7.0) && mod(p.x + p.y, 4.0) < 3.0) {
                    c.rgb *= 1.0 - 0.09 * lines;
                }
            }

            // Battle marks the person carries: a healed scar down across the far eye and cheek, a patch over a lost
            // near eye (found as the dark pixels of the eye rows in the band's left half), with its strap.
            if (hasEyes && scar > 0.0 && isSkin) {
                float sx = eyes.x + eyes.z * 0.58;
                float d = (p.x - sx) - (p.y - eyes.y) * 0.45;
                if (p.y >= eyes.y - 5.0 && p.y <= eyes.y + eyes.w + 7.0) {
                    if (abs(d) < 0.5) {
                        c.rgb = mix(c.rgb, vec3(0.55, 0.22, 0.24), 0.7);
                    } else if (abs(d - 1.0) < 0.5) {
                        c.rgb = mix(c.rgb, vec3(0.72, 0.4, 0.4), 0.45);
                    } else if (abs(d + 1.0) < 0.5) {
                        c.rgb = min(c.rgb * 1.12 + 0.03, vec3(1.0));
                    }
                }
            }
            if (hasEyes && patch > 0.0 && c.a > 0.5) {
                float sum = 0.0;
                float count = 0.0;
                for (float x = 0.0; x < 24.0; x += 1.0) {
                    float qx = eyes.x + 2.0 + x;
                    if (qx >= eyes.x + eyes.z * 0.5) {
                        break;
                    }
                    for (float y = 0.0; y < 3.0; y += 1.0) {
                        vec4 q = AT(vec2(qx, eyes.y + y));
                        if (q.a > 0.5 && dot(q.rgb, vec3(0.3, 0.59, 0.11)) < dot(skin, vec3(0.3, 0.59, 0.11)) * 0.6) {
                            sum += qx;
                            count += 1.0;
                        }
                    }
                }
                if (count > 0.0) {
                    vec2 centre = vec2(floor(sum / count + 0.5), eyes.y + floor(eyes.w * 0.5));
                    vec2 o = (p - centre) / vec2(3.2, 2.6);
                    float strap = (p.y - centre.y) + (p.x - centre.x) * 0.38;
                    if (dot(o, o) <= 1.0) {
                        c.rgb = (o.x < -0.3 && o.y < -0.3) ? vec3(0.3, 0.24, 0.22) : vec3(0.12, 0.09, 0.09);
                    } else if (abs(strap + 0.0) < 0.55 && abs(p.x - centre.x) < 14.0 && (p.y < centre.y)) {
                        c.rgb = vec3(0.16, 0.12, 0.11);
                    } else if (abs(strap) < 0.55 && p.x > centre.x && p.x < eyes.x + eyes.z && isSkin) {
                        c.rgb = vec3(0.16, 0.12, 0.11);
                    }
                }
            }

            // Mood: a flush for joy, a darker, hotter face for anger, a cold grey for sorrow.
            if (hasEyes && isSkin && joy > 0.0 && p.y >= eyes.y + eyes.w + 1.0 && p.y <= eyes.y + eyes.w + 3.0) {
                // A flush on each cheek under the outer ends of the eye band, dithered at its edge.
                float fromLeft = p.x - eyes.x - 1.0;
                float fromRight = eyes.x + eyes.z - 2.0 - p.x;
                float edge = min(abs(fromLeft - 2.0), abs(fromRight - 2.0));
                if (edge < 2.0 && (edge < 1.0 || mod(p.x + p.y, 2.0) < 1.0)) {
                    c.rgb = mix(c.rgb, vec3(0.96, 0.5, 0.55), 0.24 * joy);
                }
            }
            c.rgb *= 1.0 + 0.06 * joy - 0.1 * anger;
            c.rgb = mix(c.rgb, c.rgb * vec3(1.12, 0.9, 0.86), 0.5 * anger);
            float g = dot(c.rgb, vec3(0.3, 0.59, 0.11));
            c.rgb = mix(c.rgb, vec3(g) * vec3(0.84, 0.9, 1.04), 0.2 * sorrow) * (1.0 - 0.07 * sorrow);

            // Keep the same key and fill throughout a dialogue.
            if (c.a > 0.5 && rim > 0.0) {
                vec3 keyColour = mix(key_light, vec3(1.0, 0.35, 0.25), anger * 0.7);
                if (AT(p + vec2(1.0, 0.0)).a < 0.5) {
                    c.rgb = mix(c.rgb, keyColour, 0.36 * rim);
                } else if (AT(p + vec2(0.0, -1.0)).a < 0.5) {
                    c.rgb = mix(c.rgb, keyColour, 0.15 * rim);
                }
                if (AT(p - vec2(1.0, 0.0)).a < 0.5) {
                    c.rgb = mix(c.rgb, fill_light, 0.3 * rim);
                }
            }

            // Motes of light drifting up behind the bust.
            if (c.a < 0.5 && motes > 0.0 && fabric.z <= 0.0) {
                vec2 cell = floor(vec2(local.x / 9.0, (local.y + TIME * 5.0) / 9.0));
                vec2 spot = floor(vec2(hash(cell + 1.3), hash(cell + 7.1)) * 9.0);
                vec2 inCell = vec2(mod(local.x, 9.0), floor(mod(local.y + TIME * 5.0, 9.0)));
                if (hash(cell) < 0.22 && inCell == spot) {
                    float twinkle = 0.5 + 0.5 * sin(TIME * 4.0 + hash(cell) * 30.0);
                    c = vec4(key_light, 0.55 * motes * twinkle);
                }
            }

            // The departed: the likeness settles into a faded ink wash on old paper, dark lines kept, colour gone.
            if (departed > 0.0) {
                float ink = dot(c.rgb, vec3(0.3, 0.59, 0.11));
                vec3 wash = mix(vec3(0.15, 0.14, 0.17), vec3(0.88, 0.83, 0.74), smoothstep(0.05, 0.85, ink));
                c.rgb = mix(c.rgb, wash, 0.88 * departed);
            }

            c.rgb *= 1.0 - 0.38 * dim;

            // Appearing: the bust dissolves in from scattered pixels with a brief flash.
            if (appear < 1.0) {
                if (hash(local * 0.37 + 3.0) > appear * 1.15) {
                    c.a = 0.0;
                }
                c.rgb = mix(c.rgb, vec3(1.0), (1.0 - appear) * 0.6);
            }

            COLOR = c;
        }
        """;

    private static readonly ConditionalWeakTable<Texture2D, PortraitMeta> Metas = new();
    private static readonly Dictionary<(ulong, Rect2I), EyeBand?> EyeCache = new();
    private static readonly Dictionary<ulong, Image> Images = new();
    private static Shader? _shader;

    /// <summary>Remembers what a portrait texture shows.</summary>
    public static void Note(Texture2D picture, PortraitMeta meta) => Metas.AddOrUpdate(picture, meta);

    /// <summary>What was noted for a portrait texture, or null.</summary>
    public static PortraitMeta? MetaOf(Texture2D? picture) =>
        picture is not null && Metas.TryGetValue(picture, out PortraitMeta? meta) ? meta : null;

    /// <summary>
    /// The eye band of a bust texture (found once and cached by the pixels it covers), or null when the picture has no
    /// readable image or no face.
    /// </summary>
    public static EyeBand? EyesOf(Texture2D picture, Rgb skinHint)
    {
        (Texture2D root, Rect2 rect) = Root(picture);
        var key = (root.GetRid().Id, new Rect2I((Vector2I)rect.Position, (Vector2I)rect.Size));
        if (EyeCache.TryGetValue(key, out EyeBand? known))
        {
            return known;
        }

        EyeBand? found = null;
        if (ImageOf(root) is { } image)
        {
            Image part = image.GetRegion(key.Item2);
            part.Convert(Image.Format.Rgba8);
            found = PortraitEyes.Find(part.GetData(), part.GetWidth(), part.GetHeight(), skinHint);
        }

        EyeCache[key] = found;
        return found;
    }

    internal static (Rect2I Visible, Rect2I Crown) VisibleBounds(Texture2D picture)
    {
        (Texture2D root, Rect2 region) = Root(picture);
        var cell = new Rect2I((Vector2I)region.Position, (Vector2I)region.Size);
        if (ImageOf(root) is not { } image)
        {
            return (new Rect2I(Vector2I.Zero, cell.Size), default);
        }

        using Image part = image.GetRegion(cell);
        Rect2I visible = part.GetUsedRect();
        if (!visible.HasArea() || visible.Size.Y >= cell.Size.X)
        {
            return (visible, default);
        }

        // The upper silhouette can include a wide brim, feather or hair even on a short bust.
        var rows = new Rect2I(0, visible.Position.Y, cell.Size.X, Math.Max(1, visible.Size.Y / 3));
        using Image crown = part.GetRegion(rows);
        return (visible, crown.GetUsedRect());
    }

    /// <summary>Notes a root image that is already in memory, so finding eyes does not read it back from the GPU.</summary>
    public static void KeepImage(Texture2D root, Image image) => Images[root.GetRid().Id] = image;

    private static Image? ImageOf(Texture2D root)
    {
        ulong id = root.GetRid().Id;
        if (!Images.TryGetValue(id, out Image? image))
        {
            image = root.GetImage();
            if (image is not null)
            {
                Images[id] = image;
            }
        }

        return image;
    }

    /// <summary>The texture a picture finally samples and the rectangle of it the picture covers, through atlases.</summary>
    public static (Texture2D Root, Rect2 Rect) Root(Texture2D picture)
    {
        if (picture is AtlasTexture atlas && atlas.Atlas is { } inner)
        {
            (Texture2D root, Rect2 rect) = Root(inner);
            return (root, new Rect2(rect.Position + atlas.Region.Position, atlas.Region.Size));
        }

        return (picture, new Rect2(Vector2.Zero, picture.GetSize()));
    }

    /// <summary>
    /// Brings a portrait to life when it has a meta (a person's bust), and dissolves it in; anything else is left as it
    /// is. Returns the material so a screen can set a mood or dim it.
    /// </summary>
    public static ShaderMaterial? Attach(TextureRect rect, Texture2D? picture, float motes = 0f, bool animate = true)
    {
        if (picture is null || MetaOf(picture) is not { } meta)
        {
            return null;
        }

        (Texture2D root, Rect2 area) = Root(picture);
        Vector2 size = root.GetSize();
        _shader ??= new Shader { Code = ShaderCode };
        var material = new ShaderMaterial { Shader = _shader };
        material.SetShaderParameter("region", new Vector4(area.Position.X / size.X, area.Position.Y / size.Y, area.Size.X / size.X, area.Size.Y / size.Y));
        material.SetShaderParameter("px", area.Size);
        if (meta.Eyes is { } eyes)
        {
            // Eye and mouth coordinates are local to the displayed portrait region.
            material.SetShaderParameter("eyes", new Vector4(eyes.X, eyes.Y, eyes.W, eyes.H));
            material.SetShaderParameter("skin", new Vector3(eyes.Skin.R / 255f, eyes.Skin.G / 255f, eyes.Skin.B / 255f));
            if (eyes.MouthW > 0)
            {
                material.SetShaderParameter("mouth", new Vector4(eyes.MouthX, eyes.MouthY, eyes.MouthW, 0f));
            }
        }

        material.SetShaderParameter("hair", new Vector3(meta.Hair.R, meta.Hair.G, meta.Hair.B));
        material.SetShaderParameter("seed", (float)(meta.Seed % 997));
        material.SetShaderParameter("grey", meta.Grey);
        material.SetShaderParameter("lines", meta.Lines);
        material.SetShaderParameter("scar", meta.Scar ? 1f : 0f);
        material.SetShaderParameter("patch", meta.LostEye ? 1f : 0f);
        material.SetShaderParameter("departed", meta.Departed ? 1f : 0f);
        material.SetShaderParameter("motes", meta.Departed ? 0f : motes);
        bool painted = meta.Fabric is { };
        material.SetShaderParameter("life", UiFx.Still || meta.Departed || !animate || (painted && GameOptions.LowGraphics) ? 0f : 1f);
        if (meta.Fabric is { } fabric)
        {
            material.SetShaderParameter("fabric", new Vector4(fabric.Position.X, fabric.Position.Y, fabric.Size.X, fabric.Size.Y));
        }

        if (meta.Departed || painted)
        {
            material.SetShaderParameter("rim", 0f);
        }

        rect.Material = material;
        if (!UiFx.Still && !painted)
        {
            material.SetShaderParameter("appear", 0f);
            rect.CreateTween().TweenMethod(Callable.From<float>(a => material.SetShaderParameter("appear", a)), 0f, 1f, 0.45)
                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        }

        return material;
    }

    /// <summary>The living portrait's material inside a portrait frame, or null.</summary>
    public static ShaderMaterial? MaterialOf(Control? frame)
    {
        if (frame is null)
        {
            return null;
        }

        foreach (Node child in frame.GetChildren())
        {
            if (child is TextureRect { Material: ShaderMaterial material } && material.Shader == _shader)
            {
                return material;
            }
        }

        return null;
    }

    /// <summary>Tints a living portrait with a mood (each 0 to 1), easing into it.</summary>
    public static void SetMood(ShaderMaterial? material, float joy, float anger, float sorrow)
    {
        if (material is null)
        {
            return;
        }

        material.SetShaderParameter("joy", joy);
        material.SetShaderParameter("anger", anger);
        material.SetShaderParameter("sorrow", sorrow);
    }

    /// <summary>Moves a living portrait's lips as if speaking for a while (a line of dialogue).</summary>
    public static void Speak(ShaderMaterial? material, Node owner, double seconds)
    {
        if (material is null)
        {
            return;
        }

        material.SetShaderParameter("talk", 1f);
        owner.CreateTween().TweenCallback(Callable.From(() => material.SetShaderParameter("talk", 0f))).SetDelay(seconds);
    }

    /// <summary>Dims a living portrait (the one not speaking) or brings it back up.</summary>
    public static void SetDim(ShaderMaterial? material, float dim) => material?.SetShaderParameter("dim", dim);

    /// <summary>How grey and lined a person of this age is drawn, given the age band their bust was painted at.</summary>
    public static (float Grey, float Lines) Years(int age, string band)
    {
        float lines = Math.Clamp((age - 34) / 40f, 0f, 1f);
        float grey = band == "elder" ? 0f : Math.Clamp((age - 42) / 28f, 0f, 0.9f);
        return (grey, lines);
    }
}
