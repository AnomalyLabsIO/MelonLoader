using System;
using Il2CppInterop.Runtime;
using MelonLoader.Utils;
using static Il2CppInterop.Runtime.Runtime.Il2CppTypeEnum;
using Object = UnityEngine.Object;
using Objects = Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<UnityEngine.Object>;

namespace MelonLoader.CompatibilityLayers;

internal sealed partial class ScpslModule
{
    // The synchronous game path has no managed callback. A missing export or
    // an unrecognized frame leaves the game's query alone.
    internal static unsafe Func<bool> ConnectorCaller(Il2CppSystem.Type type)
    {
        var owner = IL2CPP.il2cpp_class_from_system_type(type.Pointer);
        var entry = Method(owner, "LoadSettingsFromResources", IL2CPP_TYPE_VOID);
        if (!System.Runtime.InteropServices.NativeLibrary.TryGetExport(GetModuleHandleW(null),
                "ScpslInConnectorInitializer", out var probe))
            return () => false;
        return () => ((delegate* unmanaged<nint, int>)probe)(entry) == 1;
    }
}

internal static class ConnectorResources
{
    private static ConnectorIndex index;
    private static ResourceProvider installed;
    [ThreadStatic] private static bool deferred;

    internal static void Start(string key)
    {
        index = new ConnectorIndex(MelonEnvironment.UnityGameDataDirectory, key);
        MelonEvents.OnSceneWasLoaded.Subscribe(OnScene, int.MinValue);
        MelonEvents.OnApplicationQuit.Subscribe(Release);
    }

    internal static Action Prepare(Type settings)
    {
        var key = index.Key;
        try { index.RequireSingle(); }
        finally { index.Dispose(); index = null; }
        var init = settings.GetMethod("LoadSettingsFromResources", Type.EmptyTypes);
        if (init?.IsStatic != true || init.ReturnType != typeof(void))
            throw new MissingMethodException("Unknown connector initializer.");

        var provider = new ResourceProvider();
        var target = Il2CppType.From(settings);
        var initializing = ScpslModule.ConnectorCaller(target);
        int thread = Environment.CurrentManagedThreadId;

        Objects Select(string path, Il2CppSystem.Type type)
        {
            if (installed == provider && path == "" && type?.Pointer == target.Pointer &&
                Environment.CurrentManagedThreadId == thread && (deferred || initializing()))
            {
                try
                {
                    // Only retain the key. Unity can unload the settings by the menu.
                    var asset = provider.Load(key, type);
                    if (asset != null)
                    {
                        var result = new Objects(new Object[] { asset });
                        MelonDebug.Msg($"SCP:SL loaded one connector settings asset at '{key}'.");
                        return result;
                    }
                }
                catch (Exception ex) { MelonDebug.Msg(ex.GetBaseException().Message); }
                MelonLogger.Warning("Using the original SCP:SL connector resource scan.");
            }
            return provider.Original(path, type);
        }

        return () =>
        {
            try
            {
                provider.Install(Select);
                installed = provider;
            }
            catch { provider.Restore(); throw; }
        };
    }

    // Called by the existing experimental preloader, including early template requests.
    internal static Action Wrap(Action initialize)
    {
        if (installed == null) return initialize;
        return () =>
        {
            bool prior = deferred;
            deferred = true;
            try { initialize(); }
            finally { deferred = prior; }
        };
    }

    private static void OnScene(int scene, string name)
    {
        if (name == "NewMainMenu") Release();
    }

    private static void Release()
    {
        MelonEvents.OnSceneWasLoaded.Unsubscribe(OnScene);
        MelonEvents.OnApplicationQuit.Unsubscribe(Release);
        index?.Dispose();
        index = null;
        var provider = installed;
        installed = null;
        provider?.Restore();
    }
}
