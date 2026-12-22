using System.IO;

namespace MelonLoader.Il2CppAssemblyGenerator.Packages
{
    internal class UnityDependencies : Models.PackageBase
    {
        internal UnityDependencies()
        {
            Name = nameof(UnityDependencies);
            Version = InternalUtils.UnityInformationHandler.EngineVersion.ToStringWithoutType();
            URL = $"https://github.com/LavaGang/MelonLoader.UnityDependencies/releases/download/{Version}/Managed.zip";
            Destination = Path.Combine(Core.BasePath, Name);
            FilePath = Path.Combine(Core.BasePath, $"{Name}_{Version}.zip");
        }

        internal override bool ShouldSetup()
            => string.IsNullOrEmpty(Config.Values.UnityVersion)
            || !Config.Values.UnityVersion.Equals(Version);

        internal override void Save()
            => Save(ref Config.Values.UnityVersion);

        internal override bool IsValid(string path)
        {
            if (!FileHandler.ValidFile(Path.Combine(path, "UnityEngine.dll")))
                return false;
            // All 78 managed DLLs in MelonLoader.UnityDependencies/6000.4.11/Managed.zip.
            return !Core.EarlyGeneration || Version != "6000.4.11" ||
                FileHandler.LibraryHash(path) == "A5651C995E966A152A8C70DCF3A3DAA7D099829CB29D86B18F1832C29895B14A";
        }
    }
}
