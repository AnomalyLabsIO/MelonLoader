# MelonLoader 0.7.5 Standalone

* The Windows x64 package uses the installed .NET 6 runtime. Install the x64 .NET 6 Desktop Runtime before using ModLaunch.
* Windows keeps direct startup through `MelonLoader\net6\MelonLoader.Bootstrap.dll`. The game calls `MelonLoader_Initialize` with the bootstrap and UnityPlayer handles before starting Unity.
* The bootstrap uses upstream's native console handle filter during Windows thread cleanup.
* Cpp2IL receives closed standard input so a fatal error cannot stall unattended generation. Automatic nightly selection uses the parser metadata version supplied by ModPatch when present.
* Games that strip `RectInt` skip its preference mapper and continue loading the support module.

See the [upstream changes and credits](CHANGELOG.md) and the [0.7.5 comparison](https://github.com/LavaGang/MelonLoader/compare/v0.7.4...v0.7.5).
