using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime.Runtime;
using MelonLoader.NativeUtils;

namespace MelonLoader.CompatibilityLayers;

internal sealed partial class ScpslModule
{
    private static readonly HashSet<nint> images = new();
    private static unsafe void IndexImages()
    {
        nint domain = il2cpp_domain_get();
        if (domain == 0) return;
        nint* assemblies = il2cpp_domain_get_assemblies(domain, out nuint count);
        for (nuint i = 0; assemblies != null && i < count; i++)
        {
            nint image = assemblies[i] == 0 ? 0 : il2cpp_assembly_get_image(assemblies[i]);
            if (image != 0) images.Add(image);
        }
    }

    private static nint FindClass(bool optional, params string[] names)
    {
        nint match = 0;
        foreach (var qualified in names)
        {
            int dot = qualified.LastIndexOf('.');
            string ns = dot < 0 ? "" : qualified[..dot];
            string name = qualified[(dot + 1)..];
            foreach (var image in images)
            {
                nint type = il2cpp_class_from_name(image, ns, name);
                if (type == 0) continue;
                if (match != 0 && type != match) throw new AmbiguousMatchException(qualified);
                match = type;
            }
        }
        return match != 0 || optional ? match : throw new TypeLoadException(string.Join(", ", names));
    }

    // Field offsets on boxed IL2CPP value types include the object header.
    private static void CheckMember(nint owner, string name, int offset, Il2CppTypeEnum kind,
        nint nested = 0)
    {
        nint field = il2cpp_class_get_field_from_name(owner, name);
        if (field == 0 || il2cpp_field_get_parent(field) != owner ||
            (il2cpp_field_get_flags(field) & FieldAttributes.Static) != 0 ||
            il2cpp_field_get_offset(field) != il2cpp_object_header_size() + (nuint)offset ||
            il2cpp_type_get_type(il2cpp_field_get_type(field)) != (int)kind ||
            (nested != 0 && il2cpp_type_equals(il2cpp_field_get_type(field), il2cpp_class_get_type(nested)) == 0))
            throw new TypeLoadException($"Incompatible value type member {name} at offset {offset}.");
    }

    [DllImport(Library, ExactSpelling = true)] private static extern uint il2cpp_object_header_size();

    [DllImport(Library, ExactSpelling = true)] private static extern nint il2cpp_type_get_name(nint type);
    [DllImport(Library, ExactSpelling = true)] private static extern void il2cpp_free(nint data);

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
        nint method = type == 0 ? 0 : Parameterless(type, name);
        if (method == 0 || il2cpp_method_get_class(method) != type ||
            (il2cpp_method_is_instance(method) != 0) != instance ||
            il2cpp_type_get_type(il2cpp_method_get_return_type(method)) != (int)result || *(nint*)method == 0)
            throw new MissingMethodException(name);
        return *(nint*)method;
    }

    private static nint Parameterless(nint type, string name)
    {
        nint iterator = 0, candidate, match = 0;
        while ((candidate = il2cpp_class_get_methods(type, ref iterator)) != 0)
        {
            if (il2cpp_method_get_param_count(candidate) != 0 ||
                Marshal.PtrToStringUTF8(il2cpp_method_get_name(candidate)) != name)
                continue;
            if (match != 0 || il2cpp_method_is_generic(candidate) != 0)
                throw new AmbiguousMatchException(name);
            match = candidate;
        }
        return match;
    }

    [DllImport(Library, ExactSpelling = true)] private static extern nint il2cpp_class_get_methods(nint type, ref nint iterator);
    [DllImport(Library, ExactSpelling = true)] private static extern uint il2cpp_method_get_param_count(nint method);
    [DllImport(Library, ExactSpelling = true)] private static extern nint il2cpp_method_get_name(nint method);
    [DllImport(Library, ExactSpelling = true)] private static extern byte il2cpp_method_is_generic(nint method);

    [DllImport(Library, ExactSpelling = true)] private static extern nint il2cpp_class_get_nested_types(nint owner, ref nint iterator);
    [DllImport(Library, ExactSpelling = true)] private static extern nint il2cpp_class_get_name(nint type);
    [DllImport(Library, ExactSpelling = true)] private static extern byte il2cpp_class_is_valuetype(nint type);
    [DllImport(Library, ExactSpelling = true)] private static extern int il2cpp_class_value_size(nint type, out uint alignment);
    [DllImport(Library, ExactSpelling = true)] private static extern nuint il2cpp_field_get_offset(nint field);
    [DllImport(Library, ExactSpelling = true)] private static extern nint il2cpp_class_get_static_field_data(nint type);
    [DllImport(Library, ExactSpelling = true)] private static extern nint il2cpp_method_get_class(nint method);
}
