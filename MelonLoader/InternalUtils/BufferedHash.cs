#if NET6_0_OR_GREATER
using System;
using System.Buffers;
using System.IO;
using System.Security.Cryptography;

namespace MelonLoader.InternalUtils;

internal static class BufferedHash
{
    // HashAlgorithm.ComputeHash(Stream) reads just 4 KiB per call on .NET 6.
    internal static byte[] ComputeBuffered(this HashAlgorithm algorithm, Stream stream)
    {
        byte[] buffer = ArrayPool<byte>.Shared.Rent(128 * 1024);
        try
        {
            int count;
            while ((count = stream.Read(buffer, 0, buffer.Length)) != 0)
                algorithm.TransformBlock(buffer, 0, count, null, 0);
            algorithm.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            return algorithm.Hash;
        }
        finally
        {
            algorithm.Initialize();
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
#endif
