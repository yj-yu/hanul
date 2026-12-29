using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal sealed partial class BattleCart
    {
        // Only the vertex colours change. Both meshes use the same pick shape.
        private static readonly Lazy<ArrayMesh> AlarmBed = new(() => BuildWatchBed(true));
        private readonly WatchCart _cart;
        private readonly Color _normalTie;
        private StandardMaterial3D? _charred;
        private int _sacks = -1;
        private bool _threatened;
        private bool _lost;

        internal const float HalfAxle = WatchWheelOffset;
        internal Node3D Root { get; }
        internal Vector3 AxleCentre => _cart.Axle.GlobalPosition;
        internal bool Overturned => _lost;

        internal BattleCart(Node3D parent)
        {
            Root = new Node3D { Name = "BattleCart" };
            parent.AddChild(Root);
            var bed = new MeshInstance3D { Mesh = WatchBed.Value.Mesh };
            Root.AddChild(bed);
            _cart = FitCart(bed, field: true);
            _normalTie = _cart.Tie.AlbedoColor;
        }

        internal bool Update(int sacks, bool threatened, bool lost, bool salvage = false)
        {
            // The roadside search leaves one tied parcel against the low rail.
            sacks = lost ? (salvage ? 1 : 0) : Math.Clamp(sacks, 0, _cart.Parcels.Length);
            threatened &= !lost;
            if (_sacks == sacks && _threatened == threatened && _lost == lost) return false;
            if (_sacks != sacks) _cart.SetLoad(sacks);
            if (_threatened != threatened)
            {
                _cart.Bed.Mesh = threatened ? AlarmBed.Value : WatchBed.Value.Mesh;
                _cart.Tie.AlbedoColor = threatened ? new("#ff4822") : _normalTie;
                _cart.Tie.EmissionEnergyMultiplier = threatened ? 1.1f : WatchTieGlow;
            }
            if (_lost != lost || lost && _sacks != sacks)
            {
                _cart.AxlePart = !lost ? WatchAxle.Value : salvage ? LoadedWreck.Value : BareWreck.Value;
                _cart.Axle.Mesh = _cart.AxlePart.Mesh;
            }
            if (_lost != lost)
            {
                _cart.Bed.Transform = lost ? WreckPose() : Transform3D.Identity;
                if (lost && _charred == null)
                {
                    _charred = RackMaterial(.19f);
                    _charred.AlbedoColor = new("#ae8379");
                }
                _cart.Bed.MaterialOverride =
                    _cart.Shafts.MaterialOverride = lost ? _charred : null;
            }
            (_sacks, _threatened, _lost) = (sacks, threatened, lost);
            return true;
        }

        // Tip onto the outside wheel, then rest the lower grip on the ground.
        // The parent still owns the terrain slope and the scale of the cart.
        private static Transform3D WreckPose()
        {
            const float lean = .25621f;
            var turn = new Basis(Vector3.Back, -lean) * new Basis(Vector3.Right, Mathf.Pi / 2f);
            float lift = (WatchWheelOffset + 1f) * Mathf.Cos(lean) + WatchRimRadius * Mathf.Sin(lean);
            return new(turn, new Vector3(0, lift, -WatchWheelRadius));
        }

        internal float? Hit(Vector3 origin, Vector3 unitRay, float far) =>
            Hit(origin, unitRay, unitRay, 0, far);

        internal float? Hit(Vector3 origin, Vector3 ray, Vector3 axis, float near, float far) =>
            _cart.Bed.IsVisibleInTree() && !Root.IsQueuedForDeletion() && far > near
                ? CartHit(_cart, origin, ray, axis, near, far)
                : null;
    }
}
