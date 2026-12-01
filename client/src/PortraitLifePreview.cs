using Godot;
using Hanul.Shared.Faces;

namespace Hanul.Client;

/// <summary>
/// A developer screen for the living portraits (--portrait-life=&lt;folder&gt;): a few banked busts held still at set
/// moments (at rest, garment lit, lips parted, joy, anger, sorrow, aged 50 and 72, departed), saved as stills.png in the folder,
/// then 60 frames of them alive (live000.png …).
/// </summary>
public partial class PortraitLifePreview : Node
{
    private readonly List<ShaderMaterial> _materials = new();
    private string _folder = string.Empty;
    private int _frame = -1;
    private double _clock;

    /// <summary>Opens the preview on the tree's root, writing frames into the folder.</summary>
    public static void Open(SceneTree tree, string folder)
    {
        var preview = new PortraitLifePreview { _folder = folder };
        tree.Root.CallDeferred(Node.MethodName.AddChild, preview);
    }

    public override void _Ready()
    {
        System.IO.Directory.CreateDirectory(_folder);
        var layer = new CanvasLayer();
        AddChild(layer);
        layer.AddChild(new ColorRect { Color = new Color("#1c1a26"), Size = new Vector2(640, 360) });
        FaceBook? book = FaceArt.Book;
        string[] cultures = { "cheonwon", "yeoubi_markets" };
        int slot = 0;
        foreach (string culture in cultures)
        {
            string path = $"res://assets/portraits/hf/bank_{culture}.webp";
            if (book is null || !Godot.FileAccess.FileExists(path))
            {
                continue;
            }

            var image = new Image();
            image.LoadWebpFromBuffer(Godot.FileAccess.GetFileAsBytes(path));
            var atlas = ImageTexture.CreateFromImage(image);
            PortraitLife.KeepImage(atlas, image);
            List<BankPiece> pieces = FaceBank.Parse(Godot.FileAccess.GetFileAsString($"res://assets/portraits/hf/bank_{culture}.json"), book);
            List<BankPiece> picked = pieces.Where(p => !p.Name.Contains('v')).Where((_, i) => i % 13 == 0).Take(2).ToList();
            foreach (BankPiece piece in picked)
            {
                if (slot >= 3)
                {
                    break;
                }

                var frame = new AtlasTexture { Atlas = atlas, Region = new Rect2(piece.X, piece.Y, piece.W, piece.H) };
                int seed = slot * 7919 + 13;
                EyeBand? eyes = PortraitLife.EyesOf(frame, piece.Skin);
                // Columns: at rest, garment lit, speaking, joy, anger, sorrow, at 50 with a scar, at 72 with an eyepatch, departed at 72.
                for (int column = 0; column < 9; column++)
                {
                    int age = column == 6 ? 50 : column >= 7 ? 72 : 20;
                    (float grey, float lines) = PortraitLife.Years(age, piece.Age);
                    var own = new AtlasTexture { Atlas = atlas, Region = frame.Region, FilterClip = true };
                    PortraitLife.Note(own, new PortraitMeta(eyes, Color.Color8(piece.HairColour.R, piece.HairColour.G, piece.HairColour.B), seed, grey, lines)
                    {
                        Scar = column == 6,
                        LostEye = column == 7,
                        Departed = column == 8,
                        Fabric = FaceArt.BankBustFabric(frame, eyes),
                    });
                    Control shown = Ui.Widgets.Portrait(own, 64, Ui.UiPalette.Gold, new Vector2(4 + column * 70, 4 + slot * 118));

                    layer.AddChild(shown);
                    ShaderMaterial? material = PortraitLife.MaterialOf(shown);
                    if (material is not null)
                    {
                        _materials.Add(material);
                    }

                    float s = seed % 997;
                    float position = s * 7.31f;
                    float cycle = MathF.Ceiling(position * 1.4f / MathF.Tau) * MathF.Tau;
                    float clock = (cycle - position * 1.4f) / 1.4f;
                    material?.SetShaderParameter("clock", column == 1 ? clock + MathF.PI / 2.8f : clock);
                    if (column == 2)
                    {
                        // Sample a held speaking pose from the same rhythm as the dialogue shader.
                        float speech = 0f;
                        while (speech < 2f && MathF.Sin(speech * 11f + s) * MathF.Sin(speech * 4.3f + s * 2f) <= 0.55f)
                        {
                            speech += 0.04f;
                        }
                        material?.SetShaderParameter("talk", 1f);
                        material?.SetShaderParameter("clock", speech);
                    }
                    material?.SetShaderParameter("appear", 1f);
                    PortraitLife.SetMood(material, column == 3 ? 0.9f : 0f, column == 4 ? 0.7f : 0f, column == 5 ? 0.8f : 0f);
                }

                slot++;
            }
        }

        GetTree().CreateTimer(1.0).Timeout += () =>
        {
            GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(_folder, "stills.png"));
            // Then let them live and keep frames, for an animation of the same screen.
            foreach (ShaderMaterial material in _materials)
            {
                material.SetShaderParameter("clock", -1f);
            }

            _frame = 0;
        };
    }

    public override void _Process(double delta)
    {
        if (_frame < 0)
        {
            return;
        }

        _clock += delta;
        if (_clock < _frame * 0.1)
        {
            return;
        }

        GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(_folder, $"live{_frame:000}.png"));
        if (++_frame >= 60)
        {
            GetTree().Quit();
        }
    }
}
