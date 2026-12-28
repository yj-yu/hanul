using System.Reflection;
using System.Runtime.CompilerServices;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

// Compile the first walk and the overnight rules on one worker while the player reads.
// Never construct a node, call a view method, touch simulation state or wait for this work.
internal static class OpeningWalkCode
{
    private const BindingFlags Local = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic
        | BindingFlags.Instance | BindingFlags.Static;
    private static readonly bool Supported = RuntimeFeature.IsDynamicCodeCompiled && Environment.ProcessorCount >= 2;
    private static int _started;
    private static Task _worker = Task.CompletedTask;

    // Only the main thread enqueues work. A cancelled scene must not release the next
    // job until the worker has actually returned from its current PrepareMethod call.
    private static void Queue(Action work) =>
        _worker = _worker.ContinueWith(_ => work(), CancellationToken.None,
            TaskContinuationOptions.None, TaskScheduler.Default);

    internal static CancellationTokenSource? Begin()
    {
        if (!Supported || Interlocked.Exchange(ref _started, 1) != 0) return null;

        var stop = new CancellationTokenSource();
        var token = stop.Token;
        Queue(() => Prepare(token));
        return stop;
    }

    private static volatile bool _dayReady;
    private static volatile DailyWindow? _requested;
    private static MethodInfo[]? _daily;
    private static int _next;

    // One window per scene. The worker uses its identity only and owns the method cursor.
    internal sealed class DailyWindow
    {
        private double _quiet;
        internal bool Pending => Supported && !_dayReady;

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
            Queue(PrepareDay);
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

    private static void PrepareDay()
    {
        if (_dayReady || _requested is not { } window) return;
        try
        {
            _daily ??= DayMethods().Where(CanPrepare).ToArray();
            while (_next < _daily.Length)
            {
                if (_requested != window) return;
                RuntimeHelpers.PrepareMethod(_daily[_next++].MethodHandle);
            }
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            // An unsupported runtime can compile the remaining rules normally.
            System.Diagnostics.Debug.WriteLine(failure);
        }
        _daily = null;
        _dayReady = true;
        _requested = null;
    }

    private static void Prepare(CancellationToken stop)
    {
        try
        {
            foreach (var view in new[] { typeof(TownView), typeof(TownSpatialView), typeof(FieldView) })
            {
                if (stop.IsCancellationRequested) return;
                foreach (var method in view.GetMethods(Local))
                {
                    if (stop.IsCancellationRequested) return;
                    // The walk takes much longer than one day pass. Service a new request
                    // between view methods. The queued call covers the end of the walk.
                    if (_requested != null) PrepareDay();
                    if (!CanPrepare(method) || method.Name.Contains("Godot", StringComparison.Ordinal)) continue;
                    RuntimeHelpers.PrepareMethod(method.MethodHandle);
                }
            }
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            // A platform without this JIT facility can still run the ordinary first walk.
            System.Diagnostics.Debug.WriteLine(failure);
        }
    }
}
