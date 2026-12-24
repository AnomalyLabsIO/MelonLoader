using System;
using System.Diagnostics;
using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace MelonLoader.CompatibilityLayers;

// Let the shipped PreLoader paint and keep ticking before SimpleMenu.Start queues the
// next scenes. Keep the game's settings initializer and its original Init subscription.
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

    private static int preloaderIndex;

    internal static void Begin(int index, Behaviour preloader, Type bar, Type connectors, Type database)
    {
        try
        {
            preloaderIndex = index;
            menu = preloader;
            start = BindRequest(Il2CppType.From(database));
            setText = bar.GetProperty("Text").SetMethod.CreateDelegate<Action<string>>();
            setProgress = bar.GetProperty("Progress").SetMethod.CreateDelegate<Action<float>>();
            var load = connectors.GetMethod("LoadSettingsFromResources");
            loadSettings = ConnectorResources.Wrap(load.CreateDelegate<Action>());

            // A mod can request a template or register network prefabs before the menu.
            var ensure = new HarmonyMethod(typeof(StartupLoading), nameof(EnsureSettings));
            Patches.Patch(connectors.GetMethod("RegisterSpawnables"), ensure);
            Patches.Patch(connectors.GetMethod("TryGetTemplate"), ensure);
            Patches.Patch(load, new HarmonyMethod(typeof(StartupLoading), nameof(DelaySettings)));
            MelonEvents.OnUpdate.Subscribe(Update, int.MinValue);
            MelonEvents.OnSceneWasUnloaded.Subscribe(OnUnload);
            SceneInitialization.Prepare(menu.GetType().Assembly);
            phase = Phase.Armed;
        }
        catch
        {
            Finish();
            throw;
        }
    }

    // The first Loader streams menu textures and meshes. Its 4 MB upload buffer
    // leaves the scene at 90% for seconds even after activation is allowed.
    internal static bool CanTuneUploads => QualitySettings.asyncUploadBufferSize == DefaultUploadMB;

    internal static void PrepareUploads()
    {
        // Another operation can change the buffer after the plan checks eligibility.
        if (!CanTuneUploads)
            throw new InvalidOperationException("The upload buffer changed during startup.");
        try
        {
            QualitySettings.asyncUploadBufferSize = MenuUploadMB;
            if (QualitySettings.asyncUploadBufferSize != MenuUploadMB)
                throw new InvalidOperationException("Unity did not accept the menu upload buffer size.");
            MelonEvents.OnSceneWasUnloaded.Subscribe(RestoreUploadBuffer, int.MinValue);
            MelonEvents.OnSceneWasLoaded.Subscribe(RestoreUploadBuffer, int.MinValue);
            MelonDebug.Msg($"SCP:SL menu upload buffer set to {MenuUploadMB} MB.");
        }
        catch
        {
            ResetUploadBuffer();
            throw;
        }
    }

    private static void RestoreUploadBuffer(int index, string name) => ResetUploadBuffer();

    private static void ResetUploadBuffer()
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
        if (index == preloaderIndex)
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
