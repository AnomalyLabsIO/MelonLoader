using System;
using System.Reflection;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime.Runtime;
using MelonLoader.NativeUtils;

namespace MelonLoader.CompatibilityLayers;

internal sealed partial class ScpslModule
{
    private static void Attach<T>(NativeHook<T> hook) where T : Delegate
    {
        hook.Attach();
        if (hook.TrampolineHandle == IntPtr.Zero || hook.TrampolineHandle == hook.Target)
            throw new InvalidOperationException($"Could not attach {typeof(T).Name}.");
    }

    private static nint NestedType(nint owner, string name, bool iteratorType = false)
    {
        nint iterator = 0, type, match = 0;
        while (owner != 0 && (type = il2cpp_class_get_nested_types(owner, ref iterator)) != 0)
        {
            string candidate = Marshal.PtrToStringUTF8(il2cpp_class_get_name(type));
            if (iteratorType ? !candidate.StartsWith(name, StringComparison.Ordinal) ||
                !uint.TryParse(candidate.AsSpan(name.Length), out _) : candidate != name)
                continue;
            if (match != 0)
                throw new AmbiguousMatchException(name);
            match = type;
        }
        return match != 0 ? match : throw new TypeLoadException(name);
    }

    private static unsafe nint Method(nint type, string name, Il2CppTypeEnum result, bool instance = false)
    {
        nint method = type == 0 ? 0 : il2cpp_class_get_method_from_name(type, name, 0);
        if (method == 0 || il2cpp_method_get_class(method) != type ||
            (il2cpp_method_is_instance(method) != 0) != instance ||
            il2cpp_type_get_type(il2cpp_method_get_return_type(method)) != (int)result || *(nint*)method == 0)
            throw new MissingMethodException(name);
        return *(nint*)method;
    }

    [DllImport(Library, ExactSpelling = true)] private static extern nint il2cpp_class_get_nested_types(nint owner, ref nint iterator);
    [DllImport(Library, ExactSpelling = true)] private static extern nint il2cpp_class_get_name(nint type);
    [DllImport(Library, ExactSpelling = true)] private static extern byte il2cpp_class_is_valuetype(nint type);
    [DllImport(Library, ExactSpelling = true)] private static extern int il2cpp_class_value_size(nint type, out uint alignment);
    [DllImport(Library, ExactSpelling = true)] private static extern nuint il2cpp_field_get_offset(nint field);
    [DllImport(Library, ExactSpelling = true)] private static extern nint il2cpp_class_get_static_field_data(nint type);
    [DllImport(Library, ExactSpelling = true)] private static extern nint il2cpp_method_get_class(nint method);
}
