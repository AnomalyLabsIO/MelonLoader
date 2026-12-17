using MelonLoader.Il2CppAssemblyGenerator;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;

internal static class CacheTests
{
    internal static void Run(string root, Action<bool, string> check)
    {
        string active = Path.Combine(root, "active");
        string staged = Path.Combine(root, "stage");
        string previous = Path.Combine(root, "PreviousGeneration");
        string pending = previous + ".pending";
        string manifest = Path.Combine(active, GenerationCache.Manifest);
        string wrapper = Path.Combine(active, "Fake.dll");
        string note = Path.Combine(active, "user", "note.txt");
        var inputs = new GenerationInputs(1, "game", null, "unity", "cpp", "plugin", "interop", null, null, false, false, false);
        var cache = new GenerationCache(active, staged);

        void Stage()
        {
            Directory.CreateDirectory(staged);
            File.Copy(typeof(CacheTests).Assembly.Location, Path.Combine(staged, "Fake.dll"), true);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(note)!);
        File.WriteAllText(note, "preserve");
        File.WriteAllText(Path.Combine(active, "old.dll"), "legacy");
        check(!cache.IsCurrent(inputs), "old cache migrates once");
        Stage();
        var files = cache.Publish(inputs, ["old.dll"]);
        check(files.SequenceEqual(["Fake.dll"]) && cache.IsCurrent(inputs), "complete generation published");
        var settings = inputs with { GameAssembly = null };
        check(cache.Check(settings, () => "game", false, out var resolved) && resolved == inputs, "concurrent verification matches current manifest");
        check(!cache.Check(settings, () => "other", false, out resolved) && resolved.GameAssembly == "other", "changed game invalidates verified outputs");
        check(!cache.Check(settings, () => "game", true, out resolved) && resolved == inputs, "forced generation still computes game hash");
        check(!cache.Check(settings with { Interop = "other" }, () => "game", false, out resolved) &&
            resolved.Interop == "other" && resolved.GameAssembly == "game", "new settings invalidate cached output");

        var block = Path.Combine(root, "large.db");
        var data = new byte[3 * 128 * 1024 + 17];
        new Random(12).NextBytes(data);
        File.WriteAllBytes(block, data);
        var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes("Fake.dll").Concat(SHA256.HashData(File.ReadAllBytes(wrapper)))
            .Concat(Encoding.UTF8.GetBytes("large.db")).Concat(SHA256.HashData(data)).ToArray());
        check(FileHandler.HashFiles([block, wrapper]) == Convert.ToHexString(expectedHash), "buffered multi-file hash retains legacy bytes and ordinal order");
        check(File.ReadAllText(note) == "preserve" && !File.Exists(Path.Combine(active, "old.dll")), "unrelated files preserved, obsolete output retired");
        check(!cache.IsCurrent(inputs with { Interop = "new" }) && !cache.IsCurrent(inputs with { Cpp2IL = "new" })
            && !cache.IsCurrent(inputs with { CallAnalyzer = true }) && !cache.IsCurrent(inputs with { GameAssembly = "new" })
            && !cache.IsCurrent(inputs with { Metadata = "new" }), "generator, switches, game and metadata invalidate cache");

        var good = File.ReadAllBytes(wrapper);
        File.Delete(wrapper);
        check(!cache.IsCurrent(inputs), "missing DLL invalidates generation");
        File.WriteAllBytes(wrapper, new byte[good.Length]);
        check(!cache.IsCurrent(inputs), "same-length corruption detected");
        check(!cache.Check(settings, () => "game", false, out _), "concurrent verification rejects same-length corruption");
        File.WriteAllBytes(wrapper, good);
        var saved = File.ReadAllText(manifest);
        File.WriteAllText(manifest, "{");
        check(!cache.IsCurrent(inputs), "torn manifest rejected");
        File.WriteAllText(manifest, saved);

        Stage();
        try { cache.Publish(inputs with { Xrefs = true }, files); throw new Exception("Expected incomplete database failure"); }
        catch (InvalidDataException) { check(cache.IsCurrent(inputs), "missing xref files leave previous generation intact"); }
        File.WriteAllText(Path.Combine(staged, "Fake.dll"), "broken");
        try { cache.Publish(inputs, files); throw new Exception("Expected invalid assembly failure"); }
        catch (BadImageFormatException) { check(cache.IsCurrent(inputs), "invalid managed output rejected before swap"); }
        Stage();
        using (File.Open(note, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            try { cache.Publish(inputs, files); throw new Exception("Expected sharing failure"); }
            catch (IOException) { check(cache.IsCurrent(inputs), "sharing failure preserves installed assemblies"); }
        }
        try { FileHandler.SwapDirectory(Path.Combine(root, "absent"), active, previous); throw new Exception("Expected failed swap"); }
        catch (IOException) { check(cache.IsCurrent(inputs) && !Directory.Exists(previous), "failed second rename rolls back immediately"); }

        string digest = JsonDocument.Parse(saved).RootElement.GetProperty("Digest").GetString()!;
        File.WriteAllText(pending, digest);
        Directory.Move(active, previous);
        cache.Recover();
        check(cache.IsCurrent(inputs) && File.Exists(note), "interrupted first rename recovered");
        Directory.CreateDirectory(previous);
        File.WriteAllText(pending, "wrong");
        try { cache.Recover(); throw new Exception("Expected mismatched pending transaction"); }
        catch (IOException) { check(Directory.Exists(previous) && File.Exists(note), "unverified backup preserved"); }
        File.WriteAllText(pending, digest);
        cache.Recover();
        check(cache.IsCurrent(inputs) && !Directory.Exists(previous) && !File.Exists(pending), "interrupted commit completed");
    }
}
