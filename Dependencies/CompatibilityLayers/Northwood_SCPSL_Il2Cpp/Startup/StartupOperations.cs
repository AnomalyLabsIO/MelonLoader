using System;

namespace MelonLoader.CompatibilityLayers;

internal sealed partial class ScpslModule
{
    private static StartupFeature Required(string name, Func<Action> prepare, Func<bool> when = null) =>
        new(name, StartupPhase.BeforePlugins, true, _ => prepare(), when == null ? null : _ => when());

    private static StartupFeature Optional(string name, StartupPhase phase, Func<StartupScenes, Action> prepare,
        Func<StartupScenes, bool> when = null, string dependsOn = null) =>
        new(name, phase, false, prepare, when, dependsOn);

    private static Func<Action> Prepare<T>(Func<T> resolve, Action<T> apply) => () => Bind(resolve(), apply);
    private static Action Bind<T>(T value, Action<T> apply) => () => apply(value);
    private static Action Bind<T, U>(T first, U second, Action<T, U> apply) => () => apply(first, second);

    private void PublishVersion((nint Major, nint Minor, nint Revision) version)
    {
        if (!SetGameVersion(version))
            throw new InvalidOperationException("Game version unavailable.");
    }

    private static nint Class(params string[] names) => FindClass(false, names);
    private static nint OptionalClass(params string[] names) => FindClass(true, names);

    private static nint RequiredField(nint owner, string field, int type, bool readOnly) =>
        FindStaticField(owner, field, type, readOnly) ?? throw new MissingFieldException(field);

    private static (nint, nint, nint) ResolveVersion(nint owner, string major, string minor, string revision)
    {
        nint Component(string field) => RequiredField(owner, field, ByteType, readOnly: true);
        return (Component(major), Component(minor), Component(revision));
    }

    private readonly record struct ArgumentSource(string Field, string Getter = null, bool ReadOnly = false);

    private static (nint, nint, nint) ResolveArguments(nint owner, params ArgumentSource[] sources)
    {
        foreach (var source in sources)
        {
            // Only an absent field permits fallback. Incompatible field flags,
            // array elements, or getters must stop preflight immediately.
            if (FindStaticField(owner, source.Field, SzArrayType, source.ReadOnly) is not nint field)
                continue;
            var binding = BindArguments(field, source.Getter);
            MelonDebug.Msg($"SCP:SL argument source: {source.Field}.");
            return binding;
        }
        throw new MissingFieldException("No supported startup argument source.");
    }
}
