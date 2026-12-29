using System.Reflection;
using System.Runtime.CompilerServices;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

// Compile the first walk, map, overnight rules and first battle on one worker while the player reads.
// Never construct a node, call a view method, touch simulation state or wait for this work.
internal static class OpeningWalkCode
{
    private const BindingFlags Local = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic
        | BindingFlags.Instance | BindingFlags.Static;
    private static readonly bool Supported = RuntimeFeature.IsDynamicCodeCompiled && Environment.ProcessorCount >= 2;
    // Only the worker moves these cursors. A skipped chapter can leave part
    // of the walk for a later scene without repeating completed methods.
    private enum WalkPart { Entry, Town, Spatial, Field, Done }
    private static volatile WalkPart _part;
    private static MethodInfo[]? _walk;
    private static int _walkNext;
    private static Task _worker = Task.CompletedTask;

    // Only the main thread enqueues work. A cancelled scene must not release the next
    // job until the worker has actually returned from its current PrepareMethod call.
    private static void Queue(Action work) =>
        _worker = _worker.ContinueWith(_ => work(), CancellationToken.None,
            TaskContinuationOptions.None, TaskScheduler.Default);

    internal static CancellationTokenSource? Begin()
    {
        if (!Supported || _part == WalkPart.Done) return null;

        var stop = new CancellationTokenSource();
        var token = stop.Token;
        Queue(() => Prepare(token));
        return stop;
    }

    private static volatile bool _idleReady;
    private static volatile QuietWindow? _requested;
    private static MethodInfo[]? _daily;
    private static MethodInfo[]? _battle;
    private static MethodInfo[]? _map;
    private static int _mapNext;
    private static volatile bool _mapReady;
    private static bool _dayReady;
    private static int _next;

    // One window per scene. The worker uses its identity only and owns the method cursor.
    internal sealed class QuietWindow
    {
        private double _quiet;
        private bool _field;
        private bool _mapWanted;
        internal bool Pending => Supported && (!_idleReady || _field && _part == WalkPart.Entry || _mapWanted && !_mapReady);

        // Starting on foot skips the overview. Warm its code only after
        // reaching the field, even if the chapter already covered the walk.
        internal void RequestMap()
        {
            if (!Supported || _mapWanted || _mapReady) return;
            Stop();
            _mapWanted = true;
        }

        // Opt in on the bare campaign atlas only. The ordinary idle checks
        // still own the delay and preemption, even after title work finished.
        internal void RequestField()
        {
            if (!Supported || _field || _part != WalkPart.Entry) return;
            Stop();
            _field = true;
        }

        internal void Update(double delta, bool idle)
        {
            if (!idle)
            {
                Stop();
                return;
            }
            if (!Pending || _requested == this) return;
            // Don't count a single long load frame as reading time.
            _quiet += Math.Clamp(delta, 0d, .05d);
            if (_quiet < .2d) return;
            _requested = this;
            bool field = _field;
            bool map = _mapWanted;
            Queue(() =>
            {
                if (_requested != this) return;
                if (field)
                {
                    PrepareIdle(this, beforeWalk: true);
                    if (_requested == this) Prepare(CancellationToken.None, this);
                }
                if (map && !_mapReady && _requested == this) PrepareMap(this);
                if (_requested == this) PrepareIdle(this, beforeWalk: false);
            });
        }

        internal void Stop()
        {
            _quiet = 0d;
            if (_requested == this) _requested = null;
        }
    }

    private static IEnumerable<MethodInfo> DayMethods()
    {
        // Keep the day boundary independent of a particular save or scenario.
        // The same four client methods consume the first large batch of news.
        foreach (var method in typeof(CampaignWorld).GetMethods(Local))
            if (method.Name.EndsWith("Daily", StringComparison.Ordinal)
                || method.Name is "DailyUpkeep" or "DailyHourly" or "Meet" or "Meets" or "RecordSagaBeat" or "ArrivePassers")
                yield return method;
        foreach (var method in typeof(CampaignRun).GetMethods(Local))
            if (method.Name is "WriteChronicle" or "EventText" or "Describe" or "FollowTheLine")
                yield return method;
    }

    private static bool CanPrepare(MethodInfo method) => !method.IsSpecialName && !method.IsAbstract
        && !method.ContainsGenericParameters && !method.IsDefined(typeof(CompilerGeneratedAttribute), false);

    private static IEnumerable<MethodInfo> MapMethods()
    {
        foreach (var method in typeof(CampaignScene).GetMethods(Local))
            if (method.Name is "PaintMap" or "DrawRegions" or "DrawArmies" or "DrawHero" or "DrawSelectedPath"
                or "DrawSeasonalCrossings" or "UpdateMapInfo" or "UpdateCommandAtlas" or "MeasureTownSpacing"
                or "PlaceArmies" or "UpdateMapArt" or "UpdateAtlasRoads" or "MapRegionInfo" or "MapMarketBrief"
                or "ResolveMarchMarkers" or "ProjectRegions" or "DrawMarchPreview" or "DrawJourneyTerrain")
                yield return method;
        foreach (var type in new[] { typeof(CampaignHud), typeof(MapRegionLabels), typeof(MapLife), typeof(MapMarks),
            typeof(WayMarks), typeof(MapWeather), typeof(AtlasTown), typeof(AtlasWoods) })
            foreach (var method in type.GetMethods(Local))
                if (method.Name is "Info" or "Draw" or "DrawGround" or "DrawTowns" or "DrawSky" or "DrawFires"
                    or "Place" or "PlaceRank" or "PlaceRoad" or "Build" or "ForRegion" or "PresentMapCommands")
                    yield return method;
        if (typeof(CampaignScene).GetNestedType("Atlas", BindingFlags.NonPublic) is { } atlas)
        {
            foreach (var method in atlas.GetMethods(Local))
                if (method.Name is "Frame" or "LayOutLand" or "ShowLanes" or "LaneMesh" or "BuildTown" or "ShowKnownGroves"
                    or "ShowLandscape" or "PlaceGateWatch" or "PlaceGatePath" or "GatePaving")
                    yield return method;
            if (atlas.GetNestedType("GroundGrid", BindingFlags.NonPublic) is { } grid)
                foreach (var method in grid.GetMethods(Local))
                    if (method.Name is "Cover" or "Block")
                        yield return method;
            if (atlas.GetNestedType("RoadSurvey", BindingFlags.NonPublic) is { } survey)
                foreach (var method in survey.GetMethods(Local))
                    if (method.Name == "Advance")
                        yield return method;
        }
        if (typeof(AtlasTown).GetNestedType("Builder", BindingFlags.NonPublic) is { } builder)
            foreach (var method in builder.GetMethods(Local))
                if (method.Name is "Build" or "Court" or "Keep" or "Hip" or "Entrance" or "Hall" or "Wing" or "Pavilion" or "Finish")
                    yield return method;
    }

    // May interrupt either the daily or the battle list. Keep its cursor independent.
    private static void PrepareMap(QuietWindow window)
    {
        try
        {
            _map ??= MapMethods().Where(CanPrepare).ToArray();
            if (!Compile(_map, window, ref _mapNext)) return;
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            System.Diagnostics.Debug.WriteLine(failure);
        }
        _map = null;
        _mapReady = true;
    }

    // A handful of entry points account for most of the native code on the way
    // from the road to a first order. Bindings differ between editor and export.
    // Compile available bodies, never instantiate the scene or invoke a binding.
    private static IEnumerable<MethodInfo> BattleMethods()
    {
        foreach (var type in new[] { typeof(BattleScene), typeof(BattleRelief), typeof(BattleGround),
            typeof(BattleHud), typeof(BattleTopHud), typeof(BattleHorizon), typeof(BattleWeatherFx),
            typeof(BattleResultPanel), typeof(GroundArt), typeof(BattleFx) })
        {
            foreach (var method in type.GetMethods(Local))
            {
                if (method.Name is "_Ready" or "_Process" or "_Draw" or "_UnhandledInput"
                    or "InvokeGodotClassMethod" or "HasGodotClassMethod" or "GetGodotClassPropertyValue"
                    or "GetGodotPropertyList" or "GetGodotMethodList"
                    or "BuildBattleControls" or "BuildOrderBar" or "BuildCommandColumn" or "BuildOrderReview"
                    or "BuildPledgeHud" or "BuildFieldScreen" or "BuildBattleCameraControls"
                    or "BuildMesh" or "FieldMaterial" or "Present" or "PresentScenery" or "PresentHamlets"
                    or "UpdateHud" or "UpdateCommandColumn" or "UpdateSiegePanel" or "PresentAbilityPreview"
                    or "DrawUnits" or "DrawSquadBanner" or "DrawCommandOverlay" or "DrawMarchPreview" or "Advance")
                    yield return method;
            }
        }
    }

    private static void PrepareIdle(QuietWindow window, bool beforeWalk)
    {
        if (_idleReady || _requested != window) return;
        try
        {
            if (!_dayReady)
            {
                _daily ??= DayMethods().Where(CanPrepare).ToArray();
                if (!Compile(_daily, window, ref _next)) return;
                _daily = null;
                _dayReady = true;
            }
            // The first walk can interrupt a quiet window. Only the day boundary
            // takes priority over it. The same queue resumes the battle afterwards.
            if (beforeWalk || _requested != window) return;
            _battle ??= BattleMethods().Where(CanPrepare).ToArray();
            if (!Compile(_battle, window, ref _next)) return;
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            System.Diagnostics.Debug.WriteLine(failure);
        }
        _daily = _battle = null;
        _idleReady = true;
    }

    private static bool Compile(MethodInfo[] methods, QuietWindow window, ref int cursor)
    {
        while (cursor < methods.Length)
        {
            if (_requested != window) return false;
            RuntimeHelpers.PrepareMethod(methods[cursor++].MethodHandle);
        }
        cursor = 0;
        return true;
    }

    // The hidden atlas already runs LayOut, BuildSpatial and UpdateSpatial.
    // These entry and first-paint calls still wait for the visible field,
    // including the large drawers that check for an inactive story inside.
    private static readonly string[] Entry =
    [
        "OpenField", "TakeOpeningLandscape", "UpdateHeader", "TendGateGuide", "MoveHero",
        "_Draw", "DrawSite", "DrawRally", "PaintCrossroads", "DrawExitTags",
        "DrawVein", "DrawGrain", "DrawSeal", "DrawArchive",
    ];

    private static IEnumerable<MethodInfo> WalkMethods(WalkPart part)
    {
        if (part == WalkPart.Entry)
        {
            // Ask for these names in walk order, including any overloads.
            // Avoid reflecting over the whole town for a glance at the map.
            foreach (string name in Entry)
                foreach (MethodInfo method in typeof(FieldView).GetMember(name, MemberTypes.Method, Local))
                    if (CanPrepare(method)) yield return method;
            yield break;
        }
        Type view = part == WalkPart.Town ? typeof(TownView)
            : part == WalkPart.Spatial ? typeof(TownSpatialView) : typeof(FieldView);
        foreach (var method in view.GetMethods(Local))
            if (CanPrepare(method) && !method.Name.Contains("Godot", StringComparison.Ordinal)
                && (part != WalkPart.Field || !Entry.Contains(method.Name)))
                yield return method;
    }

    private static void Prepare(CancellationToken stop, QuietWindow? atlas = null)
    {
        while (_part != WalkPart.Done && (atlas == null || _part == WalkPart.Entry))
        {
            if (stop.IsCancellationRequested || atlas != null && _requested != atlas) return;
            try
            {
                _walk ??= WalkMethods(_part).ToArray();
                while (_walkNext < _walk.Length)
                {
                    // The walk takes much longer than one day pass. Service a new request
                    // between view methods. The queued call covers the end of the walk.
                    if (atlas == null && !_dayReady && _requested is { } window) PrepareIdle(window, beforeWalk: true);
                    if (stop.IsCancellationRequested || atlas != null && _requested != atlas) return;
                    RuntimeHelpers.PrepareMethod(_walk[_walkNext++].MethodHandle);
                }
            }
            catch (Exception failure) when (failure is not OutOfMemoryException)
            {
                // A platform without this JIT facility can still run the ordinary first walk.
                System.Diagnostics.Debug.WriteLine(failure);
            }
            _walk = null;
            _walkNext = 0;
            _part++;
        }
    }
}
