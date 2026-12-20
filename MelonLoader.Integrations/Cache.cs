#nullable enable
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using Microsoft.CodeAnalysis.CSharp;

namespace MelonLoader.Build;

public sealed partial class PackIntegrations
{
    private record FileHash(string File, string Hash);
    private record State(string[] Sources, string[] References, IntegrationModule[] Modules, FileHash[] Outputs);
    private record Cache(string Key, State Result);

    private static string HashFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static string Hash(object data) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(data)));

    private bool PackIncremental()
    {
        Directory.CreateDirectory(OutputDir);
        var inputs = Hash(new
        {
            Task = GetType().Assembly.ManifestModule.ModuleVersionId,
            Compiler = typeof(CSharpCompilation).Assembly.ManifestModule.ModuleVersionId,
            Owner, Packaging, Defines, Language, Nullable, Optimize, AllowUnsafe, CheckOverflow,
            Key = KeyFile.Length == 0 ? null : HashFile(KeyFile),
            Sources = Sources.Select(s => new FileHash(PathOf(s), HashFile(PathOf(s)))),
            References = References.Select(r => new
            {
                Path = PathOf(r), Hash = HashFile(PathOf(r)), Aliases = r.GetMetadata("Aliases"), Copy = r.GetMetadata("CopyLocal")
            }),
            CopyLocal = CopyLocal.Select(PathOf)
        });
        // Cover the filtered input lists as well as the generated files. Dropping even
        // one source from a restored exclusion list could put it back in the owner.
        string Key(State state) => Hash(new { inputs, state });
        Cache? cache = null;
        if (File.Exists(Stamp))
        {
            try { cache = JsonSerializer.Deserialize<Cache>(File.ReadAllBytes(Stamp)); }
            catch (JsonException) { /* A partial write is a cache miss. */ }
        }
        if (cache?.Result is { } saved && cache.Key == Key(saved) && saved.Outputs.All(Valid))
        {
            SeparateSources = Sources.Where(s => saved.Sources.Contains(PathOf(s))).ToArray();
            OptionalReferences = References.Where(r => saved.References.Contains(PathOf(r))).ToArray();
            Payloads = saved.Outputs.Select(o => Payload(o.File)).ToArray();
            Log.LogMessage(MessageImportance.Normal, "Reuse integration outputs for {0}", Owner);
        }
        else
        {
            if (!Pack(out var modules)) return false;
            var state = new State(SeparateSources.Select(PathOf).ToArray(), OptionalReferences.Select(PathOf).ToArray(),
                modules, Payloads.Select(p => new FileHash(p.GetMetadata("LogicalName"), HashFile(PathOf(p)))).ToArray());
            cache = new Cache(Key(state), state);
            // This stamp also invalidates CoreCompile when the last integration disappears.
            Save("build-cache.json", JsonSerializer.SerializeToUtf8Bytes(cache));
        }
        Targets = cache.Result.Modules.Select(m =>
        {
            var item = new TaskItem(m.Target);
            item.SetMetadata("Entry", m.Entry);
            item.SetMetadata("ApiAssembly", m.ApiAssembly ?? m.Target);
            return (ITaskItem)item;
        }).ToArray();
        return true;

        bool Valid(FileHash entry)
        {
            if (string.IsNullOrEmpty(entry.File) || Path.GetFileName(entry.File) != entry.File) return false;
            string path = Path.Combine(OutputDir, entry.File);
            return File.Exists(path) && HashFile(path) == entry.Hash;
        }
    }

    private ITaskItem Save(string name, byte[] data)
    {
        string path = Path.Combine(OutputDir, name);
        if (!File.Exists(path) || !File.ReadAllBytes(path).AsSpan().SequenceEqual(data))
            File.WriteAllBytes(path, data);
        return Payload(name);
    }

    private ITaskItem Payload(string name)
    {
        var item = new TaskItem(Path.Combine(OutputDir, name));
        item.SetMetadata("LogicalName", name);
        item.SetMetadata("WithCulture", "false");
        return item;
    }
}
