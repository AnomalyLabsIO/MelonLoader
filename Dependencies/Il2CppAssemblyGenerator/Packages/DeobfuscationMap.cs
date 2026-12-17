using System;
using System.IO;
using MelonLoader.Lemons.Cryptography;

namespace MelonLoader.Il2CppAssemblyGenerator.Packages
{
    internal class DeobfuscationMap : Models.PackageBase
    {
        private static LemonSHA512 lemonSHA512 = new LemonSHA512();

        internal DeobfuscationMap()
        {
            Name = nameof(DeobfuscationMap);
            FilePath = Path.Combine(Core.BasePath, $"{Name}.csv.gz");
            Destination = FilePath;
            URL = RemoteAPI.Info.MappingURL;
            Version = RemoteAPI.Info.MappingFileSHA512;
        }

        internal override bool ShouldSetup() => false;

        internal override bool IsValid(string path)
        {
            if (!File.Exists(path))
                return false;
            using var input = File.OpenRead(path);
            return Convert.ToHexString(lemonSHA512.ComputeHash(input)).Equals(Version, StringComparison.OrdinalIgnoreCase);
        }
    }
}
