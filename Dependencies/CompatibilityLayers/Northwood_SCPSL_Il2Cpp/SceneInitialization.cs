using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Thread = Il2CppSystem.Threading.Thread;
using ThreadStart = Il2CppSystem.Threading.ThreadStart;

namespace MelonLoader.CompatibilityLayers;

// Generated game assemblies are resolved at runtime, after interop generation.
internal static class SceneInitialization
{
    private static readonly HarmonyLib.Harmony Patches = new("MelonLoader.SCPSL.SceneInitialization");
    private static ThreadStart collect;
    private static Func<Object> displayController;
    private static PropertyInfo identity, netId, spawned;
    private static MethodInfo tryGetValue;
    private static Func<bool> serverActive;
    private static PropertyInfo playerAdded;
    private static MethodInfo removePlayerAdded;

    // Register one wrapper per update while Unity is loading resources. An
    // early end to the preload drains the queue before the next scene.
    private static readonly Queue<(string Feature, Action Install)> Pending = new();

    internal static void Prepare(Assembly game)
    {
        // Only queue the facility scene guards when the game has both
        // networked room-object types managed by this startup path.
        if (game.GetType("Il2CppHazards.BarbedWireHazard") == null ||
            game.GetType("Il2CppHazards.MetalGateHazard") == null)
            return;

        Pending.Enqueue(("scene cleanup", () => InstallCleanup(game)));
        Pending.Enqueue(("panel initialization", () => InstallDisplay(game)));
        Pending.Enqueue(("room identity registration", () => PrepareServer(game)));
    }

    internal static void InstallPending(bool all = false)
    {
        while (Pending.TryDequeue(out var step))
        {
            try { step.Install(); }
            catch (Exception ex) { Skip(step.Feature, ex); }
            if (!all) break;
        }
    }

    private static void InstallCleanup(Assembly game)
    {
        var cleaner = game.GetType("Il2Cpp.MemoryCleaner", true);
        var owner = (Il2CppSystem.Object)cleaner.GetNestedType("__c").GetProperty("__9").GetValue(null);
        var method = owner.GetIl2CppType().GetMethod("<CleanupMemory>b__1_0",
            Il2CppSystem.Reflection.BindingFlags.Instance | Il2CppSystem.Reflection.BindingFlags.Public |
            Il2CppSystem.Reflection.BindingFlags.NonPublic);
        collect = Il2CppSystem.Delegate.CreateDelegate(Il2CppType.Of<ThreadStart>(), owner, method).Cast<ThreadStart>();
        Patches.Patch(cleaner.GetMethod("CleanupMemory", [typeof(Scene), typeof(LoadSceneMode)]),
            new HarmonyMethod(typeof(SceneInitialization), nameof(CleanScene)));
    }

    private static void InstallDisplay(Assembly game)
    {
        displayController = game.GetType("Il2Cpp.AlphaWarheadController", true)
            .GetProperty("Singleton").GetMethod.CreateDelegate<Func<Object>>();
        var panel = game.GetType("Il2Cpp.AlphaWarheadOutsitePanel", true);
        Patches.Patch(panel.GetMethod("UpdateDisplays", Type.EmptyTypes),
            new HarmonyMethod(typeof(SceneInitialization), nameof(DisplayReady)));
    }

    private static void PrepareServer(Assembly game)
    {
        var mirror = Assembly.Load("Il2CppMirror");
        var server = mirror.GetType("Il2CppMirror.NetworkServer", true);
        serverActive = server.GetProperty("active").GetMethod.CreateDelegate<Func<bool>>();
        Pending.Enqueue(("audio log cleanup", () => InstallAudioLogCleanup(game)));

        identity = mirror.GetType("Il2CppMirror.NetworkBehaviour", true).GetProperty("netIdentity");
        netId = identity.PropertyType.GetProperty("netId");
        spawned = server.GetProperty("spawned");
        tryGetValue = spawned.PropertyType.GetMethod("TryGetValue");
        if (netId?.PropertyType != typeof(uint) || tryGetValue == null) return;

        void GuardRoomObject(string name)
        {
            var type = game.GetType("Il2CppHazards." + name, true);
            Patches.Patch(type.GetMethod("Start", Type.EmptyTypes),
                new HarmonyMethod(typeof(SceneInitialization), nameof(NeedsSpawn)));
        }
        foreach (string name in new[] { "BarbedWireHazard", "MetalGateHazard" })
            Pending.Enqueue(("room identity registration", () => GuardRoomObject(name)));
    }

    private static void InstallAudioLogCleanup(Assembly game)
    {
        var hub = game.GetType("Il2Cpp.ReferenceHub", true);
        playerAdded = hub.GetProperty("OnPlayerAdded");
        removePlayerAdded = hub.GetMethod("remove_OnPlayerAdded", [playerAdded.PropertyType]);
        if (removePlayerAdded == null) return;
        var log = game.GetType("Il2CppMapGeneration.Spawnables.AudioLog", true);
        Patches.Patch(log.GetMethod("OnDestroy", Type.EmptyTypes),
            new HarmonyMethod(typeof(SceneInitialization), nameof(DetachStoppedLog)));
    }

    // Disconnect can stop the server before OnDestroy. The game's cleanup then
    // removes the instance but skips unsubscribing its player-added callback.
    private static void DetachStoppedLog(Component __instance)
    {
        try
        {
            if (serverActive() || playerAdded.GetValue(null) is not Il2CppSystem.Delegate handlers) return;
            foreach (var handler in handlers.GetInvocationList())
            {
                if (handler.Target?.Pointer != __instance.Pointer || handler.Method?.Name != "ServerSyncClip") continue;
                var callback = Activator.CreateInstance(playerAdded.PropertyType, handler.Pointer);
                removePlayerAdded.Invoke(null, [callback]);
            }
        }
        catch (Exception ex) { Skip("audio log cleanup", ex); }
    }

    // Unity already schedules UnloadUnusedAssets for a single-scene load.
    // Preserve the game's other action, its own managed GC/finalizer worker.
    private static bool CleanScene(Scene __0, LoadSceneMode __1)
    {
        if (__1 != LoadSceneMode.Single || __0.name is not ("Loader" or "NewMainMenu" or "Facility"))
            return true;
        try
        {
            var worker = new Thread(collect) { IsBackground = true };
            worker.Start();
            return false;
        }
        catch (Exception ex) { Skip("scene cleanup", ex); return true; }
    }

    // The first display tick precedes the controller's network spawn. The panel
    // continues to update normally and retries on its next scheduled refresh.
    private static bool DisplayReady() => displayController() != null;

    // These two Start methods only spawn their object. SetupNetIdHandlers can
    // already have registered that exact identity during Surface generation.
    private static bool NeedsSpawn(Component __instance)
    {
        try
        {
            if (!serverActive()) return true;
            var target = (Object)identity.GetValue(__instance);
            if (target == null) return true;
            uint id = (uint)netId.GetValue(target);
            if (id == 0) return true;
            object[] args = [id, null];
            return !(bool)tryGetValue.Invoke(spawned.GetValue(null), args) || (Object)args[1] != target;
        }
        catch (Exception ex) { Skip("room identity registration", ex); return true; }
    }

    private static void Skip(string feature, Exception error) =>
        MelonDebug.Msg($"Skipping SCP:SL {feature}. {error.GetBaseException().Message}");
}
