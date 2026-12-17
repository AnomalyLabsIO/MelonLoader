using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace MelonLoader.Il2CppAssemblyGenerator.Packages.Models
{
    internal class ExecutablePackage : PackageBase
    {
        internal string OutputFolder;
        internal string ExeFilePath;

        internal virtual void Cleanup()
        {
            if (!Directory.Exists(OutputFolder))
                return;
            Directory.Delete(OutputFolder, true);
        }

        internal virtual bool Execute() => true;
        internal bool Execute(string[] args, bool parenthesize_args = true, Dictionary<string, string> environment = null)
        {
            Cleanup();

            if (!File.Exists(ExeFilePath))
            {
                Core.Logger.Error($"{ExeFilePath} does not Exist!");
                return false;
            }

            Core.Logger.Msg($"Executing {Name}...");
            try
            {
#if LINUX
                // Make the file executable on Unix
                chmod(ExeFilePath, S_IRUSR | S_IXUSR | S_IWUSR | S_IRGRP | S_IXGRP | S_IROTH | S_IXOTH);
#endif
                
                string tempFolder = Path.Combine(Path.GetDirectoryName(ExeFilePath),
                    $"{Path.GetFileNameWithoutExtension(ExeFilePath)}_Temp");
                if (!Directory.Exists(tempFolder))
                    Directory.CreateDirectory(tempFolder);

                ProcessStartInfo processStartInfo = new ProcessStartInfo(ExeFilePath, parenthesize_args
                    ?
                    string.Join(" ", args.Where(s => !string.IsNullOrEmpty(s)).Select(it => "\"" + Regex.Replace(it, @"(\\+)$", @"$1$1") + "\""))
                    :
                    string.Join(" ", args.Where(s => !string.IsNullOrEmpty(s)).Select(it => Regex.Replace(it, @"(\\+)$", @"$1$1"))));
                
                processStartInfo.UseShellExecute = false;
                processStartInfo.RedirectStandardOutput = true;
                processStartInfo.RedirectStandardError = true;
                processStartInfo.RedirectStandardInput = true;
                processStartInfo.CreateNoWindow = true;
                processStartInfo.WorkingDirectory = Path.GetDirectoryName(ExeFilePath)!;

                if (environment != null)
                {
                    processStartInfo.EnvironmentVariables["DOTNET_BUNDLE_EXTRACT_BASE_DIR"] = tempFolder;
                    foreach (var kvp in environment)
                        processStartInfo.EnvironmentVariables[kvp.Key] = kvp.Value;
                }

#if OSX
                // Generator helpers must not inherit the game's injected libraries, which may
                // target a different architecture. Apply after overrides, only to the child.
                processStartInfo.EnvironmentVariables.Remove("DYLD_INSERT_LIBRARIES");
#endif

                Core.Logger.Msg("\"" + ExeFilePath + "\" " + processStartInfo.Arguments);

                using Process process = new Process { StartInfo = processStartInfo };
                process.OutputDataReceived += OutputStream;
                process.ErrorDataReceived += ErrorStream;
                process.Start();
                // Cpp2IL calls ReadLine after some fatal errors. A hidden child has no user input.
                process.StandardInput.Close();

                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                // The parameterless overload also drains both asynchronous readers.
                process.WaitForExit();

                if (Directory.Exists(tempFolder))
                    Directory.Delete(tempFolder, true);

                if (process.ExitCode == 0)
                    return true;
                Core.Logger.Error($"{Name} exited with code {process.ExitCode}.");
            }
            catch (Exception ex)
            {
                Core.Logger.Error(ex.ToString());
            }

            return false;
        }

        private static void OutputStream(object sender, DataReceivedEventArgs e) { if (e.Data != null) Core.Logger.Msg(e.Data); }
        private static void ErrorStream(object sender, DataReceivedEventArgs e) { if (e.Data != null) Core.Logger.Error(e.Data); }
        
#if LINUX// user permissions
        const int S_IRUSR = 0x100;
        const int S_IWUSR = 0x80;
        const int S_IXUSR = 0x40;

        // group permission
        const int S_IRGRP = 0x20;
        const int S_IWGRP = 0x10;
        const int S_IXGRP = 0x8;

        // other permissions
        const int S_IROTH = 0x4;
        const int S_IWOTH = 0x2;
        const int S_IXOTH = 0x1;
        
        [System.Runtime.InteropServices.DllImport("libc")]
        private static extern int chmod(string pathname, int mode);
#endif
    }
}
