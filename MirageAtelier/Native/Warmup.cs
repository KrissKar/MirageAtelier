using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Plugin.Services;

namespace MirageAtelier.Native;

/// <summary>
/// .NET compiles a method when it's used for the first time, and the first window would need thousands of them
/// in one frame. This does it ahead of time, on a thread of its own next to the game.
/// </summary>
public static class Warmup
{
    private const BindingFlags Everything =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    /// <summary>Compiles all there is in these. The task ends when it's done or stopped, and never fails.</summary>
    public static Task Start(IPluginLog log, CancellationToken stop, params Assembly[] assemblies)
        => Task.Factory.StartNew(() => Run(log, stop, assemblies), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    private static void Run(IPluginLog log, CancellationToken stop, Assembly[] assemblies)
    {
        // The game always goes first.
        Thread.CurrentThread.Priority = ThreadPriority.Lowest;
        var start = Stopwatch.GetTimestamp();
        var count = 0;
        try
        {
            foreach (var type in TypesIn(assemblies))
            {
                var arguments = Array.ConvertAll(type.GenericTypeArguments, argument => argument.TypeHandle);
                foreach (var method in type.GetMethods(Everything).Cast<MethodBase>().Concat(type.GetConstructors(Everything)))
                {
                    if (stop.IsCancellationRequested) return;
                    if (Prepare(method, arguments)) count++;
                }
            }

            log.Debug("Compiled {Count} methods in {Time:0} ms, next to the game", count, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }
        catch (Exception ex)
        {
            // Then the rest is compiled when it's needed.
            log.Warning(ex, "Could not compile everything ahead of time");
        }
    }

    /// <summary>Every type that can be compiled, and the generic ones as those use them.</summary>
    private static HashSet<Type> TypesIn(Assembly[] assemblies)
    {
        var found = new HashSet<Type>();
        foreach (var type in assemblies.SelectMany(assembly => assembly.GetTypes()))
        {
            Add(type);
            foreach (var field in type.GetFields(Everything)) Add(field.FieldType);
        }

        return found;

        void Add(Type? type)
        {
            for (; type != null && Array.IndexOf(assemblies, type.Assembly) >= 0; type = type.BaseType)
            {
                if (type.ContainsGenericParameters || type.IsInterface || !found.Add(type)) return;
                foreach (var argument in type.GenericTypeArguments) Add(argument);
            }
        }
    }

    private static bool Prepare(MethodBase method, RuntimeTypeHandle[] arguments)
    {
        if (method.IsAbstract || method.ContainsGenericParameters || method.GetMethodBody() == null) return false;
        try
        {
            RuntimeHelpers.PrepareMethod(method.MethodHandle, arguments);
            return true;
        }
        catch (Exception)
        {
            // One that never runs here, like those that need something from another version of the library.
            return false;
        }
    }
}
