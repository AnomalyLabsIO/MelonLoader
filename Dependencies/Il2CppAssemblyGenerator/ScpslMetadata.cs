using System;
using System.Buffers.Binary;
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
    private readonly byte[] _bytes;
    private readonly string _unityVersion;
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
        _bytes = File.ReadAllBytes(path);
        if (_bytes.Length < 8 || BinaryPrimitives.ReadUInt32LittleEndian(_bytes) != 0xFAB11BAF)
            throw new InvalidDataException($"Invalid IL2CPP metadata header in {path}.");

        _unityVersion = unityVersion;
        Identity = $"{version}:{unityVersion}:{Convert.ToHexString(SHA256.HashData(_bytes))}";
        BinaryPrimitives.WriteInt32LittleEndian(_bytes.AsSpan(4), version);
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
            File.WriteAllBytes(path, _bytes);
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
