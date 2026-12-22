using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Il2CppInterop.Common;
using Il2CppInterop.Generator;
using Il2CppInterop.Generator.Runners;
using Microsoft.Extensions.Logging;
using AsmResolver.DotNet;
using AsmResolver.DotNet.Serialized;

namespace MelonLoader.Il2CppAssemblyGenerator.Packages
{
    internal class Il2CppInterop : Models.ExecutablePackage
    {
#if ARM64
        internal const bool NoXrefs = true;
#else
        internal const bool NoXrefs = false;
#endif

        internal Il2CppInterop()
        {
            Version = typeof(Il2CppInteropGenerator).Assembly.CustomAttributes
                .Where(x => x.AttributeType.Name == "AssemblyInformationalVersionAttribute")
                .Select(x => x.ConstructorArguments[0].Value.ToString())
                .FirstOrDefault();

            Name = nameof(Il2CppInterop);
            Destination = Path.Combine(Core.BasePath, Name);
            OutputFolder = Path.Combine(Destination, "Il2CppAssemblies");
        }

        internal override bool ShouldSetup()
            => false;

        internal override bool Execute()
        {
            var job = new InteropJob(Core.cpp2il.OutputFolder, OutputFolder, Core.GameAssemblyPath,
                Core.unitydependencies.Destination, Core.deobfuscationRegex.Regex,
                string.IsNullOrEmpty(Core.deobfuscationMap.Version) ? null : Core.deobfuscationMap.Destination,
                MelonDebug.IsEnabled(), typeof(Il2CppInteropGenerator).Module.ModuleVersionId);
#if WINDOWS && X64
            if (Core.EarlyGeneration)
            {
                if (InteropWorker.TryRun(job))
                    return true;

                Core.Logger.Warning("Using in-process interop generation.");
                Cleanup();
            }
#endif
            Generate(job, message => Core.Logger.Msg(message), MelonDebug.Msg);
            return true;
        }

        internal static void Generate(InteropJob job, Action<string> log, Action<string> debug)
        {
            if (job.GeneratorId != typeof(Il2CppInteropGenerator).Module.ModuleVersionId)
                throw new InvalidOperationException("Il2CppInterop.Generator differs from the loader's version.");

            log("Reading dumped assemblies for interop generation...");
            using var resolver = new InteropResolver();
            var inputAssemblies = Directory.GetFiles(job.Input)
                .Where(f => f.EndsWith(".dll"))
                .Select(f => ModuleDefinition.FromFile(f, new ModuleReaderParameters() { ModuleResolver = resolver }, false))
                .Select(f => { resolver.Add(f); return f; })
                .Select(f => f.Assembly)
                .ToList();

            var opts = new GeneratorOptions()
            {
                GameAssemblyPath = job.GameAssembly,
                Source = inputAssemblies,
                OutputDir = job.Output,
                UnityBaseLibsDir = job.UnityLibraries,
                ObfuscatedNamesRegex = string.IsNullOrEmpty(job.Regex) ? null : new Regex(job.Regex),
                Parallel = true,
                Il2CppPrefixMode = GeneratorOptions.PrefixMode.OptOut,
                NoXrefCache = NoXrefs,
            };

            // Scope the Unity base libraries to generation.
            var trusted = (string)AppDomain.CurrentDomain.GetData("TRUSTED_PLATFORM_ASSEMBLIES");
            var allUnityDlls = string.Join(Path.PathSeparator, Directory.GetFiles(job.UnityLibraries, "*.dll", SearchOption.TopDirectoryOnly));
            AppDomain.CurrentDomain.SetData("TRUSTED_PLATFORM_ASSEMBLIES", trusted + Path.PathSeparator + allUnityDlls);

            try
            {
                if (job.Map != null)
                {
                    log("Loading Deobfuscation Map...");
                    opts.ReadRenameMap(job.Map);
                }

                log("Generating Interop Assemblies...");
                Il2CppInteropGenerator.Create(opts)
                    .AddLogger(new InteropLogger(log, job.Debug ? debug : null))
                    .AddInteropAssemblyGenerator()
                    .Run();
            }
            finally
            {
                AppDomain.CurrentDomain.SetData("TRUSTED_PLATFORM_ASSEMBLIES", trusted);
            }

            log("Interop Generation Complete!");
        }
    }

    internal sealed record InteropJob(string Input, string Output, string GameAssembly, string UnityLibraries,
        string Regex, string Map, bool Debug, Guid GeneratorId);

    internal sealed class InteropLogger(Action<string> log, Action<string> debug) : ILogger
    {
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
        {
            var write = logLevel is LogLevel.Debug or LogLevel.Trace ? debug : log;
            write?.Invoke(formatter(state, exception));
        }

        public bool IsEnabled(LogLevel logLevel) => debug != null || logLevel is not (LogLevel.Debug or LogLevel.Trace);

        public IDisposable BeginScope<TState>(TState state) => null;
    }

    internal class InteropResolver : INetModuleResolver, IDisposable
    {
        private readonly Dictionary<string, ModuleDefinition> _cache = new();
        
        public void Dispose()
        {
            _cache.Clear();
        }
        
        internal void Add(ModuleDefinition module)
        {
            _cache[module.Name] = module;
        }

        public ModuleDefinition Resolve(string name, ModuleDefinition originModule)
        {
            return _cache.GetValueOrDefault(name);
        }
    }
}
