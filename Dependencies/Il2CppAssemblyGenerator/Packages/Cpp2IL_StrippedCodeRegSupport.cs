using MelonLoader.Il2CppAssemblyGenerator.Packages.Models;
using Semver;
using System.IO;

namespace MelonLoader.Il2CppAssemblyGenerator.Packages
{
    internal class Cpp2IL_StrippedCodeRegSupport : PackageBase
    {
        private static SemVersion MinVersion = SemVersion.Parse("2022.1.0-pre-release.19");
        private string _pluginsFolder;
        private SemVersion VersionSem;

        internal Cpp2IL_StrippedCodeRegSupport(ExecutablePackage cpp2IL)
        {
            Name = $"{cpp2IL.Name}.Plugin.StrippedCodeRegSupport";
            Version = Cpp2IL._latestVersion;
            VersionSem = SemVersion.Parse(Version);

            string folderpath = Path.Combine(Core.BasePath, cpp2IL.Name);
            string fileName = $"{Name}.dll";
            _pluginsFolder = Path.Combine(folderpath, "Plugins");

            FilePath =
                Destination =
                Path.Combine(_pluginsFolder, fileName);

            URL = $"https://github.com/SamboyCoding/{cpp2IL.Name}/releases/download/{Version}/{fileName}";
        }

        internal override bool ShouldSetup()
        {
            if (!File.Exists(Destination))
                return true;

            if (VersionSem < MinVersion)
                return false;

            return string.IsNullOrEmpty(Config.Values.DumperSCRSVersion)
                || !Config.Values.DumperSCRSVersion.Equals(Version);
        }

        internal override bool Setup()
        {
            if (VersionSem < Cpp2IL.NetCoreMinVersion)
                return true;

            if (!Directory.Exists(_pluginsFolder))
                Directory.CreateDirectory(_pluginsFolder);

            return base.Setup();
        }

        internal override void Save()
            => Save(ref Config.Values.DumperSCRSVersion);

        internal override bool IsValid(string path)
            => FileHandler.ValidFile(path, Core.EarlyGeneration && Version == "2022.1.0-pre-release.21"
                ? "2CC4F8C66541F18B4DAED5410149EE7859C3190454D30BDA5CCD0895D2989EE6" : null);
    }
}
