using System;
using static MelonLoader.CompatibilityLayers.StartupPhase;

namespace MelonLoader.CompatibilityLayers;

internal sealed partial class ScpslModule
{
    private const string SimpleMenu = "Il2Cpp.SimpleMenu";
    private const string Reader = "Il2Cpp.TranslationReader";
    private const string Connectors = "Il2CppMapGeneration.RoomConnectors.RoomConnectorDistributorSettings";
    private const string ConnectorKey = "roomconnectordistributorsettings";
    private const string ConnectorIndex = "Connector index";
    private const string Catalog = "Translation catalog";

    // Shared operations are best effort on a patched game. The fallback must
    // complete all of them, plus the in-memory replacement for ModPatch.
    private StartupPlan DefineStartup(bool fallback, bool standalone = true, bool offline = true)
    {
        StartupFeature Shared(string name, Func<Action> prepare, bool enabled = true) =>
            new(name, BeforePlugins, fallback, _ => prepare(), _ => enabled);

        return new(
            Shared("Game version", Prepare(VersionFields, PublishVersion)),

            Shared("Offline HTTP", () => OfflineHttp.Prepare(
                Class("NativeHttp"),
                Class("Utils.Http.SDR.SteamDatagramRelayHandler"),
                OptionalClass("NewsLoader")), offline),

            // The predicate runs before preparation. Patched games never look
            // up the launcher's fields, the central server or authentication.
            Required("Offline startup", () => PrepareOfflineStartup(
                Class("LauncherCommunicator"),
                Class("CentralServer", "Centrals.CentralServer"),
                Class("CentralAuth.CentralAuthManager", "CentralAuthManager")),
                when: () => fallback),

            Shared("Offline mode", Prepare(ArgumentFields, EnsureOfflineMode), standalone),
            Shared("Modded declaration", Prepare(ModdedField, MarkModded), standalone),

            Optional("Interop signature search", BeforePlugins, _ => Il2CppInteropSignatureFix.Install,
                when: _ => standalone),

            // Check player data while interop starts. The game owns registration,
            // including when async preloading is disabled.
            Optional(ConnectorIndex, BeforePlugins, _ => () => ConnectorResources.Start(ConnectorKey),
                when: _ => standalone),
            Optional("Single connector asset", PreLoader, scene =>
                ConnectorResources.Prepare(scene.Resolve(Connectors)), dependsOn: ConnectorIndex),

            Optional(Catalog, PreLoader, scene => Bind(scene.Resolve(Reader), StartupTranslations.PrepareCatalog)),

            Optional("Item translations", PreLoader, scene => Bind(scene.Resolve(Reader),
                scene.Resolve("Il2CppInventorySystem.Items.ItemTranslationReader"), StartupTranslations.PrepareItems),
                dependsOn: Catalog),

            Optional("Wind preload", PreLoader, scene => Bind(
                scene.Resolve("Il2CppNetworkSceneManagement.FacilityLoadingOperationBase"), FacilityLoading.Install),
                when: scene => scene.PreloadEnabled && scene.PreloadWind),

            Optional("Preloader uploads", PreLoader, _ => StartupLoading.PrepareUploads, when: CanTuneUploads),
            Optional("Resource preload", PreLoader, scene => scene.PrepareResources(
                "Il2Cpp.LauncherAssetScanProgressBar",
                Connectors,
                "Il2CppFastResources.FastResourcesDatabase"), when: CanPreload),
            Optional("Menu uploads", Loader, _ => StartupLoading.PrepareUploads, when: CanTuneUploads)
        );
    }

    private static bool CanPreload(StartupScenes scene) => scene.PreloadEnabled && scene.HasPreloaderMenu;
    private static bool CanTuneUploads(StartupScenes scene) => CanPreload(scene) && StartupLoading.CanTuneUploads;

    private static (nint Major, nint Minor, nint Revision) VersionFields() =>
        ResolveVersion(Class("GameCore.Version"), "Major", "Minor", "Revision");

    private static nint ModdedField() =>
        RequiredField(Class("CustomNetworkManager"), "Modded", BooleanType, readOnly: false);

    private static (nint Field, nint Element, nint Getter) ArgumentFields() =>
        ResolveArguments(Class("StartupArgs", "System.StartupArgs"),
            new("_argsCache", Getter: "get_Args"),
            new("Args", ReadOnly: true));
}
