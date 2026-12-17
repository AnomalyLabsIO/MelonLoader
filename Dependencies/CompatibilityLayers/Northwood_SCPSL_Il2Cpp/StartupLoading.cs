using System;
using System.Diagnostics;
using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime;
using MelonLoader.InternalUtils;
using UnityEngine;

namespace MelonLoader.CompatibilityLayers;

// Let the shipped PreLoader paint and keep ticking before SimpleMenu.Start queues the
// next scenes. Keep the game's entire settings scan and its original Init subscription.
internal static class StartupLoading
{
    private const string Database = "FastResources/FastResources";
    private const int DefaultUploadMB = 4, MenuUploadMB = 48;
    private static readonly HarmonyLib.Harmony Patches = new("MelonLoader.SCPSL.StartupLoading");
    private static readonly Stopwatch Clock = new();
    private static Behaviour menu;
    private static Action loadSettings;
    private static Action<string> setText;
    private static Action<float> setProgress;
    private static Func<AsyncOperation> start;
    private static AsyncOperation request;
    private enum Phase { Idle, Armed, FirstFrame, Loading, Resume }
    private static Phase phase;
    private static bool Pending => phase is Phase.FirstFrame or Phase.Loading;
    private static int lastSecond;

    internal static void OnSceneLoaded(int index, string name)
    {
        if (index != 0 || name != "PreLoader" ||
            Array.IndexOf(Environment.GetCommandLineArgs(), "--melonloader.no-preload") >= 0)
            return;

        // 14.2.9 streams the heavy meshes and textures during PreLoader already.
        // Give each scene its own scoped override so later settings still win.
        bool legacy = ScpslModule.Is1429;
        if (legacy)
            PrepareUploads();
        MelonEvents.OnSceneWasLoaded.Subscribe(PrepareMenu, int.MinValue, unsubscribeOnFirstInvocation: true);
        bool split = UnityInformationHandler.GameVersion == "15.0.0" &&
            UnityInformationHandler.EngineVersion.ToString() == "6000.4.11f1";
        if (!split && !legacy)
            return;

        if (split && Environment.GetEnvironmentVariable("SCPSL_PRELOAD_WIND") == "1")
            FacilityLoading.Install();

        try
        {
            var game = Assembly.Load(split ? "Il2CppNorthwood.SCPSL" : "Assembly-CSharp");
            if (split)
                SceneInitialization.Prepare(game);
            else
                StartupTranslations.Prepare(game);
            var simple = game.GetType("Il2Cpp.SimpleMenu", true);
            var bar = game.GetType("Il2Cpp.LauncherAssetScanProgressBar", true);
            var connectors = game.GetType("Il2CppMapGeneration.RoomConnectors.RoomConnectorDistributorSettings", true);
            var find = typeof(UnityEngine.Object).GetMethod("FindObjectOfType", Type.EmptyTypes);
            var preloader = (Behaviour)find.MakeGenericMethod(simple).Invoke(null, null);
            if (preloader == null || !preloader.enabled || !(bool)simple.GetProperty("isPreloader").GetValue(preloader))
            {
                SceneInitialization.InstallPending(all: true);
                return;
            }

            menu = preloader;
            start = BindRequest(Il2CppType.From(game.GetType("Il2CppFastResources.FastResourcesDatabase", true)));
            setText = bar.GetProperty("Text").SetMethod.CreateDelegate<Action<string>>();
            setProgress = bar.GetProperty("Progress").SetMethod.CreateDelegate<Action<float>>();
            var load = connectors.GetMethod("LoadSettingsFromResources");
            loadSettings = load.CreateDelegate<Action>();

            // A mod can request a template or register network prefabs before the menu.
            var ensure = new HarmonyMethod(typeof(StartupLoading), nameof(EnsureSettings));
            Patches.Patch(connectors.GetMethod("RegisterSpawnables"), ensure);
            Patches.Patch(connectors.GetMethod("TryGetTemplate"), ensure);
            Patches.Patch(load, new HarmonyMethod(typeof(StartupLoading), nameof(DelaySettings)));
            MelonEvents.OnUpdate.Subscribe(Update, int.MinValue);
            MelonEvents.OnSceneWasUnloaded.Subscribe(OnUnload);
            phase = Phase.Armed;
        }
        catch (Exception ex) { Finish(ex); }
    }

    // The first Loader streams menu textures and meshes. Its 4 MB upload buffer
    // leaves the scene at 90% for seconds even after activation is allowed.
    private static void PrepareMenu(int index, string name)
    {
        if (index == 1 && name == "Loader")
            PrepareUploads();
    }

    private static void PrepareUploads()
    {
        try
        {
            if (QualitySettings.asyncUploadBufferSize != DefaultUploadMB)
                return;

            QualitySettings.asyncUploadBufferSize = MenuUploadMB;
            MelonEvents.OnSceneWasUnloaded.Subscribe(RestoreUploadBuffer, int.MinValue);
            MelonEvents.OnSceneWasLoaded.Subscribe(RestoreUploadBuffer, int.MinValue);
            MelonDebug.Msg($"SCP:SL menu upload buffer set to {MenuUploadMB} MB.");
        }
        catch (Exception ex) { MelonDebug.Msg($"Skipping menu upload tuning. {ex.GetBaseException().Message}"); }
    }

    private static void RestoreUploadBuffer(int index, string name)
    {
        MelonEvents.OnSceneWasUnloaded.Unsubscribe(RestoreUploadBuffer);
        MelonEvents.OnSceneWasLoaded.Unsubscribe(RestoreUploadBuffer);
        try
        {
            // Leave a newer setting from the game or a mod in control.
            if (QualitySettings.asyncUploadBufferSize == MenuUploadMB)
                QualitySettings.asyncUploadBufferSize = DefaultUploadMB;
        }
        catch (Exception ex) { MelonLogger.Warning($"Cannot restore the menu upload buffer. {ex.GetBaseException().Message}"); }
    }

    // The generated Resources.LoadAsync wrapper can call a stripped
    // ReadOnlySpan<char>.GetPinnableReference. Use its own Unity binding and the
    // engine's owning AsyncOperation marshaller, pinning the path only for the call.
    private static unsafe Func<AsyncOperation> BindRequest(Il2CppSystem.Type type)
    {
        var api = typeof(Resources).Assembly.GetType("UnityEngine.ResourcesAPIInternal", true);
        var load = api.GetMethod("LoadAsyncInternal_Injected");
        var span = load.GetParameters()[0].ParameterType.GetElementType();
        var create = span.GetConstructor([typeof(void*), typeof(int)]);
        var wrap = typeof(AsyncOperation).GetNestedType("BindingsMarshaller")
            .GetMethod("ConvertToManaged").CreateDelegate<Func<IntPtr, AsyncOperation>>();
        if (create == null || IL2CPP.il2cpp_resolve_icall("UnityEngine.ResourcesAPIInternal::LoadAsyncInternal_Injected") == IntPtr.Zero)
            throw new MissingMethodException("Unity background resource loading is unavailable.");

        return () =>
        {
            fixed (char* path = Database)
            {
                object arg = create.Invoke([Pointer.Box(path, typeof(void*)), Database.Length]);
                var ptr = (IntPtr)load.Invoke(null, [arg, type]);
                return ptr == IntPtr.Zero ? null : wrap(ptr);
            }
        };
    }

    private static bool DelaySettings()
    {
        if (phase != Phase.Armed)
        {
            // A second explicit request takes precedence over the scheduled one.
            if (Pending)
                phase = Phase.Resume;
            return true;
        }

        try
        {
            setText("LOADING RESOURCES");
            menu.enabled = false;
            phase = Phase.FirstFrame;
            return false;
        }
        catch (Exception ex)
        {
            phase = Phase.Idle;
            MelonLogger.Warning($"SCP:SL preloader skipped. {ex.GetBaseException().Message}");
            return true;
        }
    }

    private static void EnsureSettings()
    {
        if (!Pending)
            return;
        phase = Phase.Resume;
        loadSettings();
    }

    private static void Update()
    {
        try
        {
            if (Pending && menu != null && !menu.enabled && !PreloadComplete())
                return;
        }
        catch (Exception ex)
        {
            Finish(ex);
            return;
        }
        Finish();
    }

    private static bool PreloadComplete()
    {
        if (phase == Phase.FirstFrame)
        {
            phase = Phase.Loading;
            return false;
        }
        if (request == null)
        {
            Clock.Restart();
            request = start() ?? throw new InvalidOperationException("Unity returned no resource request.");
            MelonDebug.Msg("Loading SCP:SL resources asynchronously.");
        }
        SceneInitialization.InstallPending();
        if (request.isDone)
        {
            setProgress(1);
            MelonDebug.Msg($"SCP:SL resource preload finished in {Clock.ElapsedMilliseconds} ms.");
            return true;
        }

        int seconds = (int)Clock.Elapsed.TotalSeconds;
        if (seconds >= 60)
            throw new TimeoutException("Unity resource preload timed out.");
        setProgress(request.progress);
        // Unity's progress can round to the same percentage for several seconds.
        if (seconds != lastSecond)
        {
            lastSecond = seconds;
            setText($"LOADING RESOURCES ({seconds}s)");
        }
        return false;
    }

    private static void OnUnload(int index, string name)
    {
        if (index == 0 && name == "PreLoader")
            Finish();
    }

    private static void Finish(Exception error = null)
    {
        SceneInitialization.InstallPending(all: true);
        MelonEvents.OnUpdate.Unsubscribe(Update);
        MelonEvents.OnSceneWasUnloaded.Unsubscribe(OnUnload);
        if (error != null)
            MelonLogger.Warning($"Returning to normal SCP:SL loading. {error.GetBaseException().Message}");
        try
        {
            EnsureSettings();
        }
        finally
        {
            if (phase == Phase.Resume && menu != null)
                menu.enabled = true;
            phase = Phase.Idle;
            Clock.Stop();
            request = null;
            menu = null;
            start = null;
            loadSettings = null;
            setText = null;
            setProgress = null;
            Patches.UnpatchSelf();
        }
    }
}
