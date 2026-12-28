using System.Reflection;
using System.Runtime.CompilerServices;

namespace Hanul.Client.Campaign;

// Cold code can hold up the first frame even when the street is already built.
// Compile the local views on one worker while the player reads. Never construct
// a node, call a view method, touch simulation state or wait for this work.
internal static class OpeningWalkCode
{
    private static int _started;

    internal static CancellationTokenSource? Begin()
    {
        if (!RuntimeFeature.IsDynamicCodeCompiled || Environment.ProcessorCount < 2
            || Interlocked.Exchange(ref _started, 1) != 0) return null;

        var stop = new CancellationTokenSource();
        var token = stop.Token;
        _ = Task.Run(() => Prepare(token));
        return stop;
    }

    private static void Prepare(CancellationToken stop)
    {
        const BindingFlags local = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Instance | BindingFlags.Static;
        try
        {
            foreach (var view in new[] { typeof(TownView), typeof(TownSpatialView), typeof(FieldView) })
            {
                if (stop.IsCancellationRequested) return;
                foreach (var method in view.GetMethods(local))
                {
                    if (stop.IsCancellationRequested) return;
                    if (method.IsSpecialName || method.IsAbstract || method.ContainsGenericParameters
                        || method.IsDefined(typeof(CompilerGeneratedAttribute), false)
                        || method.Name.Contains("Godot", StringComparison.Ordinal)) continue;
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
