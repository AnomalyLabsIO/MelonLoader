using System;
using System.IO;
using System.Linq;
using MelonLoader.Utils;
using UnityEngine;

namespace MelonLoader.CompatibilityLayers;

// Resolve wrappers only after the support module has loaded this game's interop assemblies.
internal sealed class StartupScenes
{
    private readonly StartupPlan plan;
    private readonly string simpleMenu;
    private Func<string, Type>[] wrappers;
    private Behaviour menu;
    private int preloaderIndex;

    // The preloader object may have been destroyed by the time Loader runs.
    internal bool HasPreloaderMenu { get; private set; }
    internal bool PreloadEnabled { get; private set; }
    internal bool PreloadWind { get; private set; }

    private StartupScenes(StartupPlan plan, string simpleMenu)
    {
        this.plan = plan;
        this.simpleMenu = simpleMenu;
    }

    internal static void Subscribe(StartupPlan plan, string simpleMenu)
    {
        var scenes = new StartupScenes(plan, simpleMenu);
        MelonEvents.OnSceneWasLoaded.Subscribe(scenes.OnScene, int.MinValue);
    }

    private void OnScene(int index, string name)
    {
        if (name == "NewMainMenu")
        {
            MelonEvents.OnSceneWasLoaded.Unsubscribe(OnScene);
            return;
        }

        // An unrelated first scene must not consume the subscription. A renamed or
        // reindexed preloader is fine when the game identifies it via SimpleMenu.
        wrappers = AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsDynamic &&
            string.Equals(Path.GetDirectoryName(a.Location), MelonEnvironment.Il2CppAssembliesDirectory,
                StringComparison.OrdinalIgnoreCase)).Select(a => new Func<string, Type>(a.GetType)).ToArray();
        try
        {
            var simple = Resolve(simpleMenu);
            var find = typeof(UnityEngine.Object).GetMethod("FindObjectOfType", Type.EmptyTypes);
            var current = (Behaviour)find.MakeGenericMethod(simple).Invoke(null, null);
            if (current != null && current.enabled && simple.GetProperty("isPreloader")?.GetValue(current) is true)
                menu = current;
        }
        catch (Exception ex) { MelonDebug.Msg($"Skipping SCP:SL preloader detection. {ex.GetBaseException().Message}"); }
        HasPreloaderMenu = menu != null;
        if (!HasPreloaderMenu && name != "PreLoader")
            return;

        MelonEvents.OnSceneWasLoaded.Unsubscribe(OnScene);
        preloaderIndex = index;
        PreloadEnabled = Array.IndexOf(Environment.GetCommandLineArgs(), "--melonloader.no-preload") < 0;
        PreloadWind = Environment.GetEnvironmentVariable("SCPSL_PRELOAD_WIND") == "1";
        plan.Run(StartupPhase.PreLoader, this);
        MelonEvents.OnSceneWasLoaded.Subscribe(OnLoader, int.MinValue);
    }

    private void OnLoader(int index, string name)
    {
        if (name is not ("Loader" or "NewMainMenu")) return;
        MelonEvents.OnSceneWasLoaded.Unsubscribe(OnLoader);
        if (name == "Loader") plan.Run(StartupPhase.Loader, this);
    }

    internal Type Resolve(params string[] names)
    {
        Type match = null;
        foreach (var name in names)
        foreach (var lookup in wrappers)
        {
            var candidate = lookup(name);
            if (candidate == null) continue;
            if (match != null && match != candidate)
                throw new System.Reflection.AmbiguousMatchException(string.Join(", ", names));
            match = candidate;
        }
        return match ?? throw new TypeLoadException(string.Join(", ", names));
    }

    internal Action PrepareResources(string barName, string connectorsName, string databaseName)
    {
        var bar = Resolve(barName);
        var connectors = Resolve(connectorsName);
        var database = Resolve(databaseName);
        var template = connectors.GetMethod("TryGetTemplate");
        var register = connectors.GetMethod("RegisterSpawnables");
        var load = connectors.GetMethod("LoadSettingsFromResources");
        if (template?.IsStatic != true || template.ReturnType != typeof(bool) ||
            template.GetParameters() is not [_, { ParameterType.IsByRef: true }] ||
            register?.IsStatic != true || register.ReturnType != typeof(void) || register.GetParameters().Length != 0 ||
            load?.IsStatic != true || load.ReturnType != typeof(void) || load.GetParameters().Length != 0)
            throw new MissingMethodException("Unrecognized connector resource API.");

        return () => StartupLoading.Begin(preloaderIndex, menu, bar, connectors, database);
    }
}
