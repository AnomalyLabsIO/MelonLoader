
<p align="center">
  <a href="#"><img src="https://raw.githubusercontent.com/LavaGang/MelonLoader.Installer/master/Resources/ML_Icon.png"></a>
  <a href="#"><img src="https://raw.githubusercontent.com/LavaGang/MelonLoader.Installer/master/Resources/ML_Text.png"></a>
</p>

---

<p align="center">
	<a href="https://github.com/LavaGang/MelonLoader/releases/latest"><img src="https://img.shields.io/github/v/release/LavaGang/MelonLoader?label=upstream%20release&style=for-the-badge"></a>
	<a href="https://github.com/LavaGang/MelonLoader/releases"><img src="https://img.shields.io/github/downloads/LavaGang/MelonLoader/total.svg?label=upstream%20downloads&style=for-the-badge"></a>
	<a href="https://github.com/LavaGang/MelonLoader/graphs/contributors"><img src="https://img.shields.io/github/contributors/LavaGang/MelonLoader?style=for-the-badge"></a>
	<a href="https://discord.gg/2Wn3N2P"><img src="https://img.shields.io/discord/663449315876012052?label=discord&style=for-the-badge&color=blueviolet"></a>
</p>

<p align="center">
	<a href="https://github.com/LavaGang/MelonLoader.Installer/releases/latest/download/MelonLoader.Installer.Linux"><img src="https://img.shields.io/github/downloads/LavaGang/MelonLoader.Installer/latest/MelonLoader.Installer.Linux?style=for-the-badge&label=Linux%20Installer"></a>
</p>
<p align="center">
	<a href="https://github.com/LavaGang/MelonLoader.Installer/releases/latest/download/MelonLoader.Installer.MacOS.dmg"><img src="https://img.shields.io/github/downloads/LavaGang/MelonLoader.Installer/latest/MelonLoader.Installer.MacOS.dmg?style=for-the-badge&label=MacOS%20Installer"></a>
</p>

---

## GENERAL INFORMATION:

- Debug Mode is for Development Purposes.  
Use it to help Develop and Debug MelonLoader, Plugins, and Mods.
<br></br>
- All Logs are made in the created `MelonLoader/Logs` folder in your Game's Installation Folder.
- All Plugins get placed in the created `Plugins` folder in your Game's Installation Folder.
- All Mods get placed in the created `Mods` folder in your Game's Installation Folder.
<br></br>
- [The Official Wiki](https://melonwiki.xyz)
<br></br>
- [Windows Bootstrap](#windows-bootstrap)
- [Launch Options](#launch-options)
- [Game version ranges](#game-version-ranges)
- [Debugging](https://melonwiki.xyz/#/modders/debugging)
<br></br>
- [Native Linux support](https://melonwiki.xyz/#/README?id=linux-instructions)
- [Android & Oculus Quest Support (__WIP__)](https://melonwiki.xyz/#/android/general)
<br></br>

| Usage Guides: |
| - |
| [INSTALLER](#how-to-use-the-installer) |
| [MANUAL USE](#how-to-manually-use-melonloader) |

| Example Projects: |
| - |
| [TestPlugin](https://github.com/LavaGang/TestPlugin) |
| [TestMod](https://github.com/LavaGang/TestMod) |

| Upstream nightly builds |
| - |
| [master](https://nightly.link/LavaGang/MelonLoader/workflows/build/master) |
| [alpha-development](https://nightly.link/LavaGang/MelonLoader/workflows/build/alpha-development) |
| [universality](https://nightly.link/LavaGang/MelonLoader/workflows/build/universality) |

---

## UPSTREAM PLATFORM COMPATIBILITY:

✅ Compatible · ❌ Incompatible · 🚧 Work in progress

This fork publishes the Windows x64 standalone package.

| | x86 | x64 | ARM64 |
| - | - | - | - |
| Windows | <span title="COMPATIBLE">✅</span> | <span title="COMPATIBLE">✅</span> | <span title="WORK IN PROGRESS">🚧</span> |
| Linux | <span title="NOT COMPATIBLE">❌</span> | <span title="COMPATIBLE">✅</span> | <span title="WORK IN PROGRESS">🚧</span> |
| MacOS | <span title="NOT COMPATIBLE">❌</span> | <span title="COMPATIBLE">✅</span> | <span title="WORK IN PROGRESS">🚧</span> |
| Android | <span title="NOT COMPATIBLE">❌</span> | <span title="NOT COMPATIBLE">❌</span> | <span title="WORK IN PROGRESS">🚧</span> |
| iOS | - | - | <span title="NOT COMPATIBLE">❌</span> |

---

## REQUIREMENTS:

### [.NET 6.0 Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/6.0#runtime-6.0.15):
- The Windows standalone package requires an installed .NET 6 runtime for IL2CPP games. For SCP:SL with ModLaunch, install the [Windows x64 .NET 6 Desktop Runtime 6.0.36](https://dotnet.microsoft.com/en-us/download/dotnet/6.0).
- On other platforms if no runtime is found it will automatically download the portable runtime package.

| | x86 | x64 | ARM64 |
| - | - | - | - |
| Windows | <a href="https://dotnet.microsoft.com/en-us/download/dotnet/thank-you/runtime-6.0.36-windows-x86-installer">💾</a> | <a href="https://dotnet.microsoft.com/en-us/download/dotnet/thank-you/runtime-6.0.36-windows-x64-installer">💾</a> | <a href="https://dotnet.microsoft.com/en-us/download/dotnet/thank-you/runtime-6.0.36-windows-arm64-installer">💾</a> |
| Linux | - | <a href="https://learn.microsoft.com/dotnet/core/install/linux">💾</a> | <a href="https://learn.microsoft.com/dotnet/core/install/linux">💾</a> |
| MacOS | - | <a href="https://dotnet.microsoft.com/en-us/download/dotnet/thank-you/runtime-6.0.36-macos-x64-installer">💾</a> | <a href="https://dotnet.microsoft.com/en-us/download/dotnet/thank-you/runtime-6.0.36-macos-arm64-installer">💾</a> |

---

## HOW TO USE THE INSTALLER:

On Linux and macOS, follow the installer guides below. For this fork's Windows package, including under Wine or Proton, use the [manual installation instructions](#how-to-manually-use-melonloader).

| Installer Guides: |
| - |
| [INSTALL](https://github.com/LavaGang/MelonLoader.Installer#melonloader-installation) |
| [UPDATE](https://github.com/LavaGang/MelonLoader.Installer#melonloader-installation) |
| [RE-INSTALL](https://github.com/LavaGang/MelonLoader.Installer#melonloader-installation) |
| [UN-INSTALL](https://github.com/LavaGang/MelonLoader.Installer#melonloader-installation) |

---

## HOW TO MANUALLY USE MELONLOADER:

### Windows installation

1. Close the game and check the [runtime requirements](#requirements).
2. Use a game executable that implements the [Windows Bootstrap entry point](#windows-bootstrap). If replacing the game's original EXE, keep a backup of that version.
3. Download `MelonLoader.win-x64.zip` from the [Windows x64 prerelease](https://github.com/AnomalyLabsIO/MelonLoader/releases/tag/standalone-latest). Extract its `MelonLoader` folder beside the x64 EXE. The DLL should be at `MelonLoader\net6\MelonLoader.Bootstrap.dll` relative to the EXE.

To update, close the game and replace the package files with those from the new version. To uninstall, close the game, restore the original EXE if you replaced it, and remove the files listed in the installed package. Preserve your `Mods`, `Plugins`, `UserLibs`, `UserData`, and any logs you want to keep.

---

## CONFIG:

MelonLoader has its own config file at `./UserData/Loader.cfg` (you need to run MelonLoader at least once for it to appear).

Here is a list of the current config options (and their default values):
```toml
[loader]
# Disables MelonLoader. Equivalent to the '--no-mods' launch option
disable = false
# Equivalent to the '--melonloader.debug' launch option
debug_mode = true
# Capture all Unity player logs into MelonLoader's logs even if the game disabled them. NOTE: Depending on the game or Unity version, these logs can be overly verbose. Equivalent to the '--melonloader.captureplayerlogs' launch option
capture_player_logs = true
# The maximum Harmony log verbosity to capture into MelonLoader's logs. Possible values in verbosity order are: "None", "Error", "Warn", "Info", "Debug", or "IL". Equivalent to the '--melonloader.harmonyloglevel' launch option
harmony_log_level = "Warn"
# Only use this if the game freezes when trying to quit. Equivalent to the '--quitfix' launch option
force_quit = false
# Disables the start screen. Equivalent to the '--melonloader.disablestartscreen' launch option
disable_start_screen = false
# Starts the dotnet debugger on Windows and wait it is attached or just wait until one is attached without launch on other OSes (only for Il2Cpp games). Equivalent to the '--melonloader.launchdebugger' launch option
launch_debugger = false
# Sets the loader theme. Currently, the only available themes are "Normal" and "Lemon". Equivalent to the '--melonloader.consolemode' launch option (0 for Normal, 4 for Lemon)
theme = "Normal"

[console]
# Hides warnings from displaying. Equivalent to the '--melonloader.hidewarnings' launch option
hide_warnings = false
# Hides the console. Equivalent to the '--melonloader.hideconsole' launch option
hide_console = false
# Forces the console to always stay on-top of all other applications. Equivalent to the '--melonloader.consoleontop' launch option
console_on_top = false
# Keeps the console title as original. Equivalent to the '--melonloader.consoledst' launch option
dont_set_title = false

[logs]
# Sets the maximum amount of log files in the Logs folder (Default: 10). Equivalent to the '--melonloader.maxlogs' launch option
max_logs = 10

[mono_debug_server]
# Let the Mono debug server wait until a debugger is attached when debug_mode is true (only for Mono games). Equivalent to the '--melonloader.debugsuspend' launch option
debug_suspend = false
# The IP address the Mono debug server will listen to when debug_mode is true (only for Mono games). Equivalent to the '--melonloader.debugipaddress' launch option
debug_ip_address = "127.0.0.1"
# The port the Mono debug server will listen to when debug_mode is true (only for Mono games). Equivalent to the '--melonloader.debugport' launch option
debug_port = 55555

[unityengine]
# Overrides the detected UnityEngine version. Equivalent to the '--melonloader.unityversion' launch option
version_override = ""
# Disables the console log cleaner (only applies to Il2Cpp games). Equivalent to the '--melonloader.disableunityclc' launch option
disable_console_log_cleaner = false
# Forces the Il2Cpp Assembly Generator to run without contacting the remote API. Equivalent to the '--melonloader.agfoffline' launch option
force_offline_generation = false
# Forces the Il2Cpp Assembly Generator to use the specified regex. Equivalent to the '--melonloader.agfregex' launch option
force_generator_regex = ""
# Forces the Il2Cpp Assembly Generator to use the specified Il2Cpp dumper version. Equivalent to the '--melonloader.agfvdumper' launch option
force_il2cpp_dumper_version = ""
# Forces the Il2Cpp Assembly Generator to always regenerate assemblies. Equivalent to the '--melonloader.agfregenerate' launch option
force_regeneration = false
# Enables the CallAnalyzer processor for Cpp2IL. Equivalent to the '--cpp2il.callanalyzer' launch option
enable_cpp2il_call_analyzer = false
# Enables the NativeMethodDetector processor for Cpp2IL. Equivalent to the '--cpp2il.nativemethoddetector' launch option
enable_cpp2il_native_method_detector = false
```

---

## LAUNCH OPTIONS:

- These are additional Launch Options that MelonLoader adds to the Game.
- These can be used to manipulate how MelonLoader works.

| Argument | Description |
| - | - |
| --no-mods | Launches the Game without loading any Plugins or Mods |
| --quitfix | Fixes the Hanging Process Issue with some Games |
| --melonloader.consolemode | Changes the Theme Display Mode of the Console [ Default = 0 ] |
| --melonloader.consoleontop | Forces the Console to always stay on-top of all other Applications |
| --melonloader.consoledst | Keeps the Console Title as Original |
| --melonloader.hideconsole | Hides the Console |
| --melonloader.hidewarnings | Hides Warnings from Displaying |
| --melonloader.debug | Debug Mode |
| --melonloader.captureplayerlogs | Capture all Unity player logs into MelonLoader's logs even if the game disabled them. NOTE: Depending on the game or Unity version, these logs can be overly verbose |
| --melonloader.harmonyloglevel | The maximum Harmony log verbosity to capture into MelonLoader's logs. Possible values in verbosity order are: "None", "Error", "Warn", "Info", "Debug", or "IL" |
| --melonloader.debugsuspend | Let the Mono debug server wait until a debugger is attached when in Debug Mode (only for Mono games) |
| --melonloader.debugipaddress | The IP address the Mono debug server will listen to when in Debug Mode (only for Mono games) |
| --melonloader.debugport | The port the Mono debug server will listen to when in Debug Mode (only for Mono games)       |
| --melonloader.maxlogs | Max Log Files [ Default: 10 ] [ NoCap: 0 ] |
| --melonloader.loadmodeplugins | Load Mode for Plugins [ Default: 0 ] |
| --melonloader.loadmodemods | Load Mode for Mods [ Default: 0 ] |
| `--melonloader.warnonversionmismatch` | Warn and try to load a mod or plugin when only its game version check fails. If initialization fails, MelonLoader logs the error and disables it for the session. |
| `--melonloader.nointegrations` | Skip optional integrations on .NET 6. Mods still receive their normal callbacks and any opt-in post initialization. |
| `--melonloader.disableintegration=Compass.TrailMap.integration` | Disable a specific integration on .NET 6. Repeat the option for additional IDs. |
| --melonloader.basedir | Uses an existing directory as the root for the loader payload, configuration and mods. The Windows EXE still loads the Bootstrap DLL relative to the EXE. |
| --melonloader.disablestartscreen | Disable the Start Screen |


- These ones below are Unity Engine specific Launch Options.

| Argument | Description |
| - | - |
| --melonloader.unityversion | Allows you to Specify the Version of Unity Engine |
| --melonloader.agfoffline | Forces Assembly Generator to Run without Contacting the Remote API |
| --melonloader.agfregenerate | Forces Regeneration of Assembly |
| --melonloader.agfregex | Forces Assembly Generator to use a Specified Regex |
| --melonloader.agfvdumper | Forces Assembly Generator to use a Specified Version of Dumper |
| --melonloader.disableunityclc | Disable Unity Console Log Cleaner |
| --melonloader.monosearchpathoverride | A list of paths that Mono will prioritise to seek mscorlib and core libraries before the Managed folder and Melon's included set of core libraries. The list is separated by semicolons (;) on Windows and by colons (:) on Linux |


- These ones below are Cpp2IL specific Launch Options.

| Argument | Description |
| - | - |
| --cpp2il.callanalyzer | Enables CallAnalyzer processor |
| --cpp2il.nativemethoddetector | Enables NativeMethodDetector processor |

---

## Game version ranges

Use `[assembly: MelonGameVersion("^14.2.7")]` to support versions from 14.2.7 up to, but excluding, 15.0.0. Repeat the attribute to accept any of several ranges. Omitting it or supplying an empty version allows every game version.

| Declaration | Versions accepted |
| --- | --- |
| `^14.2.7`, `[14.2.7,15.0)` or `>=14.2.7 <15.0.0` | `>=14.2.7 <15.0.0` |
| `~14.2.7` | `>=14.2.7 <14.3.0` |
| `14.2.x` | `>=14.2.0 <14.3.0` |
| `[14.2.7,)` | `>=14.2.7` |
| `15.0.0` or `[15.0.0]` | Only major 15, minor 0, patch 0 |
| `15.0.0-publicbeta.2` | Only the identical, case-sensitive string |

Numeric comparisons ignore SemVer build metadata such as `+build.3`. Prereleases and unrecognized definitions use literal matching. The SCP:SL compatibility layer reports the numeric game version without a beta suffix.

## Standalone Windows build

Run `./package.ps1` from PowerShell 7 on Windows with the .NET 10 SDK and
Visual Studio C++ x64 build tools. It builds the full Windows x64 loader in a
fresh directory and writes two archives under `Output/`, each with a `.sha256` checksum.

- `MelonLoader.win-x64.zip` contains the runtime for both Mono and IL2CPP games.
- `MelonLoader.Integrations.zip` is an optional SDK for .NET 6 mod authors.
  Extract it in a development folder and follow the [integration guide](MelonLoader.Integrations/README.md).
  Both archives include the guide at `MelonLoader/Documentation/OptionalIntegrations.md`.

Each push to `Standalone` builds both packages. A successful build at the branch
tip updates the `standalone-latest` prerelease, tag, archives and checksums. The
release notes and ZIP comments identify the source commit. Pull requests only
build and verify the packages.

The publishing job needs a mutable release and permission to update the tag.
When the target changes workflows relative to the default branch, [GitHub
requires workflow write access](https://docs.github.com/en/rest/releases/releases#create-a-release).
For this fork with `master` as the default, set the Actions secret
`STANDALONE_RELEASE_TOKEN` to a fine-grained token limited to this repository
with **Contents** and **Workflows** read and write. If the workflows match
the default branch, the job can use the built-in token instead.

## Windows Bootstrap

Before calling Unity's player entry point, the game EXE loads `MelonLoader\net6\MelonLoader.Bootstrap.dll` and calls the following export.

```cpp
int32_t __cdecl MelonLoader_Initialize(HMODULE bootstrap, HMODULE unityPlayer);
```

Pass the loaded Bootstrap DLL's handle and the handle of the game's loaded `UnityPlayer.dll`. A return value of `0` means the runtime hook is installed, `1` means mod loading is disabled, and `-1` indicates initialization failed. Continue into Unity on `0` or `1`, and keep the Bootstrap DLL loaded for the life of the process.

### Early IL2CPP generation on Windows x64

When a plugin depends on generated assemblies, its game can request generation before plugin discovery. The player sets `<executable name>_METADATA_VERSION` to the positive decimal metadata version Cpp2IL should parse. Omit the `.exe` extension. A matching compatibility layer must also declare that variable in an assembly attribute.

```csharp
[assembly: System.Reflection.AssemblyMetadata("MelonLoader.EarlyGeneration", "SCPSL_METADATA_VERSION")]
```

MelonLoader reads the declaration without loading the layer. When both inputs match, it validates the value, skips the RemoteAPI lookup and prepares the interop assemblies before loading the layer and plugins. A missing input leaves the usual generation order in place. An invalid value on a matching declaration stops startup.

### SCP:SL on Windows x64

The custom player supplies `SCPSL_METADATA_VERSION` after validating its patch receipt. It selects the metadata header for Cpp2IL's temporary parser input. Unity reads the original `global-metadata.dat` and `globalgamemanagers`.

The `Northwood_SCPSL_Il2Cpp` compatibility layer reads the numeric fields of `GameCore.Version` through IL2CPP before plugin and mod registration. The initial Unity banner can still show a stale game version or `UNKNOWN`. The layer logs the corrected version used for compatibility checks.

On 14.2.9 and 15.0.0, both loaders support offline HTTP when the native provider is absent. GET and POST requests log `Unsupported Operation in offline mode` and return empty results without contacting a server. Tasks and coroutines complete normally. An empty result does not confirm delivery.

With the standalone bootstrap the layer also accelerates Il2CppInterop signature searches, marks the game as modded and runs the startup hooks. The separate `SCPSL.ML.Bootstrap` plugin is unnecessary.

---

## LICENSING & CREDITS:

MelonLoader is licensed under the Apache License, Version 2.0. See [LICENSE](https://github.com/LavaGang/MelonLoader/blob/master/LICENSE.md) for the full License.

Third-party Libraries used as Source Code and/or bundled in Binary Form:
- [Dobby](https://github.com/LavaGang/Dobby) is licensed under the Apache License, Version 2.0. See [LICENSE](https://github.com/LavaGang/Dobby/blob/master/LICENSE) for the full License.
- [plthook](https://github.com/LavaGang/plthook) is licensed under the 2-Clause BSD License. See [LICENSE](https://github.com/LavaGang/plthook/blob/master/LICENSE.md) for the full License.
- [Mono](https://github.com/Unity-Technologies/mono) is licensed under multiple licenses. See [LICENSE](https://github.com/Unity-Technologies/mono/blob/unity-master/LICENSE) for full details.
- [HarmonyX](https://github.com/BepInEx/HarmonyX) is licensed under the MIT License. See [LICENSE](https://github.com/BepInEx/HarmonyX/blob/master/LICENSE) for the full License.
- [MonoMod](https://github.com/MonoMod/MonoMod) is licensed under the MIT License. See [LICENSE](https://github.com/MonoMod/MonoMod/blob/master/LICENSE) for the full License.
- [Mono.Cecil](https://github.com/jbevain/cecil) is licensed under the MIT License. See [LICENSE](https://github.com/jbevain/cecil/blob/master/LICENSE.txt) for the full License.
- [Newtonsoft.Json](https://github.com/JamesNK/Newtonsoft.Json) is licensed under the MIT License. See [LICENSE](https://github.com/JamesNK/Newtonsoft.Json/blob/master/LICENSE.md) for the full License.
- [TinyJSON](https://github.com/pbhogan/TinyJSON) is licensed under the MIT License. See [LICENSE](https://github.com/LavaGang/MelonLoader/blob/master/MelonLoader/TinyJSON/LICENSE.md) for the full License.
- [Tomlet](https://github.com/SamboyCoding/Tomlet) is licensed under the MIT License. See [LICENSE](https://github.com/SamboyCoding/Tomlet/blob/master/LICENSE) for the full License.
- [AsmResolver](https://github.com/Washi1337/AsmResolver) is licensed under the MIT License. See [LICENSE](https://github.com/Washi1337/AsmResolver/blob/master/LICENSE.md) for the full License.
- [SharpZipLib](https://github.com/icsharpcode/SharpZipLib) is licensed under the MIT License. See [LICENSE](https://github.com/LavaGang/MelonLoader/blob/master/MelonLoader/SharpZipLib/LICENSE.txt) for the full License.
- [Semver](https://github.com/maxhauser/semver) is licensed under the MIT License. See [LICENSE](https://github.com/maxhauser/semver/blob/master/License.txt) for the full License.
- [Illusion Plugin Architecture](https://github.com/Eusth/IPA) is licensed under the MIT License. See [LICENSE](https://github.com/Eusth/IPA/blob/master/LICENSE) for the full License.
- [MuseDashModLoader](https://github.com/mo10/MuseDashModLoader) is licensed under the MIT License. See [LICENSE](https://github.com/mo10/MuseDashModLoader/blob/master/LICENSE) for the full License.
- [mgGif](https://github.com/gwaredd/mgGif) is licensed under the MIT License. See [LICENSE](https://github.com/gwaredd/mgGif/blob/main/LICENSE) for the full License.
- [AssetsTools.NET](https://github.com/nesrak1/AssetsTools.NET) is licensed under the MIT License. See [LICENSE](https://github.com/nesrak1/AssetsTools.NET/blob/master/LICENSE) for the full License.
- [AssetRipper.VersionUtilities](https://github.com/AssetRipper/VersionUtilities) is licensed under the MIT License. See [LICENSE](https://github.com/AssetRipper/VersionUtilities/blob/master/License.md) for the full License.
- Steam Library, VDF, and ACF Parsing from [SteamFinder.cs](https://github.com/Umbranoxio/BeatSaberModInstaller/blob/master/BeatSaberModManager/Dependencies/SteamFinder.cs) by [Umbranoxio](https://github.com/Umbranoxio) and [Dalet](https://github.com/Dalet).
- [bHapticsLib](https://github.com/HerpDerpinstine/bHapticsLib) is licensed under the MIT License. See [LICENSE](https://github.com/HerpDerpinstine/bHapticsLib/blob/master/LICENSE.md) for the full License. 
- [IndexRange](https://github.com/bgrainger/IndexRange) is licensed under the MIT License. See [LICENSE](https://github.com/bgrainger/IndexRange/blob/master/LICENSE) for the full License.
- [ValueTupleBridge](https://github.com/OrangeCube/MinimumAsyncBridge) is licensed under the MIT License. See [LICENSE](https://github.com/OrangeCube/MinimumAsyncBridge/blob/master/LICENSE) for the full License.  
- [WebSocketDotNet](https://github.com/SamboyCoding/WebSocketDotNet) is licensed under the MIT License. See [LICENSE](https://github.com/SamboyCoding/WebSocketDotNet/blob/master/LICENSE) for the full License.
- [Pastel](https://github.com/silkfire/Pastel) is licensed under the MIT License. See [LICENSE](https://github.com/silkfire/Pastel/blob/master/LICENSE) for the full License.
- [Il2CppInterop](https://github.com/BepInEx/Il2CppInterop) is licensed under the LGPLv3 License. See [LICENSE](https://github.com/BepInEx/Il2CppInterop/blob/master/LICENSE) for the full License.

External Libraries and Tools that are downloaded and used at Runtime:
- [Cpp2IL](https://github.com/SamboyCoding/Cpp2IL) is licensed under the MIT License. See [LICENSE](https://github.com/SamboyCoding/Cpp2IL/blob/master/LICENSE) for the full License.
- Unity Runtime Libraries from [MelonLoader.UnityDependencies](https://github.com/LavaGang/MelonLoader.UnityDependencies) are part of Unity Software.  
Their usage is subject to [Unity Terms of Service](https://unity3d.com/legal/terms-of-service), including [Unity Software Additional Terms](https://unity3d.com/legal/terms-of-service/software).
- [.NET Runtime](https://github.com/dotnet/runtime) is licensed under the MIT License. See [LICENSE](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT) for the full License.

See [MelonLoader Wiki](https://melonwiki.xyz/#/credits) for the full Credits.

MelonLoader is not sponsored by, affiliated with or endorsed by Unity Technologies or its affiliates.  
"Unity" is a trademark or a registered trademark of Unity Technologies or its affiliates in the U.S. and elsewhere.
