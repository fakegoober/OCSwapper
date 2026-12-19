using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace OCSwapper.Integrations;

/// <summary>
/// saved mod setting presets. Penumbra's IPC can't list them, so this reads Mod.Presets by reflection
/// and hands each one back to Penumbra's own PresetApi, as temporary settings under our lock key.
/// checked against Penumbra 1.7.2.1.
/// </summary>
internal sealed class PenumbraPresets
{
    /// <summary>marks our temporary settings, so we only ever remove our own.</summary>
    public const int Key = 0x4F435300;

    private const string Source = "OC Swapper";

    private readonly record struct Found(string Directory, string ModName, string PresetName, object Data);

    public string Status { get; private set; } = "";

    private static (object Penumbra, object Services) GetPenumbra()
    {
        var penumbra = PluginReflector.GetPluginInstance("Penumbra") ?? throw new InvalidOperationException("Penumbra not loaded");
        return (penumbra, PluginReflector.Get(penumbra, "_services") ?? throw new MissingFieldException("Penumbra._services"));
    }

    private static object Service((object Penumbra, object Services) p, string type)
        => PluginReflector.ResolveService(p.Services, p.Penumbra.GetType().Assembly.GetType(type, true)!)
           ?? throw new MissingMemberException(type);

    private List<Found> ReadAll()
    {
        var result = new List<Found>();
        try
        {
            foreach (var mod in (IEnumerable)Service(GetPenumbra(), "Penumbra.Mods.Manager.ModManager"))
            {
                if (PluginReflector.Get(mod, "Presets") is not IEnumerable presets)
                    throw new MissingMemberException("Mod.Presets");
                foreach (var preset in presets)
                    result.Add(new Found(
                        (string)PluginReflector.Get(mod, "Identifier")!,
                        (string)PluginReflector.Get(mod, "Name")!,
                        (string)PluginReflector.Get(preset, "Name")!,
                        PluginReflector.Get(preset, "Data")!));
            }
            Status = "";
        }
        catch (Exception e)
        {
            Status = "Can't read Penumbra's presets.";
            Plugin.Log.Warning(e, "Could not read Penumbra mod presets");
        }
        return result;
    }

    /// <summary>preset names across all mods, with how many mods have each.</summary>
    public List<(string Name, int Mods)> GetNames()
        => [.. ReadAll()
            .GroupBy(f => f.PresetName, StringComparer.OrdinalIgnoreCase)
            .Select(g => (g.Key, g.Select(f => f.Directory).Distinct().Count()))
            .OrderBy(n => n.Key, StringComparer.OrdinalIgnoreCase)];

    /// <summary>applies every mod's preset of this name to the collection.</summary>
    /// <returns>an error message, or null. <paramref name="applied"/> counts the mods that took it.</returns>
    public string? Apply(Guid collection, string name, out int applied)
    {
        applied = 0;
        var found = ReadAll()
            .Where(f => string.Equals(f.PresetName, name, StringComparison.OrdinalIgnoreCase))
            .DistinctBy(f => f.Directory) // two presets of one name on a mod: the first wins
            .ToList();
        if (Status.Length > 0)
            return Status;
        if (found.Count == 0)
            return $"No mod has a preset named \"{name}\".";

        try
        {
            var api = Service(GetPenumbra(), "Penumbra.Api.Api.PresetApi");
            var apply = api.GetType().GetMethod("ApplyPreset", BindingFlags.Public | BindingFlags.Instance)
                        ?? throw new MissingMethodException("PresetApi.ApplyPreset");
            var temporary = Enum.ToObject(apply.GetParameters()[3].ParameterType, 0);
            var refused = new List<string>();
            foreach (var f in found)
            {
                var code = Convert.ToInt32(apply.Invoke(api,
                    [collection, (f.Directory, f.ModName), f.Data, temporary, Key, Source]));
                if (code is 0 or 1)
                    applied++;
                else
                    refused.Add(f.ModName);
            }
            return refused.Count == 0 ? null : $"Penumbra refused the preset for: {string.Join(", ", refused)}.";
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "Could not apply Penumbra mod presets");
            return "Penumbra changed internally; could not apply the presets.";
        }
    }
}
