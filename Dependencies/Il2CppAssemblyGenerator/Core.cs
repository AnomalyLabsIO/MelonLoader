using System.IO;
using System;
using System.Net.Http;
using MelonLoader.Il2CppAssemblyGenerator.Packages;
using MelonLoader.Il2CppAssemblyGenerator.Packages.Models;
using MelonLoader.Modules;
using MelonLoader.Utils;

namespace MelonLoader.Il2CppAssemblyGenerator
{
    internal class Core : MelonModule
    {
        internal static string BasePath = null;
        internal static string GameAssemblyPath = null;
        internal static string ManagedPath = null;

        internal static HttpClient webClient = null;

        internal static ExecutablePackage cpp2il = null;
        internal static Cpp2IL_StrippedCodeRegSupport cpp2il_scrs = null;

        internal static Packages.Il2CppInterop il2cppinterop = null;
        internal static UnityDependencies unitydependencies = null;
        internal static DeobfuscationMap deobfuscationMap = null;
        internal static DeobfuscationRegex deobfuscationRegex = null;

        internal static bool AssemblyGenerationNeeded = false;
        internal static bool EarlyGeneration => InternalUtils.Il2CppAssemblyGenerator.BeforePlugins;

        internal static MelonLogger.Instance Logger;

        public override void OnInitialize()
        {
            Logger = LoggerInstance;

            webClient = new();
            webClient.DefaultRequestHeaders.Add("User-Agent", $"{Properties.BuildInfo.Name} v{Properties.BuildInfo.Version}");

            AssemblyGenerationNeeded = LoaderConfig.Current.UnityEngine.ForceRegeneration;
            
            GameAssemblyPath = MelonEnvironment.Il2CppGameAssemblyPath;
            ManagedPath = MelonEnvironment.MelonManagedDirectory;
            BasePath = MelonEnvironment.Il2CppAssemblyGeneratorDirectory;
        }

        private static int Run()
        {
            try
            {
                using var lease = new FileStream(Path.Combine(BasePath, ".generation.lock"), FileMode.OpenOrCreate,
                    FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
                return Generate();
            }
            catch (Exception ex)
            {
                Logger.Error("Assembly generation failed", ex);
                return 1;
            }
        }

        private static int Generate()
        {
            il2cppinterop = new Packages.Il2CppInterop();
            var cache = new GenerationCache(MelonEnvironment.Il2CppAssembliesDirectory, il2cppinterop.OutputFolder);
            cache.Recover();
            Config.Initialize();

            var metadata = InternalUtils.Il2CppAssemblyGenerator.ParserMetadataVersion is int version
                ? new ParserMetadata(MelonEnvironment.Il2CppDataDirectory, version, InternalUtils.UnityInformationHandler.EngineVersion.ToString())
                : null;
            if (metadata != null
                ? !metadata.IsCurrent(Config.Values.ParserMetadataIdentity, Config.Values.OldFiles, MelonEnvironment.Il2CppAssembliesDirectory)
                : !string.IsNullOrEmpty(Config.Values.ParserMetadataIdentity))
                AssemblyGenerationNeeded = true;

            if (EarlyGeneration)
                Logger.Msg($"Generating before plugins with parser metadata v{metadata.ParserVersion}. Skipping RemoteAPI.");
            else if (!LoaderConfig.Current.UnityEngine.ForceOfflineGeneration)
                RemoteAPI.Contact();

            Cpp2IL cpp2IL_netcore = new Cpp2IL(metadata?.ParserVersion);
            if (metadata != null && cpp2IL_netcore.VersionSem < Cpp2IL.NetCoreMinVersion)
            {
                Logger.Error($"A parser metadata override requires Cpp2IL {Cpp2IL.NetCoreMinVersion} or newer.");
                return 1;
            }

            if (MelonUtils.IsWindows
                && (cpp2IL_netcore.VersionSem < Cpp2IL.NetCoreMinVersion))
                cpp2il = new Cpp2IL_NetFramework();
            else
                cpp2il = cpp2IL_netcore;
            cpp2il_scrs = new Cpp2IL_StrippedCodeRegSupport(cpp2il);

            unitydependencies = new UnityDependencies();
            deobfuscationMap = new DeobfuscationMap();
            deobfuscationRegex = new DeobfuscationRegex();

            Logger.Msg($"Using GameAssembly: {(string.IsNullOrEmpty(GameAssemblyPath) ? "null" : GameAssemblyPath)}");
            Logger.Msg($"Using Cpp2IL Version: {(string.IsNullOrEmpty(cpp2il.Version) ? "null" : cpp2il.Version)}");
            Logger.Msg($"Using Il2CppInterop Version = {(string.IsNullOrEmpty(il2cppinterop.Version) ? "null" : il2cppinterop.Version)}");
            Logger.Msg($"Using Unity Dependencies Version = {(string.IsNullOrEmpty(unitydependencies.Version) ? "null" : unitydependencies.Version)}");
            Logger.Msg($"Using Deobfuscation Regex = {(string.IsNullOrEmpty(deobfuscationRegex.Regex) ? "null" : deobfuscationRegex.Regex)}");

            if (!cpp2il.Setup()
                || !cpp2il_scrs.Setup()
                || !il2cppinterop.Setup()
                || !unitydependencies.Setup()
                || !deobfuscationMap.Setup())
                return 1;

            deobfuscationRegex.Setup();

            Logger.Msg("Checking GameAssembly...");
            var settings = LoaderConfig.Current.UnityEngine;
            var options = new GenerationInputs(1, null, metadata?.Identity, unitydependencies.Version, cpp2il.Version,
                cpp2il_scrs.Version, il2cppinterop.Version, deobfuscationRegex.Regex, deobfuscationMap.Version,
                settings.EnableCpp2ILCallAnalyzer, settings.EnableCpp2ILNativeMethodDetector, !Packages.Il2CppInterop.NoXrefs);

            var wrappers = EarlyGeneration ? new WrapperVerificationCache() : null;
            bool current = cache.Check(options, () => MelonUtils.ComputeSimpleSHA512Hash(GameAssemblyPath),
                AssemblyGenerationNeeded, out var inputs, wrappers == null ? null : wrappers.Add);
            if (string.IsNullOrEmpty(inputs.GameAssembly))
                throw new FileNotFoundException("Missing GameAssembly.", GameAssemblyPath);

            if (current)
            {
                if (wrappers != null)
                    _ = wrappers.Start();
                Logger.Msg("Assembly is up to date. No Generation Needed.");
                return 0;
            }

            Logger.Msg("Assembly Generation Needed!");
            il2cppinterop.Cleanup();
            try
            {
                bool dumped = metadata == null ? cpp2il.Execute() : metadata.RunCpp2IL(GameAssemblyPath, cpp2IL_netcore.ExecuteWithInput);
                if (!dumped || !il2cppinterop.Execute())
                    return 1;

                Config.Values.OldFiles = cache.Publish(inputs, Config.Values.OldFiles);
                Config.Values.GameAssemblyHash = inputs.GameAssembly;
                Config.Values.ParserMetadataIdentity = metadata?.Identity;
                Config.Values.DeobfuscationRegex = deobfuscationRegex.Regex;
                Config.Save();
                Logger.Msg("Assembly Generation Successful!");
                return 0;
            }
            finally
            {
                if (!settings.KeepCpp2ILOutput)
                    cpp2il.Cleanup();
                il2cppinterop.Cleanup();
            }
        }
    }
}
