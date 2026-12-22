using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AssetsTools.NET;

namespace MelonLoader.CompatibilityLayers;

// Hold read-only handles from the start of verification until the preloader
// consumes the result. No engine or interop calls on the worker.
internal sealed class ConnectorIndex : IDisposable
{
    private readonly FileStream globals, resources, shared;
    private readonly Task validation;
    internal readonly string Key;

    internal ConnectorIndex(string directory, string key)
    {
        Key = key;
        try
        {
            globals = File.OpenRead(Path.Combine(directory, "globalgamemanagers"));
            resources = File.OpenRead(Path.Combine(directory, "resources.assets"));
            shared = File.OpenRead(Path.Combine(directory, "globalgamemanagers.assets"));
            validation = Task.Run(Validate);
        }
        catch { Dispose(); throw; }
    }

    internal void RequireSingle() => validation.GetAwaiter().GetResult();

    public void Dispose()
    {
        globals?.Dispose();
        resources?.Dispose();
        shared?.Dispose();
    }

    private void Validate()
    {
        var manager = Read(globals);
        var assets = Read(resources);
        var builtins = Read(shared);
        var index = manager.GetAssetsOfType(147).Single();
        var reader = manager.Reader;
        reader.Position = index.GetAbsoluteByteOffset(manager);
        long end = reader.Position + index.ByteSize;
        int count = reader.ReadInt32();
        if (count <= 0 || count > index.ByteSize / 16)
            throw new InvalidDataException("Invalid resource container.");

        AssetFileInfo settings = null;
        for (int i = 0; i < count; i++)
        {
            int length = reader.ReadInt32();
            if (length < 0 || length > 4096 || reader.Position + ((length + 3) & ~3) + 12 > end)
                throw new InvalidDataException("Unexpected resource path.");
            string path = reader.ReadStringLength(length);
            reader.Align();
            int file = reader.ReadInt32();
            long id = reader.ReadInt64();
            bool match = string.Equals(path, Key, StringComparison.OrdinalIgnoreCase);
            if (id == 0 && !match) continue;
            if (file < 1 || file > manager.Metadata.Externals.Count || id == 0)
                throw new InvalidDataException("Invalid resource pointer.");
            string external = manager.Metadata.Externals[file - 1].PathName;
            if (!match && external == "globalgamemanagers.assets" && builtins.GetAssetInfo(id).TypeId != 114)
                continue;
            if (external != "resources.assets") throw new InvalidDataException("Split resource container.");
            if (!match) continue;
            if (settings != null || (settings = assets.GetAssetInfo(id))?.TypeId != 114)
                throw new InvalidDataException("Ambiguous or invalid settings resource.");
        }

        if (settings == null || settings.ByteSize < 32 + Key.Length)
            throw new InvalidDataException("Missing connector settings.");
        var types = assets.Metadata.TypeTreeTypes;
        var target = types[settings.TypeIdOrIndex];
        if (target.TypeHash.IsZero() || target.ScriptIdHash.IsZero() ||
            target.ScriptTypeIndex >= assets.Metadata.ScriptTypes.Count ||
            types.Count(t => t.TypeId == 114 && (t.ScriptTypeIndex == target.ScriptTypeIndex ||
                t.ScriptIdHash.data.AsSpan().SequenceEqual(target.ScriptIdHash.data))) != 1 ||
            assets.AssetInfos.Count(a => a.TypeIdOrIndex == settings.TypeIdOrIndex) != 1)
            throw new InvalidDataException("No unique connector settings script and asset.");

        // The stripped player's MonoBehaviour header ends with the object name.
        assets.Reader.Position = settings.GetAbsoluteByteOffset(assets) + 28;
        if (assets.Reader.ReadInt32() != Key.Length ||
            !string.Equals(assets.Reader.ReadStringLength(Key.Length), Key, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Unexpected connector settings name.");
    }

    private static AssetsFile Read(Stream stream)
    {
        var file = new AssetsFile();
        file.Read(stream);
        if (file.Header.Version != 22 || file.Header.Endianness || file.Metadata.TypeTreeEnabled)
            throw new InvalidDataException("Unrecognized resource layout.");
        return file;
    }
}
