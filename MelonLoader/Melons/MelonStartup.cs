#if NET6_0_OR_GREATER
using System;
using System.Collections.Generic;

namespace MelonLoader;

internal static class MelonStartup
{
    private enum Phase { Waiting, Initializing, Integrating, Post, Running }

    // A mod can unregister and register the same instance during another mod's callback.
    internal readonly record struct Participant(MelonMod Mod, int Registration)
    {
        internal bool Current => Mod.Registered && Mod.RegistrationVersion == Registration;
    }

    private static Phase _phase;
    private static readonly List<Participant> Ready = new();
    private static readonly PriorityQueue<Participant, (int Priority, int Order)> Pending = new();
    private static int _order;

    internal static bool DeferInitialization(MelonMod mod)
    {
        if (_phase is Phase.Waiting or Phase.Running)
            return false;

        // OnApplicationStart invokes a fixed snapshot. Keep Register synchronous and
        // queue only initialization that would miss it or run during setup or post.
        Pending.Enqueue(new(mod, mod.RegistrationVersion), (mod.Priority, _order++));
        return true;
    }

    internal static void Initialized(MelonMod mod)
    {
        if (_phase == Phase.Initializing)
            Ready.Add(new(mod, mod.RegistrationVersion));
    }

    internal static void Run()
    {
        if (_phase != Phase.Waiting)
            return;

        _phase = Phase.Initializing;
        try
        {
            MelonEvents.OnApplicationStart.Invoke();
            Drain();

            // Freeze eligibility before any adapter code can register another mod.
            _phase = Phase.Integrating;
            if (Ready.Count != 0 && !MelonLaunchOptions.DisableIntegrations)
            {
                try { IntegrationLoader.Start(Ready); }
                catch (Exception ex) { MelonLogger.Error("Optional integration setup failed.", ex); }
            }

            _phase = Phase.Post;
            foreach (var entry in Ready)
            {
                if (!entry.Current || entry.Mod is not IPostMelonInitialization participant)
                    continue;
                try { participant.PostMelonInitialization(); }
                catch (Exception ex) { entry.Mod.LoggerInstance.Error(ex); }
            }
        }
        finally
        {
            Ready.Clear();
            _phase = Phase.Running;
            Drain();
        }
    }

    private static void Drain()
    {
        while (Pending.TryDequeue(out var entry, out _))
            if (entry.Current)
                entry.Mod.ScheduleInitialization();
    }
}
#endif
