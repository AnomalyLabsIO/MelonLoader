#if WINDOWS && X64
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text;
using System.Text.Json;
using MelonLoader.Il2CppAssemblyGenerator.Packages;

namespace MelonLoader.Il2CppAssemblyGenerator;

internal static class InteropWorker
{
    private const string Mode = "--interop-worker";

    // Only the parent owns the cache, validation and promotion of staged files.
    internal static bool TryRun(InteropJob job)
    {
        string exe = Path.Combine(Core.BasePath, "Il2CppAssemblyGenerator.exe");
        if (!File.Exists(exe) || !File.Exists(Path.ChangeExtension(exe, ".runtimeconfig.json")))
        {
            Core.Logger.Warning("Interop worker is missing from the generator installation.");
            return false;
        }

        var start = new ProcessStartInfo(exe, Mode)
        {
            WorkingDirectory = Core.BasePath,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        using var process = new Process { StartInfo = start };
        process.OutputDataReceived += (_, e) => { if (e.Data != null) Core.Logger.Msg(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data != null) Core.Logger.Warning(e.Data); };
        string request = JsonSerializer.Serialize(job);
        try
        {
            process.Start();
        }
        catch (Exception ex) when (ex is Win32Exception or IOException)
        {
            Core.Logger.Warning($"Could not start interop worker '{exe}': {ex.Message}");
            return false;
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            using var input = process.StandardInput;
            input.Write(request);
        }
        catch (IOException ex)
        {
            Core.Logger.Warning($"Interop worker closed its input: {ex.Message}");
        }

        // The fallback may reuse staging only when the worker has fully exited.
        if (!process.WaitForExit(10 * 60 * 1000))
        {
            Core.Logger.Warning("Interop worker timed out.");
            process.Kill();
        }
        process.WaitForExit();
        if (process.ExitCode == 0)
            return true;
        Core.Logger.Warning($"Interop worker exited with code {process.ExitCode}.");
        return false;
    }

    private static int Main(string[] args)
    {
        if (args is not [Mode] || !Console.IsInputRedirected)
            return 2;

        // The apphost sits beside the module. Reuse MelonLoader's exact dependency
        // set without shipping another copy or loading plugins in the worker.
        string runtime = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "net6"));
        AssemblyLoadContext.Default.Resolving += (context, name) =>
        {
            string path = Path.Combine(runtime, name.Name + ".dll");
            return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
        };
        Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
        try
        {
            Run(Console.In.ReadToEnd());
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    // Resolve MelonLoader and Il2CppInterop only after the resolver is installed.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Run(string request)
    {
        var job = JsonSerializer.Deserialize<InteropJob>(request) ?? throw new InvalidDataException("Missing interop job.");
        MelonLoader.Core.InitializeGeneratorWorker();
        Console.WriteLine($"Interop worker PID {Environment.ProcessId}, server GC: {GCSettings.IsServerGC}.");
        Packages.Il2CppInterop.Generate(job, Console.WriteLine, Console.WriteLine);
    }
}
#endif
