using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using MelonLoader.Fixes.MonoMod;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using Mono.Cecil;

namespace MelonLoader.Build;

// Build-time fix for MonoMod.RuntimeDetour 22.7.31.1 (net5.0 asset). Never edit the NuGet cache.
public sealed class GuardRuntimeDetourReads : Task
{
    private const string StockHash = "1B3D55F53CB9F9F2550DAED4DFD300B247D71698A0ACE82BC7B9FF38D563594F";

    [Required] public string Source { get; set; } = null!;
    [Required] public string Destination { get; set; } = null!;

    public override bool Execute()
    {
        byte[] original = File.ReadAllBytes(Source);
        using var sha = SHA256.Create();
        if (BitConverter.ToString(sha.ComputeHash(original)).Replace("-", "") != StockHash)
        {
            Log.LogError("Unexpected MonoMod.RuntimeDetour binary. Review its x64 GetFunctionPointer before updating the guard.");
            return false;
        }

        using var module = ModuleDefinition.ReadModule(new MemoryStream(original));
        GetFunctionPointerFix.Install(module);

        using var output = new MemoryStream();
        module.Write(output, new WriterParameters { DeterministicMvid = true, Timestamp = 0 });
        byte[] bytes = output.ToArray();
        Directory.CreateDirectory(Path.GetDirectoryName(Destination)!);
        if (!File.Exists(Destination) || !File.ReadAllBytes(Destination).SequenceEqual(bytes))
            File.WriteAllBytes(Destination, bytes);
        return true;
    }
}
