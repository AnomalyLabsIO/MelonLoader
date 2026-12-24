using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using MelonLoader.InternalUtils;

namespace MelonLoader.NativeHost;

internal static unsafe class NativeEntryPoint
{
    // Prevent GC
    private static Action? startDel;

    // The argument should first hold the bootstrap handle, and return the start function ptr
    [UnmanagedCallersOnly]
    private static void NativeEntry(nint* startFunc) => Enter(startFunc, false);

#if WINDOWS && X64
    [UnmanagedCallersOnly]
    private static void NativeEntryOffline(nint* startFunc)
    {
        try { Enter(startFunc, true); }
        catch (Exception ex)
        {
            // Contain binding failures at the unmanaged boundary. The armed
            // bootstrap rejects a null pointer before returning to Unity.
            *startFunc = 0;
            Console.Error.WriteLine(ex);
        }
    }
#endif

    private static void Enter(nint* startFunc, bool offline)
    {
        var currentAsm = typeof(NativeEntryPoint).Assembly;

        var asm = AssemblyLoadContext.Default.LoadFromAssemblyPath(currentAsm.Location);
        var type = asm.GetType("MelonLoader.NativeHost.NativeEntryPoint", true)!;
        var init = type.GetMethod(nameof(Initialize), BindingFlags.Static | BindingFlags.NonPublic)!;
        init.Invoke(null, [(nint)startFunc, offline]);
    }

    private static void Initialize(nint* startFunc, bool offline)
    {
        AssemblyLoadContext.Default.Resolving += OnResolveAssembly;
        
        // Resolve the actual core after registering the resolver, before any
        // code capable of loading plugins. An older core lacks this gate.
#if WINDOWS && X64
        if (offline && !HasOfflineGate())
            throw new InvalidOperationException("The managed loader did not request offline startup.");
#endif
        CallInit(startFunc);
    }

#if WINDOWS && X64
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool HasOfflineGate() => BootstrapInterop.OfflineRequired;
#endif

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void CallInit(nint* startFunc)
    {
        var bootstrapHandle = *startFunc;

        startDel = BootstrapInterop.Start;
        *startFunc = Marshal.GetFunctionPointerForDelegate(startDel);

        string err = BootstrapInterop.Initialize(bootstrapHandle);
        if (err != null)
            throw new Exception(err);
    }

    private static Assembly? OnResolveAssembly(AssemblyLoadContext alc, AssemblyName name)
    {
        var ourDir = Path.GetDirectoryName(typeof(NativeEntryPoint).Assembly.Location)!;

        var potentialDllPath = Path.Combine(ourDir, name.Name + ".dll");

        return File.Exists(potentialDllPath) ? alc.LoadFromAssemblyPath(potentialDllPath) : null;
    }
}
