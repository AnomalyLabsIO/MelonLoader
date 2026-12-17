using System;
using System.IO;
using System.Reflection;
using MelonLoader;
using MelonLoader.Utils;

[assembly: MelonInfo(typeof(EarlyPlugin), "EarlyPluginSmoke", "1.0.0", "SCPSL")]
[assembly: MelonGame("Northwood", "SCPSL")]

public sealed class EarlyPlugin : MelonPlugin
{
    private Assembly game;

    public override void OnPreInitialization()
    {
        var folder = MelonEnvironment.Il2CppAssembliesDirectory;
        game = Assembly.Load("Assembly-CSharp");
        if (!File.Exists(Path.Combine(folder, ".generation.json"))
            || game.Location != Path.Combine(folder, "Assembly-CSharp.dll")
            || typeof(UnityEngine.Object).Assembly.Location != Path.Combine(folder, "UnityEngine.CoreModule.dll"))
            throw new InvalidOperationException("Early plugin did not receive the published wrapper set.");
        LoggerInstance.Msg("Published wrappers resolved before initialization.");
    }

    public override void OnPreModsLoaded()
    {
        if (game != Assembly.Load("Assembly-CSharp"))
            throw new InvalidOperationException("The loaded game assembly changed after plugin initialization.");
        LoggerInstance.Msg("Wrapper identity retained before mods.");
        MelonEvents.OnSceneWasLoaded.Subscribe(CheckConnectorStartup);
    }

    private void CheckConnectorStartup(int index, string name)
    {
        if (index != 1 || name != "Loader")
            return;
        MelonEvents.OnSceneWasLoaded.Unsubscribe(CheckConnectorStartup);
        if (MelonLoader.InternalUtils.UnityInformationHandler.GameVersion != "15.0.0")
            return;

        var settings = Assembly.Load("Il2CppNorthwood.SCPSL")
            .GetType("Il2CppMapGeneration.RoomConnectors.RoomConnectorDistributorSettings", true);
        var entries = settings.GetProperty("RegisteredConnectors").GetValue(null);
        int count = (int)entries.GetType().GetProperty("Count").GetValue(entries);
        if (count == 0)
            throw new InvalidOperationException("Connector settings were not ready before Loader.");
        LoggerInstance.Msg($"Connector settings ready before Loader ({count} templates).");
    }
}
