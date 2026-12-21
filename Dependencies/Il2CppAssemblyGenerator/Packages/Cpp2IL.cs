using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using MelonLoader.Utils;
using Semver;

namespace MelonLoader.Il2CppAssemblyGenerator.Packages
{
    internal class Cpp2IL : Models.ExecutablePackage
    {
        internal static SemVersion NetCoreMinVersion = SemVersion.Parse("2022.1.0-pre-release.18");
        internal SemVersion VersionSem;

        internal static string _latestVersion = "2022.1.0-pre-release.21";

        // Newest IL2CPP metadata version that the _latestVersion release can read.
        private const int LatestReleaseMaxMetadataVersion = 106;

        private static string _nightlyVersion = "2022.1.0-pre-release.22";
        // Cpp2IL "development" CI run e57e5d5 (2026-11-28): reads metadata up to v108 (Unity 6000.6).
        private static string _nightlyRunId = "46156842681";

        private static string ReleaseName =>
            MelonUtils.IsWindows ? "Windows" : MelonUtils.IsUnix ? "Linux" : "OSX";
		
        internal Cpp2IL(int? parserVersion)
        {
            bool IsUsingNightly = false;
            Version = LoaderConfig.Current.UnityEngine.ForceIl2CppDumperVersion;
#if !DEBUG
            if (string.IsNullOrEmpty(Version) || Version.Equals("0.0.0.0"))
                Version = RemoteAPI.GetRemoteOrCachedValue(
                    RemoteAPI.Info.ForceDumperVersion,
                    Config.Values.DumperVersion);
#endif
            if (string.IsNullOrEmpty(Version) || Version.Equals("0.0.0.0"))
            {
                if (!ShouldUseNightly(parserVersion))
                    Version = _latestVersion;
                else
                {
                    Version = _nightlyVersion;
                    IsUsingNightly = true;
                }
            }

            VersionSem = SemVersion.Parse(Version);

            Name = nameof(Cpp2IL);
            
            var filename = Name;
            if (MelonUtils.IsWindows)
                filename += ".exe";

            var baseFolder = Path.Combine(Core.BasePath, Name);
            Directory.CreateDirectory(baseFolder);
            
            if (IsUsingNightly)
            {
                Destination = baseFolder;
                
                ExeFilePath = Path.Combine(Destination, Name);
                if (MelonUtils.IsWindows)
                    ExeFilePath += ".exe";
                
                FilePath = Path.Combine(Core.BasePath, $"{Name}_{Version}.zip");
            }
            else
            {
                FilePath =
                    ExeFilePath =
                        Destination =
                            Path.Combine(baseFolder, filename);
            }

            OutputFolder = Path.Combine(baseFolder, "cpp2il_out");

            if (IsUsingNightly)
            {
                string downloadPackage = "Cpp2IL-net9-";
                if (MelonUtils.IsWindows)
                    downloadPackage += "win-";
                else if (MelonUtils.IsMac)
                    downloadPackage += "osx-";
                else
                    downloadPackage += "linux-";
#if ARM64
                downloadPackage += "arm64";
#else
                downloadPackage += "x64";
#endif
                downloadPackage += ".zip";
                URL =
                    $"https://nightly.link/SamboyCoding/{Name}/actions/runs/{_nightlyRunId}/{downloadPackage}";
            }
            else
            {
                URL =
                    $"https://github.com/SamboyCoding/{Name}/releases/download/{Version}/{Name}-{Version}-{ReleaseName}";
                if (MelonUtils.IsWindows)
                    URL += ".exe";
            }
        }

        // Unity 6000.5+ ships IL2CPP metadata newer than the pinned Cpp2IL release understands
        // ("Unsupported metadata version found! We support 23-106, got 108"). Such games need the nightly build.
        private static bool ShouldUseNightly(int? parserVersion)
        {
#if ARM64
            return true;
#else
            // SCP:SL passes a parser copy whose header can differ from the installed file.
            int version = parserVersion ?? ReadMetadataVersion();
            if (version <= LatestReleaseMaxMetadataVersion)
                return false;

            Core.Logger.Msg($"Il2Cpp metadata v{version} is newer than Cpp2IL {_latestVersion} supports (v{LatestReleaseMaxMetadataVersion}), using Cpp2IL nightly {_nightlyVersion} (run {_nightlyRunId})");
            return true;
#endif
        }

        private static int ReadMetadataVersion()
        {
            try
            {
                string metadataPath = Path.Combine(MelonEnvironment.Il2CppDataDirectory, "Metadata", "global-metadata.dat");
                if (!File.Exists(metadataPath))
                    return 0;

                using var stream = File.OpenRead(metadataPath);
                using var reader = new BinaryReader(stream);
                if (stream.Length < 8 || reader.ReadUInt32() != 0xFAB11BAF)
                    return 0; // Unknown or encrypted header: keep the default.
                return reader.ReadInt32();
            }
            catch
            {
                return 0;
            }
        }

        internal override bool ShouldSetup()
        {
            if (!File.Exists(ExeFilePath))
                return true;

            return string.IsNullOrEmpty(Config.Values.DumperVersion)
                || !Config.Values.DumperVersion.Equals(Version);
        }

        internal override void Save()
            => Save(ref Config.Values.DumperVersion);

        internal override bool IsValid(string path)
        {
            if (FilePath != Destination)
                return FileHandler.ValidFile(Path.Combine(path, Path.GetFileName(ExeFilePath)));
            // SHA-256 published on the Cpp2IL Windows x64 release asset.
            return FileHandler.ValidFile(path, Core.IsScpsl && Version == "2022.1.0-pre-release.21"
                ? "663FB432433B4371FD1EE0EBC321A8FFF2A9AAC5AC4230C843F9E03DDEE4E04C" : null);
        }

#if OSX
        internal override bool OnProcess()
        {
            bool processed = base.OnProcess();
            if (!processed)
                return false;

            var process = Process.Start("chmod", $"+x \"{ExeFilePath}\"");
            process?.WaitForExit();
            if (process?.ExitCode != 0)
            {
                Core.Logger.Error($"Failed to set the needed permissions on Cpp2IL, please run the following command " +
                                  $"and try again: chmod +x {FilePath}");
                return false;
            }
            return true;
        }
#endif

        internal override bool Execute()
            => ExecuteWithInput([
                "--game-path",
#if OSX
                "\"" + MelonUtils.GetPathAncestor(Core.GameAssemblyPath, 3) + "\"",
#else
                "\"" + Path.GetDirectoryName(Core.GameAssemblyPath) + "\"",
#endif

                "--exe-name",
                "\"" + Process.GetCurrentProcess().ProcessName + "\""
            ]);

        internal bool ExecuteWithInput(string[] input)
            => Execute([
                MelonDebug.IsEnabled() ? "--verbose" : string.Empty,
                .. input,
                "--output-as",
                "dummydll",

                "--use-processor",
                "attributeanalyzer",
                "attributeinjector",
                LoaderConfig.Current.UnityEngine.EnableCpp2ILCallAnalyzer ? "callanalyzer" : string.Empty,
                LoaderConfig.Current.UnityEngine.EnableCpp2ILNativeMethodDetector ? "nativemethoddetector" : string.Empty,
                //"deobfmap",
                //"stablenamer",

            ], false, new Dictionary<string, string>() {
                {"NO_COLOR", "1"},
            });
    }
}
