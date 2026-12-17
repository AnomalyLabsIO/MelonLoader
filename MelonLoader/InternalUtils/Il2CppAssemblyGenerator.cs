#if NET6_0_OR_GREATER

using MelonLoader.Modules;
using System;
using System.Diagnostics;
using System.IO;
using MelonLoader.Utils;

namespace MelonLoader.InternalUtils
{
    internal static class Il2CppAssemblyGenerator
    {
        private static readonly string modulePath = Path.Combine(MelonEnvironment.Il2CppAssemblyGeneratorDirectory, "Il2CppAssemblyGenerator.dll");
        public static readonly MelonModule.Info moduleInfo = new MelonModule.Info(modulePath, () => !MelonUtils.IsGameIl2Cpp());

        internal static bool BeforePlugins { get; } =
#if WINDOWS && X64
            string.Equals(MelonEnvironment.GameExecutableName, "SCPSL", StringComparison.OrdinalIgnoreCase)
            && Environment.GetEnvironmentVariable("SCPSL_METADATA_VERSION") != null;
#else
            false;
#endif

        internal static bool Run()
        {
            if (MelonEnvironment.IsMonoRuntime)
                return true;

            MelonLogger.MsgDirect("Loading Il2CppAssemblyGenerator...");
            var module = MelonModule.Load(moduleInfo);
            if (module == null)
            {
                if (File.Exists(modulePath))
                    MelonLogger.Error("Failed to Load Il2CppAssemblyGenerator!");
                else
                    MelonLogger.Error("Il2CppAssemblyGenerator was Not Found!");
                return false;
            }

#if WINDOWS
            IntPtr windowHandle = Process.GetCurrentProcess().MainWindowHandle;
            BootstrapInterop.DisableCloseButton(windowHandle);
#endif
            try
            {
                return module.SendMessage("Run") is 0;
            }
            finally
            {
#if WINDOWS
                BootstrapInterop.EnableCloseButton(windowHandle);
#endif
            }
        }
    }
}

#endif
