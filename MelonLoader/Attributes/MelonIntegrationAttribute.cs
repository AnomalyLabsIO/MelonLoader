#if NET6_0_OR_GREATER
#nullable enable
using System;

namespace MelonLoader;

/// <summary>Declares an optional integration. Use assembly simple names for both endpoints.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class MelonIntegrationAttribute : Attribute
{
    /// <summary>Infer both endpoints from a bundled typed integration.</summary>
    public MelonIntegrationAttribute() { }

    /// <summary>The containing mod supplies the owner.</summary>
    public MelonIntegrationAttribute(string target) => Target = target;

    /// <summary>A standalone integration declares both mods.</summary>
    public MelonIntegrationAttribute(string owner, string target) : this(target) => Owner = owner;

    public string? Owner { get; }
    public string? Target { get; }
    /// <summary>Separate assembly defining the target's API, if any.</summary>
    public string? ApiAssembly { get; set; }
    /// <summary>Use an already loaded library instead of a mod instance.</summary>
    public bool Library { get; set; }
    /// <summary>Compile the entry's directory and descendants together.</summary>
    public bool IncludeDirectory { get; set; }
    public string? MinOwnerVersion { get; set; }
    public string? MaxOwnerVersionExclusive { get; set; }
    public string? MinVersion { get; set; }
    public string? MaxVersionExclusive { get; set; }
    /// <summary>Full integration names that must have initialized successfully first.</summary>
    public string[] Requires { get; set; } = Array.Empty<string>();
}
#endif
