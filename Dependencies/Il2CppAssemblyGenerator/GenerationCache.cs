using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using System.Threading.Tasks;

namespace MelonLoader.Il2CppAssemblyGenerator;

internal sealed record GenerationInputs(int Schema, string GameAssembly, string Metadata, string Unity, string Cpp2IL,
    string StrippedPlugin, string Interop, string Regex, string Map, bool CallAnalyzer, bool NativeMethods, bool Xrefs);

internal sealed class GenerationCache
{
    internal const string Manifest = ".generation.json";
    private sealed record Receipt(GenerationInputs Inputs, string[] Files, string Digest);
    private readonly string active;
    private readonly string previous;
    private readonly string staged;
    private string Pending => previous + ".pending";

    internal GenerationCache(string directory, string output)
    {
        active = directory;
        staged = output;
        previous = Path.Combine(Path.GetDirectoryName(output)!, "PreviousGeneration");
    }

    // The second directory rename commits the new files and their receipt together.
    // Until then the original set, including any unrelated files, is recoverable.
    internal void Recover()
    {
        if (!File.Exists(Pending))
            return;
        if (Directory.Exists(previous) && !Directory.Exists(active))
        {
            Directory.Move(previous, active);
            Core.Logger.Warning("Restored the previous interop directory after interrupted generation.");
        }
        else if (Directory.Exists(previous))
        {
            var receipt = ReadReceipt();
            if (receipt == null || receipt.Digest != File.ReadAllText(Pending) || !IsCurrent(receipt.Inputs))
                throw new IOException($"Cannot verify the new generation at {active}. Preserving backup at {previous}.");
            Directory.Delete(previous, true);
        }
        File.Delete(Pending);
    }

    private Receipt ReadReceipt()
    {
        string file = Path.Combine(active, Manifest);
        if (!File.Exists(file))
            return null;
        try
        {
            var receipt = JsonSerializer.Deserialize<Receipt>(File.ReadAllText(file));
            if (receipt?.Inputs != null && receipt.Files is { Length: > 0 } && receipt.Files.All(IsOutputName))
                return receipt;
        }
        catch (JsonException) { }
        Core.Logger.Warning($"Invalid generation manifest: {file}");
        return null;
    }

    private static bool IsOutputName(string name) => !string.IsNullOrEmpty(name) && name == Path.GetFileName(name) &&
        (name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".db", StringComparison.OrdinalIgnoreCase));

    internal bool IsCurrent(GenerationInputs inputs)
    {
        var receipt = ReadReceipt();
        return receipt != null && receipt.Inputs == inputs && VerifyFiles(receipt);
    }

    // Join both reads before returning to the generation lease holder, including on failure.
    internal bool Check(GenerationInputs settings, Func<string> hashGame, bool force, out GenerationInputs inputs,
        Action<string, byte[], byte[]> retain = null)
    {
        var receipt = force ? null : ReadReceipt();
        string hash = null;
        bool verified = false;
        if (receipt != null && (receipt.Inputs with { GameAssembly = null }) == settings)
            Parallel.Invoke(() => hash = hashGame(), () => verified = VerifyFiles(receipt, retain));
        else
            hash = hashGame();

        inputs = settings with { GameAssembly = hash };
        return verified && inputs == receipt.Inputs;
    }

    private bool VerifyFiles(Receipt receipt, Action<string, byte[], byte[]> retain = null)
    {
        string[] files = receipt.Files.Select(name => Path.Combine(active, name)).ToArray();
        return files.All(File.Exists) && FileHandler.HashFiles(files, retain) == receipt.Digest;
    }

    internal List<string> Publish(GenerationInputs inputs, List<string> legacyFiles)
    {
        string[] paths = Directory.GetFiles(staged);
        var files = paths.Select(p => Path.GetFileName(p)).ToList();
        if (files.Count == 0 || !files.All(IsOutputName) || !files.Any(f => f.EndsWith(".dll")) ||
            (inputs.Xrefs && (!files.Contains("MethodAddressToToken.db") || !files.Contains("MethodXrefScanCache.db"))) ||
            (inputs.Metadata != null && (!files.Contains("UnityEngine.CoreModule.dll") || !files.Contains("Il2Cppmscorlib.dll"))))
            throw new InvalidDataException($"Incomplete interop output in {staged}.");

        foreach (var path in paths)
            ValidateOutput(path);

        var owned = new HashSet<string>(ReadReceipt()?.Files ?? legacyFiles?.ToArray() ?? [], StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(active))
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                if (!assembly.IsDynamic && string.Equals(Path.GetDirectoryName(assembly.Location), active, StringComparison.OrdinalIgnoreCase))
                    throw new IOException($"Cannot replace already loaded wrapper '{assembly.Location}'. Restart before loading plugins.");

            foreach (var path in Directory.EnumerateFileSystemEntries(active))
            {
                string name = Path.GetFileName(path);
                if (name == Manifest || (IsOutputName(name) && owned.Contains(name) && File.Exists(path)))
                    continue;
                Preserve(path, Path.Combine(staged, name));
            }
        }

        var receipt = new Receipt(inputs, files.ToArray(), FileHandler.HashFiles(paths));
        using (var file = new FileStream(Path.Combine(staged, Manifest), FileMode.CreateNew, FileAccess.Write))
        {
            JsonSerializer.Serialize(file, receipt);
            file.Flush(true);
        }

        if (Directory.Exists(previous))
            throw new IOException($"Unclaimed interop backup at {previous}. Preserving both generations.");
        File.WriteAllText(Pending, receipt.Digest);
        FileHandler.SwapDirectory(staged, active, previous);
        try
        {
            if (Directory.Exists(previous))
                Directory.Delete(previous, true);
            File.Delete(Pending);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Core.Logger.Warning($"Committed interop files. Will retry cleanup of '{previous}' next launch: {ex.Message}");
        }
        return files;
    }

    private static void Preserve(string source, string destination)
    {
        if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0)
            throw new IOException($"Cannot migrate linked entry: {source}");
        if (!Directory.Exists(source))
        {
            File.Copy(source, destination);
            return;
        }
        Directory.CreateDirectory(destination);
        foreach (var path in Directory.EnumerateFileSystemEntries(source))
            Preserve(path, Path.Combine(destination, Path.GetFileName(path)));
    }

    private static void ValidateOutput(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length == 0)
            throw new InvalidDataException($"Empty generator output: {path}");
        if (!path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            return;

        // Inspect the metadata without loading anything into the game's AssemblyLoadContext.
        using var image = new PEReader(stream);
        var reader = image.GetMetadataReader();
        if (!reader.IsAssembly)
            throw new BadImageFormatException($"Expected a managed assembly: {path}");
        var names = new HashSet<(TypeDefinitionHandle, string, string)>();
        foreach (var handle in reader.TypeDefinitions)
        {
            var type = reader.GetTypeDefinition(handle);
            string name = reader.GetString(type.Name);
            if (!names.Add((type.GetDeclaringType(), reader.GetString(type.Namespace), name)))
                throw new BadImageFormatException($"Duplicate type '{name}' in {path}.");
        }
    }
}
