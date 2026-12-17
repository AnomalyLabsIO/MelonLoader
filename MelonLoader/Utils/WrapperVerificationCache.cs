#if NET6_0_OR_GREATER
using MelonLoader.InternalUtils;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace MelonLoader.Utils;

// Only successful checks of the exact bytes are reusable, and only during this startup.
internal sealed class WrapperVerificationCache
{
    private static volatile WrapperVerificationCache active;
    private readonly ConcurrentDictionary<string, byte[]> verified = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<(string path, byte[] bytes, byte[] hash)> pending = new();
    private int hits;

    internal void Add(string path, byte[] bytes, byte[] hash) => pending.Enqueue((path, bytes, hash));

    // Start only on a verified generation. Assembly loads and callbacks stay on the Unity thread.
    internal Task Start()
    {
        active = this;
        return Task.Run(Prepare);
    }

    private void Prepare()
    {
        while (active == this && pending.TryDequeue(out var file))
        {
            try
            {
                if (AssemblyVerifier.VerifyByteArray(file.bytes).Item1)
                    verified[file.path] = file.hash;
            }
            catch (Exception)
            {
                // A malformed file must still go through normal verification when loaded.
            }
        }
        pending.Clear();
    }

    internal static bool TryUse(string path)
    {
        var cache = active;
        if (cache == null || !cache.verified.TryRemove(path, out var digest))
            return false;

        try
        {
            using var stream = File.OpenRead(path);
            using var sha = SHA256.Create();
            if (!sha.ComputeBuffered(stream).AsSpan().SequenceEqual(digest))
                return false;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        Interlocked.Increment(ref cache.hits);
        return true;
    }

    internal static void Stop()
    {
        var cache = active;
        active = null;
        if (cache != null)
            MelonDebug.Msg($"Reused {cache.hits} verified wrappers during startup.");
    }
}
#endif
