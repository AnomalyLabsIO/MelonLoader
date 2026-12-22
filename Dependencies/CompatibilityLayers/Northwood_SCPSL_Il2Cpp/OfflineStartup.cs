#if SCPSL_RUNTIME_EXPERIMENT
using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MelonLoader.NativeUtils;
using static Il2CppInterop.Runtime.Runtime.Il2CppTypeEnum;

namespace MelonLoader.CompatibilityLayers;

internal sealed partial class ScpslModule
{
    // Only compiled into the lab build. A missing mandatory facility must stop
    // startup here. Ordinary optional layer initialization errors are recoverable.
    private void InitializeOfflineExperiment()
    {
        try
        {
            if (!System.Runtime.InteropServices.NativeLibrary.TryGetExport(GetModuleHandleW(null), "ScpslOfflineExperiment", out _) ||
                GetModuleHandleW("MelonLoader.Bootstrap.dll") == 0 || GetModuleHandleW("SL-AC.dll") != 0 || !SetGameVersion())
                throw new InvalidOperationException("Expected an isolated offline player and a readable game version.");
            InstallOfflineStartup();
            EnsureOfflineMode(required: true);
            MarkModded(required: true);
            LoggerInstance.Msg("SCP:SL offline startup ready.");
        }
        catch (Exception ex)
        {
            try { MelonLogger.Error($"Unsupported offline startup: {ex}"); }
            finally { Environment.Exit(78); }
        }
    }

    private static unsafe nint FindClass(string name, params string[] namespaces)
    {
        nint match = 0;
        nint* assemblies = il2cpp_domain_get_assemblies(il2cpp_domain_get(), out nuint count);
        if (namespaces.Length == 0) namespaces = new[] { "" };
        for (nuint i = 0; assemblies != null && i < count; i++)
        {
            nint image = assemblies[i] == 0 ? 0 : il2cpp_assembly_get_image(assemblies[i]);
            if (image == 0) continue;
            foreach (var ns in namespaces)
            {
                nint type = il2cpp_class_from_name(image, ns, name);
                if (type == 0) continue;
                if (match != 0 && type != match)
                    throw new AmbiguousMatchException(name);
                match = type;
            }
        }
        return match != 0 ? match : throw new TypeLoadException(name);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Scan { internal ulong Progress, Total; internal uint Completed; }

    private delegate void StartupCallback(nint method);
    private static int launcherCalls, serverCalls, authCalls;

    // The test host verifies the local data manifest before launching. Keep its
    // completed scan result alive while the unmodified game loads the scenes.
    private static unsafe void InstallOfflineStartup()
    {
        nint launcher = FindClass("LauncherCommunicator");
        nint init = Method(launcher, ".cctor", IL2CPP_TYPE_VOID);
        nint server = Method(FindClass("CentralServer", "", "Centrals"), "Init", IL2CPP_TYPE_VOID);
        nint auth = Method(FindClass("CentralAuthManager", "CentralAuth", ""), "Authentication", IL2CPP_TYPE_VOID);
        if (server == auth || server == init || auth == init)
            throw new InvalidOperationException("Unexpected shared startup method.");
        nint layout = NestedType(launcher, "VerificationProgress");
        if (il2cpp_class_is_valuetype(layout) == 0 || il2cpp_class_value_size(layout, out _) != 2 * sizeof(ulong))
            throw new TypeLoadException("VerificationProgress");
        nint* progress = Slot("AssetVerificationProgress", "LauncherCommunicator.VerificationProgress*");
        nint* finished = Slot("VerificationFinished", "System.UInt32*");
        if (progress == finished || *progress != 0 || *finished != 0)
            throw new InvalidOperationException("Unexpected launcher state.");

        OfflineHttp.Install(FindClass("NativeHttp"), FindClass("SteamDatagramRelayHandler", "Utils.Http.SDR"), FindClass("NewsLoader"));
        Attach(new NativeHook<StartupCallback>(server, (nint)(delegate* unmanaged<nint, void>)&OfflineServer));
        Attach(new NativeHook<StartupCallback>(auth, (nint)(delegate* unmanaged<nint, void>)&OfflineAuth));
        var initializer = new NativeHook<StartupCallback>(init, (nint)(delegate* unmanaged<nint, void>)&OfflineLauncher);
        Attach(initializer);
        try { il2cpp_runtime_class_init(launcher); }
        finally { initializer.Detach(); }
        if (launcherCalls != 1 || *progress != 0 || *finished != 0)
            throw new InvalidOperationException("Launcher had already initialized.");

        var scan = (Scan*)RuntimeHelpers.AllocateTypeAssociatedMemory(typeof(ScpslModule), sizeof(Scan));
        *scan = new Scan { Progress = 1, Total = 1, Completed = 1 };
        *progress = (nint)scan;
        *finished = (nint)(&scan->Completed);
        MelonEvents.OnApplicationQuit.Subscribe(() =>
            MelonLogger.Msg($"Offline startup calls: launcher={launcherCalls}, central={serverCalls}, auth={authCalls}."));

        nint* Slot(string name, string expected)
        {
            nint field = il2cpp_class_get_field_from_name(launcher, name);
            if (field == 0 || il2cpp_field_get_parent(field) != launcher ||
                (il2cpp_field_get_flags(field) & FieldAttributes.Static) == 0)
                throw new MissingFieldException("LauncherCommunicator", name);
            nint type = il2cpp_field_get_type(field);
            nint text = il2cpp_type_get_name(type);
            string actual;
            try { actual = Marshal.PtrToStringUTF8(text); }
            finally { il2cpp_free(text); }
            if (il2cpp_type_get_type(type) != (int)IL2CPP_TYPE_PTR || actual != expected)
                throw new TypeLoadException($"{name} has unexpected type {actual}.");
            byte* data = (byte*)il2cpp_class_get_static_field_data(launcher);
            nuint offset = il2cpp_field_get_offset(field);
            if (data == null || offset % (nuint)sizeof(nint) != 0 || offset > 4096)
                throw new InvalidOperationException(name);
            return (nint*)(data + offset);
        }
    }

    [UnmanagedCallersOnly] private static void OfflineLauncher(nint method) => launcherCalls++;
    [UnmanagedCallersOnly] private static void OfflineServer(nint method) => System.Threading.Interlocked.Increment(ref serverCalls);
    [UnmanagedCallersOnly] private static void OfflineAuth(nint method) => System.Threading.Interlocked.Increment(ref authCalls);
    [DllImport(Library, ExactSpelling = true)] private static extern nint il2cpp_type_get_name(nint type);
    [DllImport(Library, ExactSpelling = true)] private static extern void il2cpp_free(nint data);
}
#endif
