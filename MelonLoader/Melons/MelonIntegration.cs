#if NET6_0_OR_GREATER
#nullable enable
using System;
using System.Collections.Generic;
using System.Reflection;

namespace MelonLoader;

/// <summary>Optional startup callback for mods that initialized successfully and remain registered.</summary>
public interface IPostMelonInitialization
{
    /// <summary>Called once after startup initialization and before Unity late initialization, even without integrations.</summary>
    void PostMelonInitialization();
}

/// <summary>Synchronous startup entry point for an optional integration.</summary>
public interface IMelonIntegration
{
    void Initialize(MelonIntegrationContext context);
}

/// <summary>Connect two live mods through their public interfaces or concrete types.</summary>
public interface IMelonIntegration<TOwner, TTarget> : IMelonIntegration
    where TOwner : class
    where TTarget : class
{
    void Initialize(TOwner owner, TTarget target, MelonIntegrationContext context);

    void IMelonIntegration.Initialize(MelonIntegrationContext context)
    {
        if (context.Owner is not TOwner owner || context.Provider is not TTarget target)
            throw new InvalidOperationException($"Expected {typeof(TOwner).FullName} and {typeof(TTarget).FullName}.");

        Initialize(owner, target, context);
    }
}

/// <summary>Endpoints and cleanup actions for a single integration.</summary>
public sealed class MelonIntegrationContext
{
    private readonly Stack<Action> _cleanup = new();
    private HarmonyLib.Harmony? _harmony;
    private bool _closed;

    internal MelonIntegrationContext(MelonBase owner, MelonBase? provider, Assembly providerAssembly)
        => (Owner, Provider, ProviderAssembly) = (owner, provider, providerAssembly);

    public MelonBase Owner { get; }
    /// <summary>The target mod, or null for a plain library.</summary>
    public MelonBase? Provider { get; }
    public Assembly ProviderAssembly { get; }

    /// <summary>Created on first use. Only patches made through this instance are removed on disconnection or setup failure.</summary>
    public HarmonyLib.Harmony HarmonyInstance
    {
        get
        {
            if (_closed)
                throw new ObjectDisposedException(nameof(MelonIntegrationContext));
            return _harmony ??= new($"MelonLoader.Integration.{Owner.GetType().Assembly.GetName().Name}." +
                $"{ProviderAssembly.GetName().Name}.{Guid.NewGuid():N}");
        }
    }

    /// <summary>Register an undo step. Steps run once in reverse order on failure or disconnection.</summary>
    public void OnCleanup(Action undo)
    {
        ArgumentNullException.ThrowIfNull(undo);
        if (_closed)
            throw new ObjectDisposedException(nameof(MelonIntegrationContext));
        _cleanup.Push(undo);
    }

    internal void Close(Action<Exception> error)
    {
        // An undo can unregister another endpoint. A nested close must finish the
        // remaining steps before that endpoint deinitializes, without replaying any.
        _closed = true;
        try
        {
            while (_cleanup.TryPop(out var undo))
            {
                try { undo(); }
                catch (Exception ex) { error(ex); }
            }
        }
        finally
        {
            // A nested close may already have removed this integration's patches.
            var harmony = _harmony;
            _harmony = null;
            try { harmony?.UnpatchSelf(); }
            catch (Exception ex) { error(ex); }
        }
    }
}
#endif
