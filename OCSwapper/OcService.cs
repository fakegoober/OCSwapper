using System.Collections.Generic;
using System.Linq;
using OCSwapper.Integrations;

namespace OCSwapper;

/// <summary>Applies an OC: Penumbra collection, Glamourer automation set, Customize+ profile and Moodles.</summary>
internal sealed class OcService
{
    private readonly Configuration _config;

    public PenumbraLink Penumbra { get; } = new();
    public GlamourerLink Glamourer { get; } = new();
    public CustomizePlusLink CustomizePlus { get; } = new();
    public MoodlesLink Moodles { get; } = new();
    public PenumbraPresets Presets { get; } = new();

    public OcService(Configuration config) => _config = config;

    public readonly record struct PluginStatus(string Letter, string Plugin, bool Connected);

    private static bool IsLoaded(string internalName)
        => Plugin.PluginInterface.InstalledPlugins.Any(p => p.InternalName == internalName && p.IsLoaded);

    /// <summary>Whether each plugin OC Swapper drives is loaded.</summary>
    public static List<PluginStatus> GetStatus() =>
    [
        new("P", "Penumbra", IsLoaded("Penumbra")),
        new("G", "Glamourer", IsLoaded("Glamourer")),
        new("C", "Customize+", IsLoaded("CustomizePlus")),
        new("M", "Moodles", IsLoaded("Moodles")),
    ];

    public OcLink? Find(string name)
        => _config.Ocs.FirstOrDefault(o => string.Equals(o.Name, name, System.StringComparison.OrdinalIgnoreCase));

    /// <summary>takes our temporary mod settings off again. must run on the framework thread.</summary>
    public void RemovePresets()
    {
        if (Penumbra.RemoveTemporary(PenumbraPresets.Key))
            Penumbra.RedrawSelf();
    }

    /// <summary>Applies an OC. Must run on the framework thread.</summary>
    /// <param name="forceRedraw">Redraw even when nothing changed, to finish a character left half drawn.</param>
    /// <returns>Problems met along the way; empty when everything switched.</returns>
    public List<string> Apply(OcLink oc, bool forceRedraw = false)
    {
        var problems = new List<string>();
        void Note(string? problem)
        {
            if (problem != null)
                problems.Add(problem);
        }

        var collectionChanged = false;
        if (oc.PenumbraCollection is { } collection)
            Note(Penumbra.SetYourself(collection, out collectionChanged));

        // the last OC's presets come off first, so they don't carry over
        var presetsChanged = Penumbra.RemoveTemporary(PenumbraPresets.Key);
        if (!string.IsNullOrEmpty(oc.ModPreset))
        {
            if ((oc.PenumbraCollection ?? Penumbra.GetOwn()) is { } target)
            {
                Note(Presets.Apply(target, oc.ModPreset, out var applied));
                presetsChanged |= applied > 0;
            }
            else
            {
                Note("No Penumbra collection to put the presets on.");
            }
        }

        var setChanged = false;
        if (!string.IsNullOrEmpty(oc.GlamourerSet))
            Note(Glamourer.EnableSet(oc.GlamourerSet, Plugin.ObjectTable.LocalPlayer?.Name.TextValue, out setChanged));

        // Turn off the C+ profiles that belong to other OCs, then turn this one's on.
        var others = _config.Ocs
            .Where(o => o != oc && o.CustomizeProfile is { } id && id != oc.CustomizeProfile)
            .Select(o => o.CustomizeProfile!.Value)
            .Distinct();
        if (oc.CustomizeProfile != null)
        {
            foreach (var id in others)
                Note(CustomizePlus.SetEnabled(id, false));
            Note(CustomizePlus.SetEnabled(oc.CustomizeProfile.Value, true));
        }

        // Same for Moodles: take off what other OCs put on, then apply this OC's.
        if (!string.IsNullOrEmpty(oc.Moodles))
        {
            foreach (var key in _config.Ocs
                         .Where(o => o != oc && !string.IsNullOrEmpty(o.Moodles) && o.Moodles != oc.Moodles)
                         .Select(o => o.Moodles!)
                         .Distinct())
                Note(Moodles.Set(key, false));
            Note(Moodles.Set(oc.Moodles, true));
        }

        // Every redraw reloads the whole character, and overlapping ones leave textures unloaded, so
        // only add what the plugins don't already do: Glamourer applies a newly enabled set itself and
        // reapplies after a collection change. Reapply when the set was already on (picking the same OC
        // again resets manual Glamourer edits), and redraw only when the collection changed.
        if (!string.IsNullOrEmpty(oc.GlamourerSet) && !setChanged)
            Glamourer.ReapplyAutomation();
        if (collectionChanged || presetsChanged || forceRedraw)
            Penumbra.RedrawSelf();

        _config.ActiveOc = oc.Name;
        _config.Save();
        return problems;
    }
}
