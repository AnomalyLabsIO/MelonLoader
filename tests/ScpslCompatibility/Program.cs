using System.Reflection;
using System.Runtime.InteropServices;
using MelonLoader;
using MelonLoader.CompatibilityLayers;
using MelonLoader.InternalUtils;

// Bind only the synthetic DLL built beside this test.
var fixture = NativeLibrary.Load(Path.Combine(AppContext.BaseDirectory, "GameAssembly.dll"));
NativeLibrary.SetDllImportResolver(typeof(ScpslModule).Assembly,
    (name, _, _) => name == "GameAssembly.dll" ? fixture : IntPtr.Zero);

[DllImport("GameAssembly.dll", EntryPoint = "calls")] static extern int Calls();
[DllImport("GameAssembly.dll", EntryPoint = "configure")]
static extern void Configure(FieldAttributes flags, int type, int inherited, int duplicate, int ready);
[DllImport("GameAssembly.dll", EntryPoint = "configure_args")] static extern void ConfigureArgs(ArgsCase scenario);
[DllImport("GameAssembly.dll", EntryPoint = "args_ok")] static extern int ArgsOk();
[DllImport("GameAssembly.dll", EntryPoint = "configure_version")] static extern void ConfigureVersion(VersionCase scenario);

var module = new ScpslModule();
void CheckVersion(VersionCase scenario, string initial, string expected = null, bool ready = true)
{
    Configure(0, 0, 0, 0, ready ? 1 : 0);
    ConfigureVersion(scenario);
    UnityInformationHandler.Reset(initial);
    var results = module.LoggerInstance.Results;
    results.Clear();
    OfflineHttp.Image = null;
    module.OnInitialize();
    if (UnityInformationHandler.GameVersion != (expected ?? initial) || !results.SequenceEqual(new[] { expected != null }))
        throw new Exception($"Incorrect version for {scenario}: {UnityInformationHandler.GameVersion}");
    string image = expected switch { "14.2.9" => "Assembly-CSharp.dll", "15.0.0" => "Northwood.SCPSL.dll", _ => null };
    if (OfflineHttp.Image != image)
        throw new Exception($"Unexpected offline HTTP registration for {scenario}: {OfflineHttp.Image}");
    Console.WriteLine($"PASS {scenario} version from {initial} to {UnityInformationHandler.GameVersion} (runtime ready: {ready})");
}

CheckVersion(VersionCase.V14, "14.1.0", "14.2.9");
CheckVersion(VersionCase.V15, "UNKNOWN", "15.0.0");
CheckVersion(VersionCase.V15, "15.0.0", "15.0.0");
CheckVersion(VersionCase.V15, "UNKNOWN", ready: false);
foreach (var invalid in Enum.GetValues<VersionCase>().Skip(2))
    CheckVersion(invalid, "14.2.9");
if (MelonEvents.OnPreInitialization.Callback != null || MelonEvents.OnSceneWasLoaded.Callback != null ||
    Il2CppInteropSignatureFix.Installations != 0)
    throw new Exception("Proxy loader unexpectedly registered standalone callbacks");
Console.WriteLine("PASS proxy loader shares version detection and offline HTTP only");

string bootstrap = Path.Combine(AppContext.BaseDirectory, "MelonLoader.Bootstrap.dll");
File.Copy(Path.Combine(AppContext.BaseDirectory, "GameAssembly.dll"), bootstrap, overwrite: true);
NativeLibrary.Load(bootstrap);
CheckVersion(VersionCase.V14, "UNKNOWN", "14.2.9");
if (!ScpslModule.Is1429 || Il2CppInteropSignatureFix.Installations != 1 || MelonEvents.OnPreInitialization.Callback == null ||
    MelonEvents.OnSceneWasLoaded.Callback != StartupLoading.OnSceneLoaded)
    throw new Exception("Expected deferred initialization");
Console.WriteLine("PASS standalone has the correct version before its startup callbacks");

const FieldAttributes writable = FieldAttributes.Public | FieldAttributes.Static;
void Check(string name, bool success = false, FieldAttributes flags = writable,
    int type = 2, int inherited = 0, int duplicate = 0, int ready = 1, ArgsCase argsCase = ArgsCase.Lazy,
    string gameVersion = "15.0.0")
{
    Configure(flags, type, inherited, duplicate, ready);
    UnityInformationHandler.Reset(gameVersion);
    ConfigureArgs(argsCase);
    var results = module.LoggerInstance.Results;
    results.Clear();
    MelonEvents.OnPreInitialization.Callback();
    bool offline = ready != 0 && argsCase is ArgsCase.Lazy or ArgsCase.Warm or ArgsCase.Empty or ArgsCase.WarmAppend
        or ArgsCase.Both or ArgsCase.Direct or ArgsCase.DirectWarm;
    int expectedCalls = success ? 1231 : 11;
    if (ready != 0 && (argsCase == ArgsCase.Missing || argsCase >= ArgsCase.Direct))
        expectedCalls = expectedCalls * 10 + 1; // Second lookup for the legacy Args field.
    if (Calls() != expectedCalls || !results.SequenceEqual(new[] { success, offline }) || ArgsOk() == 0)
        throw new Exception($"{name} failed with call sequence {Calls()}, results [{string.Join(", ", results)}], args_ok {ArgsOk()}");
    Console.WriteLine($"PASS {name}");
}

Check("initialize before marking modded and append -noauth after the original arguments", success: true);
Check("ambiguous declarations", duplicate: 1);
Check("instance field", flags: FieldAttributes.Public);
Check("read-only field", flags: writable | FieldAttributes.InitOnly);
Check("literal field", flags: writable | FieldAttributes.Literal);
Check("non-boolean field", type: 8);
Check("inherited field", inherited: 1);
Check("uninitialized runtime", ready: 0);
Check("preserve existing -noauth in System.StartupArgs", success: true, argsCase: ArgsCase.Warm);
Check("append to a populated System.StartupArgs cache", success: true, argsCase: ArgsCase.WarmAppend);
Check("append to an empty cache", success: true, argsCase: ArgsCase.Empty);
Check("missing both _argsCache and Args", success: true, argsCase: ArgsCase.Missing);
Check("non-string array", success: true, argsCase: ArgsCase.WrongElement);
Check("incompatible Args getter return type", success: true, argsCase: ArgsCase.WrongGetter);
Check("Args getter exception", success: true, argsCase: ArgsCase.GetterError);
Check("release the array handle when string allocation fails", success: true, argsCase: ArgsCase.StringError);
Check("detect a write ignored by the Args getter", success: true, argsCase: ArgsCase.IgnoredWrite);
Check("ambiguous _argsCache declarations", success: true, argsCase: ArgsCase.Duplicate);
Check("prefer _argsCache when both fields exist", success: true, argsCase: ArgsCase.Both);
Check("reject a read-only _argsCache without trying Args", success: true, argsCase: ArgsCase.ReadOnlyCache);
Check("14.2.9 uses the cache when present", success: true, gameVersion: "14.2.9");
Check("14.2.7 falls back to the static Args field", success: true, argsCase: ArgsCase.Direct, gameVersion: "14.2.7");
Check("unknown version falls back to Args", success: true, argsCase: ArgsCase.Direct, gameVersion: "UNKNOWN");
Check("14.2.9 initializes and reads the static Args field", success: true, argsCase: ArgsCase.Direct, gameVersion: "14.2.9");
Check("14.2.9 preserves existing offline argument", success: true, argsCase: ArgsCase.DirectWarm, gameVersion: "14.2.9");
Check("14.2.9 rejects a literal Args field", success: true, argsCase: ArgsCase.DirectLiteral, gameVersion: "14.2.9");
Check("14.2.9 detects an ignored Args write", success: true, argsCase: ArgsCase.DirectIgnored, gameVersion: "14.2.9");

enum VersionCase { V14, V15, MissingRevision, WrongByte, Mutable, Split, Ambiguous, Zero }
enum ArgsCase { Lazy, Warm, Empty, Missing, WrongElement, GetterError, StringError, IgnoredWrite, Duplicate, WarmAppend,
    WrongGetter, Both, ReadOnlyCache, Direct, DirectWarm, DirectLiteral, DirectIgnored }

namespace MelonLoader.InternalUtils
{
    internal static class UnityInformationHandler
    {
        public static string GameVersion { get; private set; }
        internal static void Reset(string version) => GameVersion = version;
        public static string EngineVersion => GameVersion is "14.2.7" or "14.2.9" ? "6000.0.43f1" : "6000.4.11f1";
    }
}

namespace MelonLoader
{
    internal sealed class PatchShieldAttribute : Attribute { }
    internal static class MelonEvents
    {
        internal static readonly TestEvent OnPreInitialization = new();
        internal static readonly SceneEvent OnSceneWasLoaded = new();
        internal sealed class SceneEvent
        {
            public Action<int, string> Callback;
            public void Subscribe(Action<int, string> callback, int priority, bool unsubscribeOnFirstInvocation)
            {
                if (!unsubscribeOnFirstInvocation || priority != int.MinValue)
                    throw new Exception("Expected one early scene hook");
                Callback = callback;
            }
        }
        internal sealed class TestEvent
        {
            public Action Callback;
            public void Subscribe(Action callback) => Callback += callback;
        }
    }
}

namespace MelonLoader.CompatibilityLayers
{
    internal static class OfflineHttp
    {
        internal static string Image;
        internal static void Install(string image) => Image = image;
    }

    internal static class Il2CppInteropSignatureFix
    {
        internal static int Installations;
        internal static void Install() => Installations++;
    }

    // This native fixture exercises pre-initialization only. Unity is not present.
    internal static class StartupLoading
    {
        internal static void OnSceneLoaded(int index, string name) => throw new NotSupportedException();
    }
}

namespace MelonLoader.Modules
{
    internal abstract class MelonModule
    {
        public abstract void OnInitialize();
        public readonly Log LoggerInstance = new();
        public sealed class Log
        {
            public readonly List<bool> Results = new();
            public void Msg(string text) => Results.Add(true);
            public void Warning(string text) => Results.Add(false);
        }
    }
}
