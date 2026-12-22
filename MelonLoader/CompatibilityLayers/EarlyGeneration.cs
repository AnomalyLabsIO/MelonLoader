#if NET6_0_OR_GREATER && WINDOWS && X64
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using Mono.Cecil;

namespace MelonLoader;

internal static class EarlyGeneration
{
    // Neither a player variable inherited by another process nor a layer alone opts in.
    // Inspect the declaration without loading the layer or any stale interop assemblies.
    internal static int? ReadParserVersion(string executableName, IEnumerable<string> layers)
    {
        string key = executableName + "_METADATA_VERSION";
        string value = Environment.GetEnvironmentVariable(key);
        if (value == null)
            return null;

        foreach (string path in layers)
        {
            using var assembly = AssemblyDefinition.ReadAssembly(path);
            foreach (var attribute in assembly.CustomAttributes)
            {
                if (attribute.AttributeType.FullName != typeof(AssemblyMetadataAttribute).FullName ||
                    attribute.ConstructorArguments.Count != 2 ||
                    attribute.ConstructorArguments[0].Value is not "MelonLoader.EarlyGeneration" ||
                    !string.Equals(attribute.ConstructorArguments[1].Value as string, key, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int version) || version <= 0)
                    throw new InvalidDataException($"{key} must be a positive decimal integer.");
                return version;
            }
        }
        return null;
    }
}
#endif
