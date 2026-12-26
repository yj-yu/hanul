using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private sealed class FirstViewSlice
    {
        internal readonly List<(GeometryInstance3D Node, uint Layers)> Pieces = new();

        internal void Show(bool enabled)
        {
            foreach (var (node, layers) in Pieces)
                if (GodotObject.IsInstanceValid(node)) node.Layers = enabled ? layers : 0u;
        }
    }

    private sealed class FirstView
    {
        // Draw the sky and environment alone before the first surface.
        internal readonly List<FirstViewSlice> Slices = [new()];
        internal readonly FirstViewSlice Deferred = new();
        internal int Next, Submitted;
    }

    private FirstView? _firstView;

    // The opening illustration still owns the screen. Keep the real camera,
    // lights and shadow settings. A zero layer mask excludes both colour and
    // shadow passes without hiding a parent carrying other visible meshes.
    internal void BeginFirstView()
    {
        // The caller may have just prepared the temporary walkers. They
        // belong to the new view even before Collect has recorded its layers.
        if (_firstView != null) EndFirstView();
        if (Visible || !HasDisplay || !IsNodeReady() ||
            _viewport.RenderTargetUpdateMode != SubViewport.UpdateMode.Disabled) return;

        var view = new FirstView();
        var groups = new Dictionary<object, FirstViewSlice>();
        uint mask = _camera.CullMask;
        Collect(_viewport);
        // Prioritise custom programs when the player advances the prologue early.
        foreach (var (key, slice) in groups)
            if (key is Shader) view.Slices.Add(slice);
        foreach (var (key, slice) in groups)
            if (key is not Shader) view.Slices.Add(slice);

        // Some street meshes have both opaque and translucent passes.
        // Submit that small mixed group after the dedicated shaders, so
        // arriving at the door isn't the first time the driver sees them.
        if (_townGround != null && view.Deferred.Pieces.Count != 0)
            view.Slices.Add(view.Deferred);

        _firstView = view;
        TreeExiting += EndFirstView;
        VisibilityChanged += EndFirstView;
        foreach (var slice in view.Slices) slice.Show(false);
        view.Deferred.Show(false);

        void Collect(Node root)
        {
            foreach (Node child in root.GetChildren())
            {
                if (child is Viewport || child.IsQueuedForDeletion()) continue;
                if (child is GeometryInstance3D geometry && geometry.IsVisibleInTree())
                {
                    uint layers = geometry.Layers;
                    if (layers != 0)
                    {
                        var slice = view.Deferred;
                        if ((layers & mask) != 0 && FirstViewProgram(geometry) is { } key)
                        {
                            if (!groups.TryGetValue(key, out slice)) groups.Add(key, slice = new());
                        }
                        slice.Pieces.Add((geometry, layers));
                    }
                }
                Collect(child);
            }
        }
    }

    // A mesh with unrelated passes cannot be split by culling. Leave those
    // exceptional meshes for the normal draw instead of duplicating surfaces.
    private static object? FirstViewProgram(GeometryInstance3D node)
    {
        if (node.MaterialOverlay != null) return null;
        if (node.MaterialOverride is { } paint) return Program(paint);
        if (node is Sprite3D) return typeof(Sprite3D);
        Mesh? mesh = node switch
        {
            MeshInstance3D single => single.Mesh,
            MultiMeshInstance3D batch => batch.Multimesh?.Mesh,
            _ => null,
        };
        if (mesh == null) return null;
        object? key = null;
        int count = mesh.GetSurfaceCount();
        for (int i = 0; i < count; ++i)
        {
            var material = node is MeshInstance3D item ? item.GetActiveMaterial(i) : mesh.SurfaceGetMaterial(i);
            var current = Program(material);
            if (current == null || (key != null && !Equals(key, current))) return null;
            key = current;
        }
        return key;

        static object? Program(Material? material) => material switch
        {
            { NextPass: not null } => null,
            ShaderMaterial { Shader: { } shader } => shader,
            // Many buildings differ only in their pigment or the image on
            // the same surface type. Draw those together while compiling
            // lighting, billboard and cutout variants on separate frames.
            BaseMaterial3D paint => (paint.ShadingMode, paint.Transparency, paint.BillboardMode,
                paint.VertexColorUseAsAlbedo, paint.AlbedoTexture != null, paint.CullMode,
                paint.NormalEnabled, paint.EmissionEnabled),
            null => typeof(Material),
            _ => material,
        };
    }

    internal bool DrawFirstViewSlice()
    {
        if (_firstView is not { } view) return true;
        int frame = Engine.GetFramesDrawn();
        if (view.Next > 0)
        {
            if (frame == view.Submitted) return false;
            if (view.Next == view.Slices.Count)
            {
                EndFirstView();
                return true;
            }
            view.Slices[view.Next - 1].Show(false);
        }

        // Both hidden landscapes use the 492 x 234 street frame. A third on
        // each axis preserves its exact aspect even on a supersampled display.
        // Leave the camera, shadow atlas and logical input density untouched.
        Vector2I warmSize = RenderSize / 3;
        if (_viewport.Size != warmSize) _viewport.Size = warmSize;
        view.Slices[view.Next++].Show(true);
        view.Submitted = frame;
        _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        return false;
    }

    internal void EndFirstView()
    {
        if (_firstView is not { } view)
        {
            EndFirstActors();
            return;
        }
        _firstView = null;
        TreeExiting -= EndFirstView;
        VisibilityChanged -= EndFirstView;
        if (GodotObject.IsInstanceValid(_viewport))
        {
            _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
            // The window or graphics setting may have changed between slices.
            if (view.Next > 0) ApplyViewportQuality();
        }
        foreach (var slice in view.Slices) slice.Show(true);
        view.Deferred.Show(true);
        EndFirstActors();
    }
}
