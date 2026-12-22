using System.Diagnostics;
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

[DllImport("GameAssembly.dll", EntryPoint = "fallback_calls")] static extern int FallbackCalls();
[DllImport("MelonLoader.Bootstrap.dll", EntryPoint = "MelonLoader_OfflineAdvance")] static extern int Advance(int stage);

const FieldAttributes writable = FieldAttributes.Public | FieldAttributes.Static;
string bootstrap = Path.Combine(AppContext.BaseDirectory, "MelonLoader.Bootstrap.dll");
var module = new ScpslModule();
if (args.Length >= 2 && args[0] == "child")
{
    string scenario = args[1];
    if (scenario != "proxy") NativeLibrary.Load(bootstrap);
    Configure(scenario == "missing" ? 0 : writable, 2, 0, 0, 1);
    ConfigureVersion(VersionCase.V15);
    ConfigureArgs(scenario == "ignored" ? ArgsCase.IgnoredWrite : ArgsCase.Lazy);
    if (scenario == "duplicate") Advance(1);
    module.OnInitialize();
    bool fallback = scenario == "fallback";
    if ((FallbackCalls() > 0) != fallback || ScpslModule.Applied != fallback ||
        (Advance(2) == 1) != fallback || !OfflineHttp.Installed || !StartupScenes.Subscribed ||
        ArgsOk() == 0 || Calls() != 123)
        throw new Exception($"Unexpected startup for {scenario}");
    return;
}

void CheckChild(string scenario, string flag, string error = null)
{
    var start = new ProcessStartInfo(Environment.ProcessPath)
    {
        ArgumentList = { "child", scenario, flag },
        UseShellExecute = false,
        RedirectStandardError = true
    };
    using var process = Process.Start(start);
    if (!process.WaitForExit(10000))
    {
        process.Kill();
        throw new TimeoutException(scenario);
    }
    string diagnostics = process.StandardError.ReadToEnd();
    if (process.ExitCode != (error == null ? 0 : 78) || (error != null && !diagnostics.Contains(error)))
        throw new Exception($"Unexpected {scenario} exit {process.ExitCode}: {diagnostics}");
    Console.WriteLine($"PASS {scenario} {flag} exit {process.ExitCode}");
}

void CheckVersion(VersionCase scenario, string initial, string expected = null, bool ready = true)
{
    Configure(0, 0, 0, 0, ready ? 1 : 0);
    ConfigureVersion(scenario);
    UnityInformationHandler.Reset(initial);
    var results = module.LoggerInstance.Results;
    results.Clear();
    OfflineHttp.Installed = false;
    module.OnInitialize();
    if (UnityInformationHandler.GameVersion != (expected ?? initial) || results.Any() != (expected != null))
        throw new Exception($"Incorrect version for {scenario}: {UnityInformationHandler.GameVersion}");
    if (OfflineHttp.Installed != ready || FallbackCalls() != 0)
        throw new Exception($"Unexpected offline HTTP or fallback registration for {scenario}");
    Console.WriteLine($"PASS {scenario} version from {initial} to {UnityInformationHandler.GameVersion} (runtime ready: {ready})");
}

CheckVersion(VersionCase.V14, "14.1.0", "14.2.9");
CheckVersion(VersionCase.V15, "UNKNOWN", "15.0.0");
CheckVersion(VersionCase.V15, "15.0.0", "15.0.0");
CheckVersion(VersionCase.V15, "UNKNOWN", ready: false);
foreach (var invalid in Enum.GetValues<VersionCase>().Skip(2))
    CheckVersion(invalid, "14.2.9");
if (StartupScenes.Subscribed || Il2CppInteropSignatureFix.Installations != 0)
    throw new Exception("Proxy loader unexpectedly registered standalone callbacks");
Console.WriteLine("PASS proxy loader shares version detection and offline HTTP only");

File.Copy(Path.Combine(AppContext.BaseDirectory, "GameAssembly.dll"), bootstrap, overwrite: true);
CheckChild("fallback", "--skip-patch");
CheckChild("case", "--SKIP-PATCH");
CheckChild("prefix", "--skip-patch-extra");
CheckChild("value", "--skip-patch=true");
CheckChild("missing", "--skip-patch", "Could not prepare Modded declaration");
CheckChild("ignored", "--skip-patch", "Could not apply Offline mode");
CheckChild("duplicate", "--skip-patch", "Unexpected offline initialization stage");
CheckChild("proxy", "--skip-patch", "requires the standalone offline player");
NativeLibrary.Load(bootstrap);

void Check(string name, bool success = false, FieldAttributes flags = writable,
    int type = 2, int inherited = 0, int duplicate = 0, int ready = 1, ArgsCase argsCase = ArgsCase.Lazy,
    string gameVersion = "15.0.0")
{
    Configure(flags, type, inherited, duplicate, ready);
    UnityInformationHandler.Reset(gameVersion);
    ConfigureArgs(argsCase);
    var results = module.LoggerInstance.Results;
    results.Clear();
    ConfigureVersion(gameVersion == "14.2.9" ? VersionCase.V14 : VersionCase.V15);
    module.OnInitialize();
    if (!StartupScenes.Subscribed || Il2CppInteropSignatureFix.Installations == 0 ||
        FallbackCalls() != 0 || ScpslModule.Applied)
        throw new Exception($"Invalid standalone registration for {name}");
    bool offline = ready != 0 && argsCase is ArgsCase.Lazy or ArgsCase.Warm or ArgsCase.Empty or ArgsCase.WarmAppend
        or ArgsCase.Both or ArgsCase.Direct or ArgsCase.DirectWarm;
    if (Calls() != (success ? 123 : 1) || ArgsOk() == 0 ||
        results.Any(message => message.StartsWith("Marked")) != success ||
        results.Any(message => message.StartsWith("Verified")) != offline)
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
    }
}

namespace MelonLoader
{
    internal sealed class PatchShieldAttribute : Attribute { }
    internal static class MelonLogger
    {
        internal static void Warning(string message) { }
        internal static void Error(string message) => Console.Error.WriteLine(message);
    }
    internal static class MelonDebug { internal static void Msg(string message) { } }
}

namespace MelonLoader.CompatibilityLayers
{
    internal static class OfflineHttp
    {
        internal static bool Installed;
        internal static Action Prepare(nint http, nint relay, nint news) => () => Installed = true;
    }

    internal sealed partial class ScpslModule
    {
        internal static bool Applied;
        private static Action PrepareOfflineStartup(nint launcher, nint server, nint auth) => () => Applied = true;
    }

    internal static class Il2CppInteropSignatureFix
    {
        internal static int Installations;
        internal static void Install() => Installations++;
    }

    // No generated wrappers are loaded by this native fixture.
    internal sealed class StartupScenes
    {
        internal static bool Subscribed;
        internal static void Subscribe(StartupPlan plan, string simpleMenu) => Subscribed = true;
        internal bool PreloadEnabled => false;
        internal bool PreloadWind => false;
        internal bool HasPreloaderMenu => false;
        internal Action PrepareResources(string a, string b, string c) => throw new NotSupportedException();
        internal Type Resolve(string type) => throw new NotSupportedException();
    }
    internal static class ConnectorResources
    {
        internal static void Start(string key) { }
        internal static Action Prepare(Type settings) => throw new NotSupportedException();
    }
    internal static class StartupTranslations
    {
        internal static void PrepareCatalog(Type type) => throw new NotSupportedException();
        internal static void PrepareItems(Type reader, Type items) => throw new NotSupportedException();
    }
    internal static class FacilityLoading { internal static void Install(Type operation) => throw new NotSupportedException(); }
    internal static class StartupLoading { internal static void PrepareUploads() => throw new NotSupportedException(); }
}

namespace Il2CppInterop.Runtime.Runtime { internal enum Il2CppTypeEnum { } }
namespace MelonLoader.NativeUtils
{
    internal sealed class NativeHook<T>
    {
        internal void Attach() => throw new NotSupportedException();
        internal nint TrampolineHandle => 0;
        internal nint Target => 0;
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
            public readonly List<string> Results = new();
            public void Msg(string text) => Results.Add(text);
        }
    }
}
