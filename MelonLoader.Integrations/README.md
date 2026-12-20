# Optional mod integrations

A mod can expose ordinary public methods or interfaces without using this helper. Only the project that builds an adapter needs the import. Build your .NET 6 mod with `dotnet build`. The helper uses Roslyn from the installed SDK. Use the same .NET 10 SDK that built the helper or a newer one.

Extract `MelonLoader.Integrations.zip` into a development directory. Set `MelonLoaderDir` to the extracted `MelonLoader` folder. The usual game download contains the runtime. Players do not need the SDK.

## Add an adapter to a mod

In the existing `Compass.csproj`, set `ModReferences` to the directory containing the target's public DLL. Keep just one reference to MelonLoader. The example ships a separate file. Omit the property group to embed the adapter in Compass instead.

```xml
<PropertyGroup>
  <MelonIntegrationPackaging>Separate</MelonIntegrationPackaging>
</PropertyGroup>
<ItemGroup>
  <Reference Include="MelonLoader" HintPath="$(MelonLoaderDir)/net6/MelonLoader.dll" Private="false" />
  <Reference Include="TrailMap" HintPath="$(ModReferences)/TrailMap.dll" Private="false" />
</ItemGroup>
<Import Project="$(MelonLoaderDir)/build/MelonLoader.Integrations.targets" />
```

Put the adapter in its own file. Suppose `TrailMap.dll` exposes `ITrailMap` with a current waypoint and a subscription that returns an unsubscribe action. The Compass mod exposes `SetWaypoint(string)` and a `Connect()` method that returns an action to restore its standalone state.

```csharp
using MelonLoader;
using TrailMap;

namespace Compass.Integrations;

[MelonIntegration]
public sealed class Waypoints : IMelonIntegration<CompassMod, ITrailMap>
{
    public void Initialize(CompassMod compass, ITrailMap map, MelonIntegrationContext context)
    {
        context.OnCleanup(compass.Connect());
        context.OnCleanup(map.Subscribe(compass.SetWaypoint));
        if (map.Current is { } name)
            compass.SetWaypoint(name);
    }
}
```

The owner stays independent of TrailMap. Keep all references to the optional API inside the marked file. To include helper files, move them and the entry to a dedicated folder and use `[MelonIntegration(IncludeDirectory = true)]`. Use synchronous setup and register cleanup as you connect each resource.

The helper infers the target from the assembly defining `ITrailMap`. If the interface lives in `TrailMap.Api.dll`, reference that DLL with `Private="false"` and use `[MelonIntegration("TrailMap", ApiAssembly = "TrailMap.Api")]`. Use assembly names without `.dll`.

Setup runs once after successful mod initialization, before `IPostMelonInitialization.PostMelonInitialization()`. An embedded mod integration takes priority over standalone files for the same pair in either direction, even when disabled or incompatible. Use `Requires = new[] { "Compass.Lantern.integration" }` to depend on another integration's successful setup.

For an already loaded library, use `[MelonIntegration("ColorKit", Library = true)]` on a non-generic `IMelonIntegration` with `void Initialize(MelonIntegrationContext context)`. Read `context.ProviderAssembly` and expect `context.Provider` to be null. The loader never loads a missing library to satisfy a declaration. Version bounds use the library's assembly version or a mod's MelonInfo version. `MinVersion` is inclusive and `MaxVersionExclusive` is exclusive.

## Optional Harmony patches

For an adapter that patches a method, add `<Reference Include="0Harmony" HintPath="$(MelonLoaderDir)/net6/0Harmony.dll" Private="false" />` to the project's reference group. Call `context.HarmonyInstance.Patch(...)` in `Initialize`. The loader creates this Harmony instance on first use and removes its patches after cleanup, including when setup fails. The endpoint mods and other adapters keep their own patches. Ordinary adapters need no Harmony reference.

## Choose the release files

| `MelonIntegrationPackaging` | Output for Compass |
| --- | --- |
| `Separate` | Ship `Compass.dll` and `Compass.TrailMap.integration` together in Mods. Players can omit the adapter. |
| `Embedded` (default) | One `Compass.dll` with isolated resources and a v1 index. Only this format can package plain libraries. |
| `Disabled` | One plain `Compass.dll` with integration sources and optional references excluded. |

For an automated release, copy `@(MelonIntegrationFiles)` after `Build` to a fresh directory. This list contains the owner and any current separate files. Do not distribute the provider SDK or the build task with your mod.

For local builds without the SDK, conditionally exclude both the adapter sources and their reference. To require a specific integration in release builds, add `<MelonIntegrationRequired Include="TrailMap" Condition="'$(Configuration)' == 'Release'" />` inside an `ItemGroup`. A missing or disabled adapter will then fail the build.
