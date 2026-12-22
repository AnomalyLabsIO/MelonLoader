using System;
using System.Reflection;
using System.Reflection.Emit;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Injection;
using Il2CppInterop.Runtime.InteropTypes;
using UnityEngine;
using Object = UnityEngine.Object;
using Objects = Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<UnityEngine.Object>;
using LoadAll = System.Func<string, Il2CppSystem.Type, Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<UnityEngine.Object>>;

namespace MelonLoader.CompatibilityLayers;

// The portable Unity reference predates ResourcesAPI. Bind only after this
// player's generated wrapper has loaded. Never compete with an existing override.
internal sealed class ResourceProvider
{
    private readonly Type api = typeof(Resources).Assembly.GetType("UnityEngine.ResourcesAPI", true);
    private readonly PropertyInfo slot, active;
    private readonly MethodInfo loadAll;
    private Il2CppObjectBase instance;

    internal readonly Func<string, Il2CppSystem.Type, Object> Load;
    internal readonly LoadAll Original;

    internal ResourceProvider()
    {
        slot = api.GetProperty("overrideAPI");
        active = api.GetProperty("ActiveAPI");
        var args = new[] { typeof(string), typeof(Il2CppSystem.Type) };
        loadAll = api.GetMethod("LoadAll", args);
        if (slot?.SetMethod?.IsStatic != true || slot.PropertyType != api || active?.PropertyType != api ||
            loadAll?.IsVirtual != true || loadAll.IsFinal || loadAll.ReturnType != typeof(Objects))
            throw new MissingMethodException("Incompatible Unity resource provider.");
        if (slot.GetValue(null) != null) throw new InvalidOperationException("Unity resource provider already set.");
        var previous = active.GetValue(null) ?? throw new InvalidOperationException("No default resource provider.");
        Load = api.GetMethod("Load", args).CreateDelegate<Func<string, Il2CppSystem.Type, Object>>(previous);
        Original = loadAll.CreateDelegate<LoadAll>(previous);
    }

    internal void Install(LoadAll callback)
    {
        if (slot.GetValue(null) != null) throw new InvalidOperationException("Unity resource provider changed.");
        var type = Adapter();
        type.GetField("Handler").SetValue(null, callback);
        ClassInjector.RegisterTypeInIl2Cpp(type);
        var ptr = IL2CPP.il2cpp_object_new(Il2CppClassPointerStore.GetNativeClassPointer(type));
        if (ptr == IntPtr.Zero) throw new InvalidOperationException("Cannot allocate resource provider.");
        instance = (Il2CppObjectBase)Activator.CreateInstance(type, ptr);
        ClassInjector.DerivedConstructorBody(instance);
        slot.SetValue(null, instance);
        if ((active.GetValue(null) as Il2CppObjectBase)?.Pointer != instance.Pointer)
            throw new InvalidOperationException("Unity ignored the resource provider.");
    }

    internal void Restore()
    {
        if (instance != null && (slot.GetValue(null) as Il2CppObjectBase)?.Pointer == instance.Pointer)
            slot.SetValue(null, null);
        instance = null;
    }

    // Emit only the IntPtr wrapping constructor and a LoadAll override that
    // forwards its two arguments to our C# handler. Other APIs stay inherited.
    private Type Adapter()
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("SCPSL.ConnectorResources"), AssemblyBuilderAccess.Run);
        var type = assembly.DefineDynamicModule("Provider").DefineType("SCPSL.ConnectorProvider",
            TypeAttributes.Public | TypeAttributes.Sealed, api);
        var ctor = type.DefineConstructor(MethodAttributes.Public, CallingConventions.Standard, [typeof(IntPtr)]);
        var il = ctor.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Call, api.GetConstructor([typeof(IntPtr)]));
        il.Emit(OpCodes.Ret);

        var handler = type.DefineField("Handler", typeof(LoadAll), FieldAttributes.Public | FieldAttributes.Static);
        var method = type.DefineMethod(loadAll.Name, MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.HideBySig,
            typeof(Objects), [typeof(string), typeof(Il2CppSystem.Type)]);
        il = method.GetILGenerator();
        il.Emit(OpCodes.Ldsfld, handler);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Ldarg_2);
        il.Emit(OpCodes.Callvirt, typeof(LoadAll).GetMethod("Invoke"));
        il.Emit(OpCodes.Ret);
        type.DefineMethodOverride(method, loadAll);
        return type.CreateType();
    }
}
