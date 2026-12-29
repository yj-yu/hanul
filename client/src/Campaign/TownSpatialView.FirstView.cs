using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private sealed class FirstViewSlice
    {
        internal readonly List<(GeometryInstance3D Node, uint Layers)> Pieces = new();
        internal bool CustomProgram;
        internal bool IsGround;

        internal void Show(bool enabled)
        {
            foreach (var (node, layers) in Pieces)
                if (GodotObject.IsInstanceValid(node)) node.Layers = enabled ? layers : 0u;
        }
    }

    private sealed class FirstView
    {
        // Reserve a draw for the environment. A street can share this with
        // the first few small programs since the sky is already on screen.
        internal readonly List<FirstViewSlice> Slices = [new()];
        internal readonly FirstViewSlice Deferred = new();
        internal int Next;
        internal bool WaitingForDraw;
    }

    private FirstView? _firstView;

    // The outgoing scene still owns the screen. Keep the real camera,
    // lights and shadow settings. A zero layer mask excludes both colour and
    // shadow passes without hiding a parent carrying other visible meshes.
    internal void BeginFirstView(bool atlas = false)
    {
        // The caller may have just prepared the temporary walkers. They
        // belong to the new view even before Collect has recorded its layers.
        if (_firstView != null) EndFirstView();
        if (Visible || !HasDisplay || !IsNodeReady() ||
            _viewport.RenderTargetUpdateMode != SubViewport.UpdateMode.Disabled) return;

        var view = new FirstView();
        var groups = new Dictionary<object, FirstViewSlice>();
        bool splitOutdoor = !RoomView && GameOptions.LowGraphics;
        uint mask = _camera.CullMask;
        Collect(_viewport);
        if (RoomView)
        {
            // Prioritise the full lit floor and instanced joinery on short
            // approaches. The backdrop and sanctuary beam are unshaded.
            foreach (var group in groups.OrderBy(group => RoomPass(group.Key)))
                view.Slices.Add(group.Value);
            if (view.Deferred.Pieces.Count != 0) view.Slices.Add(view.Deferred);
        }
        else
        {
            // The stone paving and the fields outside the walls each need
            // a separate draw. Fit small batches into the short walk to E.
            bool street = !atlas && splitOutdoor && _builtStreet != null && _townGround != null;
            const int maxStreetPrograms = 3;
            int streetSlots = maxStreetPrograms;
            void AddPass(FirstViewSlice pass)
            {
                var previous = view.Slices[^1];
                bool smallStreet = street && pass.CustomProgram && !pass.IsGround;
                bool canShare = atlas
                    ? view.Slices.Count > 1 && previous.CustomProgram == pass.CustomProgram
                    : smallStreet && streetSlots > 0;
                if (canShare && previous.Pieces.Count + pass.Pieces.Count <= 12)
                {
                    previous.Pieces.AddRange(pass.Pieces);
                    if (smallStreet) streetSlots--;
                }
                else
                {
                    view.Slices.Add(pass);
                    streetSlots = smallStreet ? maxStreetPrograms - 1 : 0;
                }
            }

            foreach (var slice in groups.Values)
                if (slice.CustomProgram) AddPass(slice);
            if (_townGround != null && view.Deferred.Pieces.Count != 0)
                view.Slices.Add(view.Deferred);
            foreach (var slice in groups.Values)
                if (!slice.CustomProgram) AddPass(slice);
            // A lantern's frame and glowing paper share a mesh. Let the
            // common materials go first, then cover any remaining variants
            // before revealing the wide field.
            if (splitOutdoor && _townGround == null && view.Deferred.Pieces.Count != 0)
                view.Slices.Add(view.Deferred);
        }

        _firstView = view;
        TreeExiting += EndFirstView;
        VisibilityChanged += EndFirstView;
        foreach (var slice in view.Slices) slice.Show(false);
        if (!view.Slices.Contains(view.Deferred)) view.Deferred.Show(false);

        int RoomPass(object key) => key switch
        {
            Shader s when s == _floorLightShader => 0,
            Shader s when s == _roomStageShader || s == _sanctuaryLight?.Shader => 3,
            Shader => 1,
            _ => 2,
        };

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
                        if ((layers & mask) != 0 && FirstViewProgram(geometry, splitOutdoor) is { } key)
                        {
                            // Room fittings and single walls can share a material
                            // but need separate instanced and plain vertex programs.
                            // Pair the unlit soles and contact patch with the
                            // traveller's ring. The sprite and its cutout can
                            // also share one submission on this small stage.
                            if (_firstVisitor && (geometry == _roomPrints || geometry == _contacts[0].Node))
                                key = SharedWayfinder.Value;
                            else if (_firstVisitor && geometry == _heroSilhouette)
                                key = typeof(Sprite3D);

                            // One wall shader covers single roofs and instanced
                            // beams. Compile each vertex path on its own frame
                            // while keeping both ahead of standard materials.
                            bool custom = key is Shader;
                            bool ground = geometry == _ground || key is Shader program && program == _outskirtsShader;
                            if (geometry is MultiMeshInstance3D && (splitOutdoor || (RoomView && !custom)))
                                key = (typeof(MultiMeshInstance3D), key);
                            if (!groups.TryGetValue(key, out slice))
                                groups.Add(key, slice = new() { CustomProgram = custom, IsGround = ground });
                        }
                        slice.Pieces.Add((geometry, layers));
                    }
                }
                Collect(child);
            }
        }
    }

    // A mesh with unrelated passes cannot be split by culling. Keep it
    // intact in the deferred group rather than duplicating surfaces.
    private static object? FirstViewProgram(GeometryInstance3D node, bool splitOutdoor)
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

        object? Program(Material? material) => material switch
        {
            { NextPass: not null } => null,
            ShaderMaterial { Shader: { } shader } => shader,
            // Many buildings differ only in their pigment or the image on
            // the same surface type. Draw those together while compiling
            // lighting, billboard and cutout variants on separate frames.
            BaseMaterial3D paint => (paint.ShadingMode, paint.Transparency, paint.BillboardMode,
                paint.VertexColorUseAsAlbedo, paint.AlbedoTexture != null, paint.CullMode,
                paint.NormalEnabled, paint.EmissionEnabled,
                splitOutdoor && paint.Uv1Triplanar, splitOutdoor ? paint.DiffuseMode : default),
            null => typeof(Material),
            _ => material,
        };
    }

    internal bool DrawFirstViewSlice()
    {
        if (_firstView is not { } view) return true;
        if (view.WaitingForDraw) return false;
        if (view.Next > 0)
        {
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
        // A manual draw also consumes Once, but doesn't advance the engine's
        // frame counter. Keep these layers until the renderer has used them.
        view.WaitingForDraw = true;
        RenderingServer.FramePostDraw += FinishFirstViewSlice;
        _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        return false;
    }

    private void FinishFirstViewSlice()
    {
        RenderingServer.FramePostDraw -= FinishFirstViewSlice;
        if (_firstView is { } view) view.WaitingForDraw = false;
    }

    internal void EndFirstView()
    {
        if (_firstView is not { } view)
        {
            EndFirstActors();
            return;
        }
        _firstView = null;
        if (view.WaitingForDraw) RenderingServer.FramePostDraw -= FinishFirstViewSlice;
        TreeExiting -= EndFirstView;
        VisibilityChanged -= EndFirstView;
        if (GodotObject.IsInstanceValid(_viewport))
        {
            _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
            // The window or graphics setting may have changed between slices.
            if (view.Next > 0) ApplyViewportQuality();
        }
        foreach (var slice in view.Slices) slice.Show(true);
        if (!view.Slices.Contains(view.Deferred)) view.Deferred.Show(true);
        EndFirstActors();
    }
}
