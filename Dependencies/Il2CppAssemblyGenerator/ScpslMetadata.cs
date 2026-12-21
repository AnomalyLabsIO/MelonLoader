using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace MelonLoader.Il2CppAssemblyGenerator;

// Cpp2IL needs the parser version selected during game preparation. Unity keeps
// using the original metadata, including its original version field.
internal sealed class ScpslMetadata
{
    private readonly string _path;
    private readonly byte[] _hash;
    private readonly string _unityVersion;
    internal int ParserVersion { get; }
    internal string Identity { get; }

    internal static ScpslMetadata Read(string executableName, string dataDirectory, string unityVersion)
    {
#if WINDOWS && X64
        if (string.Equals(executableName, "SCPSL", StringComparison.OrdinalIgnoreCase)
            && Environment.GetEnvironmentVariable("SCPSL_METADATA_VERSION") is string value)
        {
            if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int version) || version <= 0)
                throw new InvalidDataException("SCPSL_METADATA_VERSION must be a positive decimal integer.");

            return new ScpslMetadata(Path.Combine(dataDirectory, "Metadata", "global-metadata.dat"), version, unityVersion);
        }
#endif
        return null;
    }

    private ScpslMetadata(string path, int version, string unityVersion)
    {
        using var source = File.OpenRead(path);
        using var header = new BinaryReader(source);
        if (source.Length < 8 || header.ReadUInt32() != 0xFAB11BAF)
            throw new InvalidDataException($"Invalid IL2CPP metadata header in {path}.");

        source.Position = 0;
        using var sha = SHA256.Create();
        _path = path;
        _hash = sha.ComputeHash(source);
        ParserVersion = version;
        _unityVersion = unityVersion;
        Identity = $"{version}:{unityVersion}:{Convert.ToHexString(_hash)}";
    }

    internal bool IsCurrent(string identity, List<string> files, string directory)
        => identity == Identity
            && files.Exists(file => file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            && files.All(file => File.Exists(Path.Combine(directory, file)));

    internal bool RunCpp2IL(string binaryPath, Func<string[], bool> execute)
    {
        string path = Path.GetTempFileName();
        try
        {
            // Only a cache miss needs a parser copy. Refuse a mid-launch game update.
            using (var source = File.OpenRead(_path))
            using (var copy = File.Create(path))
            {
                source.CopyTo(copy);
                copy.Position = 0;
                using var sha = SHA256.Create();
                if (!sha.ComputeHash(copy).SequenceEqual(_hash))
                    throw new IOException($"Metadata changed during generation: {_path}");
                copy.Position = 4;
                using var header = new BinaryWriter(copy);
                header.Write(ParserVersion);
            }
            return execute([
                "--force-binary-path", $"\"{binaryPath}\"",
                "--force-metadata-path", $"\"{path}\"",
                "--force-unity-version", _unityVersion
            ]);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
