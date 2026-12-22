using System.Reflection;
using System.Runtime.InteropServices;
using MelonLoader.Il2CppAssemblyGenerator;

internal static class InteropTests
{
    private delegate bool Prefix(nint address, long length, string pattern, string mask, long offset, ref nint result);

    internal static void VerifyWrappers(Assembly loader, string root, Action<bool, string> check)
    {
        var type = loader.GetType("MelonLoader.Utils.WrapperVerificationCache", true);
        var cache = Activator.CreateInstance(type);
        const BindingFlags instance = BindingFlags.NonPublic | BindingFlags.Instance;
        const BindingFlags shared = BindingFlags.NonPublic | BindingFlags.Static;
        var add = type.GetMethod("Add", instance).CreateDelegate<Action<string, byte[], byte[]>>(cache);
        var start = type.GetMethod("Start", instance).CreateDelegate<Func<Task>>(cache);
        var use = type.GetMethod("TryUse", shared).CreateDelegate<Func<string, bool>>();
        var stop = type.GetMethod("Stop", shared).CreateDelegate<Action>();

        var data = File.ReadAllBytes(typeof(InteropTests).Assembly.Location);
        Array.Resize(ref data, data.Length + 131072);
        var files = new[] { "valid.dll", "changed.dll", "stopped.dll", "skip.db", "broken.dll", "removed.dll" }
            .Select(name => Path.Combine(root, name)).ToArray();
        foreach (var file in files)
            File.WriteAllBytes(file, data);
        File.WriteAllBytes(files[4], new byte[data.Length]);
        check(FileHandler.HashFiles(files) == FileHandler.HashFiles(files, add), "prefetch preserves the generation digest");
        check(!use(files[0]), "pending results are not trusted before generation checks");
        try
        {
            start().GetAwaiter().GetResult();
            check(use(files[0]) && !use(files[0]), "only one use of verified assembly bytes");
            data[0] ^= 1;
            var modified = File.GetLastWriteTimeUtc(files[1]);
            File.WriteAllBytes(files[1], data);
            File.SetLastWriteTimeUtc(files[1], modified);
            check(!use(files[1]), "same-size replacement with original timestamp misses verification cache");
            check(!use(files[3]), "databases stay outside assembly cache");
            check(!use(files[4]), "malformed wrapper never supplies a cached verification");
            File.Delete(files[5]);
            check(!use(files[5]), "missing wrapper falls back to the normal file verifier");
        }
        finally { stop(); }
        check(!use(files[2]), "unused entries expire at the end of startup");
    }

    internal static void Run(Assembly loader, Action<bool, string> check)
    {
        var runtime = Assembly.LoadFrom(Path.Combine(Path.GetDirectoryName(loader.Location)!, "Il2CppInterop.Runtime.dll"));
        var original = runtime.GetType("Il2CppInterop.Runtime.MemoryUtils", true)
            .GetMethod("FindSignatureInBlock", [typeof(nint), typeof(long), typeof(string), typeof(string), typeof(long)])
            .CreateDelegate<Func<nint, long, string, string, long, nint>>();
        var layerPath = Path.Combine(Path.GetDirectoryName(loader.Location)!, "..", "Dependencies",
            "CompatibilityLayers", "Northwood_SCPSL_Il2Cpp.dll");
        var layer = Assembly.LoadFrom(Path.GetFullPath(layerPath));
        var find = layer.GetType("MelonLoader.CompatibilityLayers.Il2CppInteropSignatureFix", true)
            .GetMethod("Find", BindingFlags.NonPublic | BindingFlags.Static).CreateDelegate<Prefix>();
        var random = new Random(12);
        const int prefix = 65536;
        var bytes = new byte[prefix + 257];
        var pinned = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            nint block = pinned.AddrOfPinnedObject();
            for (int i = 0; i < 2048; i++)
            {
                int size = random.Next(1, 33);
                int length = prefix + random.Next(258);
                var pattern = new string(Enumerable.Range(0, size).Select(_ => (char)random.Next(4)).ToArray());
                var mask = new string(Enumerable.Range(0, size).Select(_ => random.Next(3) == 0 ? '?' : 'x').ToArray());
                int offset = random.Next(-20, 21);
                for (int pass = 0; pass < 2; pass++)
                {
                    if (i % 16 == 0)
                        random.NextBytes(bytes);
                    else
                        random.NextBytes(bytes.AsSpan(prefix));
                    for (int j = prefix; j < length; j++)
                        bytes[j] &= 3;
                    if (pass == 0 && length - prefix >= size)
                        for (int j = 0; j < size; j++)
                            bytes[length - size + j] = (byte)pattern[j];
                    nint actual = 0;
                    if (!find(block, length, pattern, mask, offset, ref actual) &&
                        actual != original(block, length, pattern, mask, offset))
                        throw new Exception($"Interop search mismatch at sample {i}, pass {pass}");
                }
            }
            nint result = 0;
            check(!find(block, prefix, "a", "x", 0, ref result), "interop search handles ordinary fixed runs");
            check(find(block, prefix, "a", "?", 0, ref result) && find(block, prefix, "", "xx", 0, ref result)
                && find(block, 1, "a", "x", 0, ref result),
                "unusual patterns keep original interop behavior");
        }
        finally { pinned.Free(); }
        check(true, "interop first match agrees with installed dependency over 4096 changing regions");
    }
}
