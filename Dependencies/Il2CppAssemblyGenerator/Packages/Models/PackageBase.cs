namespace MelonLoader.Il2CppAssemblyGenerator.Packages.Models
{
    internal class PackageBase
    {
        internal string Name;
        internal string URL;
        internal string FilePath;
        internal string Destination;
        internal string Version;

        internal virtual bool ShouldSetup() => true;

        internal virtual bool IsValid(string path) => FileHandler.ValidFile(path);

        internal virtual bool OnProcess()
        {
            FileHandler.Install(URL, FilePath, Destination, LoaderConfig.Current.UnityEngine.ForceOfflineGeneration, IsValid);
            return true;
        }

        internal virtual bool Setup()
        {
            if (string.IsNullOrEmpty(Version) || string.IsNullOrEmpty(URL))
                return true;

            try
            {
                if (!ShouldSetup() && IsValid(Destination))
                {
                    Core.Logger.Msg($"{Name} is up to date.");
                    return true;
                }

                Core.AssemblyGenerationNeeded = true;
                Core.Logger.Msg($"Preparing {Name} {Version}...");
                if (!OnProcess())
                    return false;
            }
            catch (System.Exception ex)
            {
                Core.Logger.Error($"Failed to prepare {Name} {Version} at '{FilePath}': {ex.GetBaseException().Message}");
                return false;
            }

            Save();
            return true;
        }

        internal virtual void Save() { }
        internal void Save(ref string configPref)
        {
            configPref = Version;
            Config.Save();
        }
    }
}
