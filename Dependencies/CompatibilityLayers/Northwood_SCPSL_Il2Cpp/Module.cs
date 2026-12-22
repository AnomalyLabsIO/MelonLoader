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

    internal static bool Is1429 => UnityInformationHandler.GameVersion == "14.2.9" &&
        UnityInformationHandler.EngineVersion.ToString() == "6000.0.43f1";
    internal static bool Is1500 => UnityInformationHandler.GameVersion == "15.0.0" &&
        UnityInformationHandler.EngineVersion.ToString() == "6000.4.11f1";

    public override void OnInitialize()
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            return;

        // IL2CPP is ready here. OnPreInitialization is too late for plugin version checks.
#if SCPSL_RUNTIME_EXPERIMENT
        InitializeOfflineExperiment();
#else
        if (SetGameVersion() && (Is1429 || Is1500) && GetModuleHandleW("SL-AC.dll") == 0)
            OfflineHttp.Install(Is1429 ? "Assembly-CSharp.dll" : "Northwood.SCPSL.dll");

        // Only the standalone player loads this bootstrap.
        if (GetModuleHandleW("MelonLoader.Bootstrap.dll") == 0)
            return;

        MelonEvents.OnPreInitialization.Subscribe(() => MarkModded(false));
        MelonEvents.OnPreInitialization.Subscribe(() => EnsureOfflineMode(false));
#endif
        Il2CppInteropSignatureFix.Install();
        MelonEvents.OnSceneWasLoaded.Subscribe(StartupLoading.OnSceneLoaded, int.MinValue, unsubscribeOnFirstInvocation: true);
    }

    private bool SetGameVersion()
    {
        try
        {
            nint major = Field("Major"), minor = Field("Minor"), revision = Field("Revision");
            nint owner = il2cpp_field_get_parent(major);
            if (il2cpp_field_get_parent(minor) != owner || il2cpp_field_get_parent(revision) != owner)
                throw new AmbiguousMatchException("Version fields belong to different classes.");

            il2cpp_runtime_class_init(owner);
            il2cpp_field_static_get_value(major, out byte x);
            il2cpp_field_static_get_value(minor, out byte y);
            il2cpp_field_static_get_value(revision, out byte z);
            if ((x | y | z) == 0)
                throw new InvalidOperationException("Version fields were not initialized.");

            // VersionString can include a beta suffix. MelonGameVersion compares exact strings.
            string version = FormattableString.Invariant($"{x}.{y}.{z}");
            if (UnityInformationHandler.GameVersion != version)
                typeof(UnityInformationHandler).GetProperty(nameof(UnityInformationHandler.GameVersion))
                    .SetValue(null, version);
            LoggerInstance.Msg($"GameCore.Version: {version}");
            return true;
        }
        catch (Exception ex)
        {
            LoggerInstance.Warning($"Could not set the game version from GameCore.Version. {ex.Message}");
            return false;
        }

        static nint Field(string name) => FindStaticField("Version", name, ByteType, true, "GameCore")
            ?? throw new MissingFieldException("GameCore.Version", name);
    }

    private unsafe void MarkModded(bool required)
    {
        try
        {
            nint field = FindStaticField("CustomNetworkManager", "Modded", BooleanType, false, "")
                ?? throw new MissingFieldException("CustomNetworkManager", "Modded");
            // Run the static initializer first so it cannot reset the declaration.
            il2cpp_runtime_class_init(il2cpp_field_get_parent(field));
            byte enabled = 1;
            il2cpp_field_static_set_value(field, &enabled);
            if (required)
            {
                il2cpp_field_static_get_value(field, out byte value);
                if (value != 1)
                    throw new InvalidOperationException("Modded flag did not persist.");
            }
            LoggerInstance.Msg("Marked SCP:SL as modded.");
        }
        catch (Exception ex) when (!required)
        {
            LoggerInstance.Warning($"Could not mark SCP:SL as modded. {ex.Message}");
        }
    }

    private void EnsureOfflineMode(bool required)
    {
        try
        {
            // Older builds initialize a readonly Args field instead of a lazy property cache.
            nint? cache = FindStaticField("StartupArgs", "_argsCache", SzArrayType, false, "", "System");
            nint field = cache ?? FindStaticField("StartupArgs", "Args", SzArrayType, true, "", "System")
                ?? throw new MissingFieldException("Neither StartupArgs._argsCache nor StartupArgs.Args was found.");
            nint type = il2cpp_field_get_type(field);
            nint element = il2cpp_type_get_class_or_element_class(type);
            if (element == 0 || il2cpp_type_get_type(il2cpp_class_get_type(element)) != StringType)
                throw new InvalidOperationException("StartupArgs must contain a string array.");

            nint owner = il2cpp_field_get_parent(field);
            nint getter = cache.HasValue ? il2cpp_class_get_method_from_name(owner, "get_Args", 0) : 0;
            if (cache.HasValue && (getter == 0 || il2cpp_method_is_instance(getter) != 0 ||
                il2cpp_type_equals(il2cpp_method_get_return_type(getter), type) == 0))
                throw new MissingMethodException("StartupArgs", "get_Args");

            // Let the game populate its cache before appending to it.
            il2cpp_runtime_class_init(owner);
            var args = ReadArgs(field, getter);
            if (!HasNoAuth(args))
            {
                AppendNoAuth(field, element, args);
                if (!HasNoAuth(ReadArgs(field, getter)))
                    throw new InvalidOperationException("StartupArgs.Args did not retain -noauth.");
            }
            LoggerInstance.Msg("Verified -noauth in SCP:SL startup arguments.");
        }
        catch (Exception ex) when (!required)
        {
            LoggerInstance.Warning($"Could not ensure -noauth in SCP:SL startup arguments. {ex.Message}");
        }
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

    // The declaring assembly has changed between releases. Resolve by class and field.
    private static unsafe nint? FindStaticField(string className, string fieldName, int expectedType, bool initOnly, params string[] namespaces)
    {
        nint domain = il2cpp_domain_get();
        if (domain == 0)
            throw new InvalidOperationException("IL2CPP is not initialized.");

        const FieldAttributes mask = FieldAttributes.Static | FieldAttributes.Literal | FieldAttributes.InitOnly;
        var flags = initOnly ? FieldAttributes.Static | FieldAttributes.InitOnly : FieldAttributes.Static;
        nint? match = null;
        bool found = false;
        nint* assemblies = il2cpp_domain_get_assemblies(domain, out nuint count);
        for (nuint i = 0; assemblies != null && i < count; i++)
        {
            nint image = assemblies[i] == 0 ? 0 : il2cpp_assembly_get_image(assemblies[i]);
            if (image == 0)
                continue;
            foreach (string ns in namespaces)
            {
                nint owner = il2cpp_class_from_name(image, ns, className);
                if (owner == 0)
                    continue;
                nint field = il2cpp_class_get_field_from_name(owner, fieldName);
                if (field == 0)
                    continue;
                found = true;
                if (il2cpp_field_get_parent(field) != owner || (il2cpp_field_get_flags(field) & mask) != flags)
                    continue;
                nint type = il2cpp_field_get_type(field);
                if (type == 0 || il2cpp_type_get_type(type) != expectedType)
                    continue;
                if (match.HasValue && match != field)
                    throw new AmbiguousMatchException($"Multiple static {className}.{fieldName} fields found.");
                match = field;
            }
        }

        if (found && !match.HasValue)
            throw new InvalidOperationException($"Incompatible field {className}.{fieldName}.");
        return match;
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
    [DllImport(Library, ExactSpelling = true)] private static extern nint il2cpp_class_get_method_from_name(nint owner, string name, int count);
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
