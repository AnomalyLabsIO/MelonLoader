using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MelonLoader.NativeUtils;
using static Il2CppInterop.Runtime.Runtime.Il2CppTypeEnum;

namespace MelonLoader.CompatibilityLayers;

internal sealed partial class ScpslModule
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Scan { internal ulong Progress, Total; internal uint Completed; }

    private delegate void StartupCallback(nint method);
    private static int launcherCalls, serverCalls, authCalls;

    // The offline launcher has a single startup step. Keep the completion
    // record alive for later scenes that read the game-owned pointer slots.
    private static unsafe Action PrepareOfflineStartup(nint launcher, nint serverType, nint authType)
    {
        nint init = Method(launcher, ".cctor", IL2CPP_TYPE_VOID);
        nint server = Method(serverType, "Init", IL2CPP_TYPE_VOID);
        nint auth = Method(authType, "Authentication", IL2CPP_TYPE_VOID);
        if (server == auth || server == init || auth == init)
            throw new InvalidOperationException("Unexpected shared startup method.");
        nint layout = NestedType(launcher, "VerificationProgress");
        if (il2cpp_class_is_valuetype(layout) == 0 || il2cpp_class_value_size(layout, out _) != 2 * sizeof(ulong))
            throw new TypeLoadException("VerificationProgress");
        CheckMember(layout, "Progress", 0, IL2CPP_TYPE_U8);
        CheckMember(layout, "Total", 8, IL2CPP_TYPE_U8);
        nint* progress = Slot("AssetVerificationProgress", "LauncherCommunicator.VerificationProgress*", 0);
        nint* finished = Slot("VerificationFinished", "System.UInt32*", 8);
        if (progress == finished || *progress != 0 || *finished != 0)
            throw new InvalidOperationException("Unexpected launcher state.");

        return Apply;

        void Apply()
        {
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
        }

        nint* Slot(string name, string expected, nuint expectedOffset)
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
            if (data == null || offset != expectedOffset)
                throw new InvalidOperationException($"Unexpected {name} slot at offset {offset}.");
            return (nint*)(data + offset);
        }
    }

    [UnmanagedCallersOnly] private static void OfflineLauncher(nint method) => launcherCalls++;
    [UnmanagedCallersOnly] private static void OfflineServer(nint method) => System.Threading.Interlocked.Increment(ref serverCalls);
    [UnmanagedCallersOnly] private static void OfflineAuth(nint method) => System.Threading.Interlocked.Increment(ref authCalls);
}
