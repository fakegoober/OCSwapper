using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Dalamud.Plugin.Ipc;

namespace OCSwapper.Integrations;

/// <summary>
/// Glamourer has no IPC for choosing which automation set is enabled, so this reaches its
/// AutoDesignManager by reflection and calls SetState, exactly what ticking the set's checkbox in
/// Glamourer's Automation tab does (the set for the same character is turned off and the change is
/// saved). Reapplying uses the public RevertToAutomation IPC.
/// Checked against Glamourer 1.7.1.3: Glamourer._services (Luna ServiceManager),
/// AutoDesignManager.SetState(int, bool), AutoDesignSet.Name / Enabled / Identifiers.
/// </summary>
internal sealed class GlamourerLink
{
    public readonly record struct AutomationSet(int Index, string Name, IReadOnlyList<string> Characters, bool Enabled);

    // ApplyFlag.Equipment | ApplyFlag.Customization.
    private const ulong ApplyFlags = 2 | 4;

    private readonly ICallGateSubscriber<int, uint, ulong, int> _revertToAutomation;

    public GlamourerLink()
    {
        _revertToAutomation = Plugin.PluginInterface
            .GetIpcSubscriber<int, uint, ulong, int>("Glamourer.RevertToAutomation.V2");
    }

    public string Status { get; private set; } = "Not checked";

    private object? GetManager()
    {
        try
        {
            var glamourer = PluginReflector.GetPluginInstance("Glamourer");
            if (glamourer == null)
            {
                Status = "Glamourer not loaded";
                return null;
            }

            var services = PluginReflector.Get(glamourer, "_services")
                           ?? throw new MissingFieldException("Glamourer._services");
            var managerType = glamourer.GetType().Assembly.GetType("Glamourer.Automation.AutoDesignManager", true)!;
            var manager = ResolveService(services, managerType);
            Status = manager != null ? "Glamourer connected" : "Glamourer automation not found";
            return manager;
        }
        catch (Exception e)
        {
            Status = "Glamourer changed internally; automation switching unavailable";
            Plugin.Log.Warning(e, "Could not reach Glamourer's AutoDesignManager");
            return null;
        }
    }

    /// <summary>
    /// Gets a service from Luna's ServiceManager. Its API has changed between versions, so this tries,
    /// in order: the built ServiceProvider (IServiceProvider.GetService(Type)), the generic
    /// GetService&lt;T&gt;(), and an older GetService(Type).
    /// </summary>
    private static object? ResolveService(object services, Type serviceType)
    {
        if (PluginReflector.Get(services, "Provider") is IServiceProvider provider
            && provider.GetService(serviceType) is { } fromProvider)
            return fromProvider;

        foreach (var method in services.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance))
        {
            if (method.Name != "GetService")
                continue;
            var parameters = method.GetParameters();
            if (method.IsGenericMethodDefinition && parameters.Length == 0)
                return method.MakeGenericMethod(serviceType).Invoke(services, null);
            if (!method.IsGenericMethod && parameters.Length == 1 && parameters[0].ParameterType == typeof(Type))
                return method.Invoke(services, [serviceType]);
        }

        throw new MissingMethodException("No usable GetService on Glamourer's ServiceManager");
    }

    public List<AutomationSet> GetSets()
    {
        var result = new List<AutomationSet>();
        var manager = GetManager();
        if (manager is not IEnumerable sets)
            return result;

        try
        {
            var index = 0;
            foreach (var set in sets)
            {
                var name = (string?)PluginReflector.Get(set, "Name") ?? $"Set {index + 1}";
                var enabled = (bool)(PluginReflector.Get(set, "Enabled") ?? false);
                var characters = new List<string>();
                if (PluginReflector.Get(set, "Identifiers") is IEnumerable ids)
                    foreach (var id in ids)
                        characters.Add(PluginReflector.Get(id, "PlayerName")?.ToString() ?? id.ToString() ?? "?");
                result.Add(new AutomationSet(index++, name, characters, enabled));
            }
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "Could not read Glamourer automation sets");
        }

        return result;
    }

    /// <summary>
    /// Enables the automation set with this name. If several sets share the name, the one bound to
    /// the logged-in character wins.
    /// </summary>
    /// <returns>An error message, or null on success. <paramref name="changed"/> is false when the set was already on.</returns>
    public string? EnableSet(string name, string? playerName, out bool changed)
    {
        changed = false;
        var manager = GetManager();
        if (manager == null)
            return Status;

        var sets = GetSets();
        var match = sets.Find(s => s.Name == name && playerName != null && s.Characters.Contains(playerName, StringComparer.OrdinalIgnoreCase));
        if (match.Name == null)
            match = sets.Find(s => s.Name == name);
        if (match.Name == null)
            return $"No Glamourer automation set named \"{name}\".";
        if (match.Enabled)
            return null;

        try
        {
            var setState = manager.GetType().GetMethod("SetState", BindingFlags.Public | BindingFlags.Instance,
                               [typeof(int), typeof(bool)])
                           ?? throw new MissingMethodException("AutoDesignManager.SetState(int, bool)");
            // Glamourer applies the newly enabled set to the character by itself.
            setState.Invoke(manager, [match.Index, true]);
            changed = true;
            return null;
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "Glamourer SetState failed");
            return "Glamourer changed internally; could not switch the automation set.";
        }
    }

    public void ReapplyAutomation()
    {
        try { _revertToAutomation.InvokeFunc(0, 0, ApplyFlags); }
        catch { /* Glamourer missing. */ }
    }
}
