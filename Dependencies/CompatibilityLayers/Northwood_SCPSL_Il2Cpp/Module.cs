using System;
using System.Reflection;
using System.Runtime.InteropServices;
using MelonLoader.InternalUtils;
using MelonLoader.Modules;

[assembly: MelonLoader.PatchShield]
[assembly: AssemblyMetadata("SCPSL.GameVersion", "GameCore.Version")]
[assembly: AssemblyMetadata("MelonLoader.EarlyGeneration", "SCPSL_METADATA_VERSION")]

namespace MelonLoader.CompatibilityLayers;

internal sealed partial class ScpslModule : MelonModule
{
    private const string NoAuth = "-noauth";
    private const int BooleanType = 0x02, ByteType = 0x05, StringType = 0x0e, SzArrayType = 0x1d;

    [DllImport("MelonLoader.Bootstrap.dll", ExactSpelling = true)]
    private static extern int MelonLoader_OfflineAdvance(int next);

    public override void OnInitialize()
    {
        bool fallback = Array.IndexOf(Environment.GetCommandLineArgs(), "--skip-patch") >= 0;
        try
        {
            if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            {
                if (fallback) throw new PlatformNotSupportedException("Offline fallback requires Windows x64.");
                return;
            }

            bool standalone = GetModuleHandleW("MelonLoader.Bootstrap.dll") != 0;
            bool offline = GetModuleHandleW("SL-AC.dll") == 0;
            if (fallback && (!standalone || !offline))
                throw new InvalidOperationException("Offline fallback requires the standalone offline player.");

            // Resolve the full required contract before running any game initializer.
            // Only the fallback needs to acknowledge completion to the bootstrap.
            IndexImages();
            var plan = DefineStartup(fallback, standalone, offline);
            plan.Run(StartupPhase.BeforePlugins);
            if (!standalone) return;
            StartupScenes.Subscribe(plan, SimpleMenu);
            if (fallback && MelonLoader_OfflineAdvance(1) != 1)
                throw new InvalidOperationException("Unexpected offline initialization stage.");
            if (fallback) LoggerInstance.Msg("SCP:SL offline startup ready.");
        }
        catch (Exception ex) when (fallback)
        {
            try { MelonLogger.Error($"Unsupported offline startup: {ex}"); }
            finally { Environment.Exit(78); }
        }
        finally { images.Clear(); }
    }

    private bool SetGameVersion((nint Major, nint Minor, nint Revision) fields)
    {
        var (major, minor, revision) = fields;
        il2cpp_runtime_class_init(il2cpp_field_get_parent(major));
        il2cpp_field_static_get_value(major, out byte x);
        il2cpp_field_static_get_value(minor, out byte y);
        il2cpp_field_static_get_value(revision, out byte z);
        if ((x | y | z) == 0) return false;

        // Publish a numeric version for MelonGameVersion ranges. VersionString can include a beta suffix.
        string version = FormattableString.Invariant($"{x}.{y}.{z}");
        if (UnityInformationHandler.GameVersion != version)
            typeof(UnityInformationHandler).GetProperty(nameof(UnityInformationHandler.GameVersion))
                .SetValue(null, version);
        LoggerInstance.Msg($"GameCore.Version: {version}");
        return true;
    }

    private unsafe void MarkModded(nint field)
    {
        // Run the static initializer first so it cannot reset the declaration.
        il2cpp_runtime_class_init(il2cpp_field_get_parent(field));
        byte enabled = 1;
        il2cpp_field_static_set_value(field, &enabled);
        il2cpp_field_static_get_value(field, out byte value);
        if (value != 1)
            throw new InvalidOperationException("Modded flag did not persist.");
        LoggerInstance.Msg("Marked SCP:SL as modded.");
    }

    private static (nint Field, nint Element, nint Getter) BindArguments(nint field, string getterName)
    {
        nint type = il2cpp_field_get_type(field);
        nint element = il2cpp_type_get_class_or_element_class(type);
        if (element == 0 || il2cpp_type_get_type(il2cpp_class_get_type(element)) != StringType)
            throw new InvalidOperationException("StartupArgs must contain a string array.");

        nint owner = il2cpp_field_get_parent(field);
        nint getter = getterName != null ? Parameterless(owner, getterName) : 0;
        if (getterName != null && (getter == 0 || il2cpp_method_is_instance(getter) != 0 ||
            il2cpp_type_equals(il2cpp_method_get_return_type(getter), type) == 0))
            throw new MissingMethodException("StartupArgs", getterName);
        return (field, element, getter);
    }

    private void EnsureOfflineMode((nint Field, nint Element, nint Getter) fields)
    {
        var (field, element, getter) = fields;
        // Let the game populate its cache before appending to it.
        il2cpp_runtime_class_init(il2cpp_field_get_parent(field));
        var args = ReadArgs(field, getter);
        if (!HasNoAuth(args))
        {
            AppendNoAuth(field, element, args);
            if (!HasNoAuth(ReadArgs(field, getter)))
                throw new InvalidOperationException("StartupArgs.Args did not retain -noauth.");
        }
        LoggerInstance.Msg("Verified -noauth in SCP:SL startup arguments.");
    }

    private static unsafe nint* Elements(nint array) => (nint*)((byte*)array + il2cpp_array_object_header_size());

    private static unsafe ReadOnlySpan<nint> ReadArgs(nint field, nint getter)
    {
        nint array, exception = 0;
        if (getter == 0)
            il2cpp_field_static_get_value(field, out array);
        else
            array = il2cpp_runtime_invoke(getter, 0, 0, out exception);
        if (exception != 0 || array == 0)
            throw new InvalidOperationException("Could not read StartupArgs.Args.");
        return new ReadOnlySpan<nint>(Elements(array), checked((int)il2cpp_array_length(array)));
    }

    private static unsafe bool HasNoAuth(ReadOnlySpan<nint> args)
    {
        foreach (nint arg in args)
            if (arg != 0 && il2cpp_string_length(arg) == NoAuth.Length &&
                new ReadOnlySpan<char>(il2cpp_string_chars(arg), NoAuth.Length).SequenceEqual(NoAuth.AsSpan()))
                return true;
        return false;
    }

    private static unsafe void AppendNoAuth(nint field, nint element, ReadOnlySpan<nint> args)
    {
        nint array = il2cpp_array_new(element, (nuint)args.Length + 1);
        // Keep the new array alive across IL2CPP allocations until the static field owns it.
        nint handle = array == 0 ? 0 : il2cpp_gchandle_new(array, 0);
        if (handle == 0)
            throw new InvalidOperationException("Could not allocate the startup argument array.");
        try
        {
            nint* items = Elements(array);
            for (int i = 0; i < args.Length; i++)
                il2cpp_gc_wbarrier_set_field(array, items + i, args[i]);
            nint arg = il2cpp_string_new(NoAuth);
            if (arg == 0)
                throw new InvalidOperationException("Could not allocate the -noauth argument.");
            il2cpp_gc_wbarrier_set_field(array, items + args.Length, arg);
            il2cpp_field_static_set_value(field, (void*)array);
        }
        finally
        {
            il2cpp_gchandle_free(handle);
        }
    }

    private static nint? FindStaticField(nint owner, string fieldName, int expectedType, bool initOnly)
    {
        nint field = il2cpp_class_get_field_from_name(owner, fieldName);
        if (field == 0) return null;
        const FieldAttributes mask = FieldAttributes.Static | FieldAttributes.Literal | FieldAttributes.InitOnly;
        var flags = initOnly ? FieldAttributes.Static | FieldAttributes.InitOnly : FieldAttributes.Static;
        if (il2cpp_field_get_parent(field) != owner || (il2cpp_field_get_flags(field) & mask) != flags ||
            il2cpp_type_get_type(il2cpp_field_get_type(field)) != expectedType)
            throw new InvalidOperationException($"Incompatible field {fieldName}.");
        return field;
    }

    private const string Library = "GameAssembly.dll";
    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)] private static extern nint GetModuleHandleW(string name);
    [DllImport(Library, ExactSpelling = true)] private static extern nint il2cpp_domain_get();
    [DllImport(Library, ExactSpelling = true)] private static extern unsafe nint* il2cpp_domain_get_assemblies(nint domain, out nuint size);
    [DllImport(Library, ExactSpelling = true)] private static extern nint il2cpp_assembly_get_image(nint assembly);
    [DllImport(Library, ExactSpelling = true)] private static extern nint il2cpp_class_from_name(nint image, string ns, string name);
    [DllImport(Library, ExactSpelling = true)] private static extern nint il2cpp_class_get_field_from_name(nint owner, string name);
    [DllImport(Library, ExactSpelling = true)] private static extern nint il2cpp_field_get_parent(nint field);
    [DllImport(Library, ExactSpelling = true)] private static extern FieldAttributes il2cpp_field_get_flags(nint field);
    [DllImport(Library, ExactSpelling = true)] private static extern nint il2cpp_field_get_type(nint field);
    [DllImport(Library, ExactSpelling = true)] private static extern int il2cpp_type_get_type(nint type);
    [DllImport(Library, ExactSpelling = true)] private static extern void il2cpp_runtime_class_init(nint owner);
    [DllImport(Library, ExactSpelling = true)] private static extern void il2cpp_field_static_get_value(nint field, out nint value);
    [DllImport(Library, ExactSpelling = true)] private static extern void il2cpp_field_static_get_value(nint field, out byte value);
    [DllImport(Library, ExactSpelling = true)] private static extern unsafe void il2cpp_field_static_set_value(nint field, void* value);
    [DllImport(Library, ExactSpelling = true)] private static extern nint il2cpp_type_get_class_or_element_class(nint type);
    [DllImport(Library, ExactSpelling = true)] private static extern nint il2cpp_class_get_type(nint owner);
    [DllImport(Library, ExactSpelling = true)] private static extern byte il2cpp_method_is_instance(nint method);
    [DllImport(Library, ExactSpelling = true)] private static extern nint il2cpp_method_get_return_type(nint method);
    [DllImport(Library, ExactSpelling = true)] private static extern byte il2cpp_type_equals(nint left, nint right);
    [DllImport(Library, ExactSpelling = true)] private static extern nint il2cpp_runtime_invoke(nint method, nint obj, nint parameters, out nint exception);
    [DllImport(Library, ExactSpelling = true)] private static extern uint il2cpp_array_object_header_size();
    [DllImport(Library, ExactSpelling = true)] private static extern uint il2cpp_array_length(nint array);
    [DllImport(Library, ExactSpelling = true)] private static extern nint il2cpp_array_new(nint element, nuint length);
    [DllImport(Library, ExactSpelling = true)] private static extern nint il2cpp_gchandle_new(nint obj, byte pinned);
    [DllImport(Library, ExactSpelling = true)] private static extern void il2cpp_gchandle_free(nint handle);
    [DllImport(Library, ExactSpelling = true)] private static extern unsafe void il2cpp_gc_wbarrier_set_field(nint obj, nint* address, nint value);
    [DllImport(Library, ExactSpelling = true)] private static extern nint il2cpp_string_new(string text);
    [DllImport(Library, ExactSpelling = true)] private static extern int il2cpp_string_length(nint text);
    [DllImport(Library, ExactSpelling = true)] private static extern unsafe char* il2cpp_string_chars(nint text);
}
