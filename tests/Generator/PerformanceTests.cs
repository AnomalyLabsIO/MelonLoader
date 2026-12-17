using System.Reflection;
using System.Security.Cryptography;
using Il2CppInterop.Runtime;
using MelonLoader.Il2CppAssemblyGenerator;
using MelonLoader.Support;

internal static class PerformanceTests
{
    internal static void Run(string root, Action<bool, string> check, string loader)
    {
        var component = new UnityEngine.Component();
        for (int i = 0; i < 1000; ++i)
            ComponentSiblingFix.SetAsLastSibling(component);
        check(IL2CPP.Resolutions == 1 && IL2CPP.Calls == 2000, "one sibling lookup, unchanged calls over 1000 frames");
        IL2CPP.Throw = true;
        ComponentSiblingFix.SetAsLastSibling(component);
        ComponentSiblingFix.SetAsLastSibling(component);
        check(IL2CPP.Resolutions == 1 && IL2CPP.Calls == 2001, "sibling invocation failure remains latched");

        string key = "SCPSL_METADATA_VERSION";
        var prior = Environment.GetEnvironmentVariable(key);
        try
        {
            Environment.SetEnvironmentVariable(key, "39");
            string metadata = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "Metadata")).FullName, "global-metadata.dat");
            byte[] bytes = [0xaf, 0x1b, 0xb1, 0xfa, 1, 2, 3, 4, 5, 6];
            File.WriteAllBytes(metadata, bytes);
            var input = ScpslMetadata.Read("SCPSL", root, "unity");
            check(input.Identity == "39:unity:" + Convert.ToHexString(SHA256.HashData(bytes)), "streaming metadata identity matches legacy bytes");
            bytes[^1]++;
            File.WriteAllBytes(metadata, bytes);
            try { input.RunCpp2IL("", _ => throw new Exception("Unexpected parser call")); throw new Exception("Expected changed input failure"); }
            catch (IOException ex) when (ex.Message.Contains("Metadata changed")) { check(true, "changed input rejected before parsing"); }
        }
        finally { Environment.SetEnvironmentVariable(key, prior); }

        if (loader == null)
            return;

        var utils = Assembly.LoadFrom(Path.GetFullPath(loader)).GetType("MelonLoader.MelonUtils", true);
        InteropTests.Run(utils.Assembly, check);
        InteropTests.VerifyWrappers(utils.Assembly, root, check);
        var sha256 = utils.GetMethod("ComputeSimpleSHA256Hash").CreateDelegate<Func<string, string>>();
        var sha512 = utils.GetMethod("ComputeSimpleSHA512Hash").CreateDelegate<Func<string, string>>();
        string file = Path.Combine(root, "hash");
        check(sha256(file) == null && sha512(file) == null, "missing file hash contract");
        foreach (int size in new[] { 0, 1024 * 1024 + 19 })
        {
            var data = new byte[size];
            new Random(12).NextBytes(data);
            File.WriteAllBytes(file, data);
            string expected256 = Convert.ToHexString(SHA256.HashData(data));
            string expected512 = Convert.ToHexString(SHA512.HashData(data));
            long before = GC.GetAllocatedBytesForCurrentThread();
            bool ok = sha256(file) == expected256 && sha512(file) == expected512;
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            check(ok, $"streaming SHA256 and SHA512 match {size} bytes");
            if (size > 0)
                check(allocated < size / 4, $"hashes allocate {allocated} bytes on caller");
            check(Enumerable.Range(0, 16).AsParallel().All(_ => sha256(file) == expected256 && sha512(file) == expected512),
                "concurrent hashes independent");
        }
    }
}

namespace UnityEngine
{
    internal class Component
    {
        public Component gameObject => this;
        public IntPtr transform => (IntPtr)1;
    }
}

namespace MelonLoader
{
    internal static class MelonLogger { internal static void Warning(string _) { } }
}

namespace Il2CppInterop.Runtime
{
    internal static class IL2CPP
    {
        internal static int Resolutions, Calls;
        internal static bool Throw;
        internal static T ResolveICall<T>(string name) where T : Delegate
        {
            ++Resolutions;
            return typeof(IL2CPP).GetMethod(nameof(SetAsLastSibling)).CreateDelegate<T>();
        }
        public static void SetAsLastSibling(IntPtr pointer)
        {
            ++Calls;
            if (Throw) throw new InvalidOperationException();
        }
        internal static IntPtr Il2CppObjectBaseToPtrNotNull(IntPtr pointer) => pointer;
    }
}
