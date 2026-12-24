using System;

namespace MelonLoader
{
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    public class MelonGameVersionAttribute : Attribute
    {
        private MelonGameVersionRange _range;

        public MelonGameVersionAttribute(string version = null)
            => Version = version;

        /// <summary>
        /// Original game version, SemVer range (e.g. ^14.2.7 or ~14.2.7), or NuGet interval
        /// (e.g. [14.2.7,15.0)). Repeat the attribute to accept any of several ranges.
        /// </summary>
        public string Version
        {
            get => _range.Definition;
            internal set => _range = new MelonGameVersionRange(value);
        }

        internal string DisplayVersion => _range.Display;

        /// <summary>
        /// If the Attribute is set as Universal or not.
        /// </summary>
        public bool Universal { get => string.IsNullOrEmpty(Version); }

        /// <summary>
        /// Matches numeric versions by major, minor and patch. Prereleases and
        /// other game-specific version strings must match literally.
        /// </summary>
        public bool IsCompatible(string gameVersion) => _range.Matches(gameVersion);
    }
}
