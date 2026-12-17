using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MelonLoader.InternalUtils;

namespace MelonLoader.Il2CppAssemblyGenerator;

internal static class FileHandler
{
    internal static bool ValidFile(string path, string sha256 = null)
    {
        if (!File.Exists(path) || new FileInfo(path).Length == 0)
            return false;
        if (sha256 == null)
            return true;

        using var stream = File.OpenRead(path);
        using var hash = SHA256.Create();
        return Convert.ToHexString(hash.ComputeHash(stream)).Equals(sha256, StringComparison.OrdinalIgnoreCase);
    }

    // Include filenames as well as contents, independent of archive order and timestamps.
    internal static string LibraryHash(string directory) => HashFiles(Directory.GetFiles(directory, "*.dll"));

    internal static string HashFiles(IEnumerable<string> files, Action<string, byte[], byte[]> retain = null)
    {
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var sha = SHA256.Create();
        long remaining = 64 * 1024 * 1024;
        foreach (var file in files.OrderBy(f => Path.GetFileName(f), StringComparer.Ordinal))
        {
            digest.AppendData(Encoding.UTF8.GetBytes(Path.GetFileName(file)));
            // Reuse the bytes we already have to read for large generated assemblies.
            long length = retain != null && file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                ? new FileInfo(file).Length : 0;
            if (length >= 128 * 1024 && length <= remaining)
            {
                var bytes = File.ReadAllBytes(file);
                remaining -= bytes.Length;
                var hash = sha.ComputeHash(bytes);
                digest.AppendData(hash);
                retain(file, bytes, hash);
            }
            else
            {
                using var stream = File.OpenRead(file);
                digest.AppendData(sha.ComputeBuffered(stream));
            }
        }
        return Convert.ToHexString(digest.GetHashAndReset());
    }

    internal static void Install(string url, string file, string destination, bool offline, Func<string, bool> validate)
    {
        bool archive = file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
        if (offline || (archive && File.Exists(file)))
        {
            try
            {
                if (archive)
                    Extract(file, destination, validate);
                else if (!validate(file))
                    throw new InvalidDataException($"Missing or invalid offline package: {file}");
                return;
            }
            catch (InvalidDataException ex) when (!offline)
            {
                Core.Logger.Warning($"Ignoring invalid local archive {file}: {ex.Message}");
            }
        }

        string temporary = file + "." + Guid.NewGuid().ToString("N") + ".part";
        try
        {
            Core.Logger.Msg($"Downloading {url}");
            Core.webClient.DownloadFile(url, temporary);
            if (archive)
                Extract(temporary, destination, validate);
            else
            {
                if (!validate(temporary))
                    throw new InvalidDataException($"Invalid package from {url}");
                File.Move(temporary, destination, true);
            }
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static void Extract(string archive, string destination, Func<string, bool> validate)
    {
        string staging = destination + "." + Guid.NewGuid().ToString("N");
        string previous = staging + ".previous";
        try
        {
            ZipFile.ExtractToDirectory(archive, staging);
            if (!validate(staging))
                throw new InvalidDataException($"Incomplete or invalid package: {archive}");

            SwapDirectory(staging, destination, previous);
            if (Directory.Exists(previous))
                Directory.Delete(previous, true);
        }
        finally
        {
            if (Directory.Exists(staging))
                Directory.Delete(staging, true);
        }
    }

    internal static void SwapDirectory(string staged, string active, string previous)
    {
        bool replacing = Directory.Exists(active);
        if (replacing)
            Directory.Move(active, previous);
        try
        {
            Directory.Move(staged, active);
        }
        catch
        {
            if (replacing)
                Directory.Move(previous, active);
            throw;
        }
    }
}
