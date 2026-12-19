using System;
using System.Collections.Generic;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin.Ipc;

namespace OCSwapper.Integrations;

/// <summary>
/// Moodles over its public IPC. An OC links either a Moodles preset or a single moodle; the link is
/// stored as "p:&lt;guid&gt;" or "m:&lt;guid&gt;". Checked against Moodles 1.1.3.5.
/// </summary>
internal sealed class MoodlesLink
{
    public readonly record struct Entry(string Key, string Label);

    private const string PresetPrefix = "p:";
    private const string MoodlePrefix = "m:";

    private readonly ICallGateSubscriber<List<(Guid ID, uint IconID, string FullPath, string Title)>> _moodles;
    private readonly ICallGateSubscriber<List<(Guid ID, string FullPath)>> _presets;
    private readonly ICallGateSubscriber<Guid, nint, object> _applyPreset;
    private readonly ICallGateSubscriber<Guid, IPlayerCharacter, object> _removePreset;
    private readonly ICallGateSubscriber<Guid, nint, object> _applyMoodle;
    private readonly ICallGateSubscriber<List<Guid>, nint, object> _removeMoodles;

    public MoodlesLink()
    {
        var pi = Plugin.PluginInterface;
        _moodles = pi.GetIpcSubscriber<List<(Guid, uint, string, string)>>("Moodles.GetRegisteredMoodlesV2");
        _presets = pi.GetIpcSubscriber<List<(Guid, string)>>("Moodles.GetRegisteredProfilesV2");
        _applyPreset = pi.GetIpcSubscriber<Guid, nint, object>("Moodles.ApplyPresetByPtrV2");
        _removePreset = pi.GetIpcSubscriber<Guid, IPlayerCharacter, object>("Moodles.RemovePresetByPlayerV2");
        _applyMoodle = pi.GetIpcSubscriber<Guid, nint, object>("Moodles.AddOrUpdateMoodleByPtrV2");
        _removeMoodles = pi.GetIpcSubscriber<List<Guid>, nint, object>("Moodles.RemoveMoodlesByPtrV2");
    }

    /// <summary>Presets first, then single moodles, each labelled with its Moodles folder path.</summary>
    public List<Entry> GetEntries()
    {
        var result = new List<Entry>();
        try
        {
            foreach (var p in _presets.InvokeFunc())
                result.Add(new Entry(PresetPrefix + p.ID, $"Preset: {p.FullPath}"));
            foreach (var m in _moodles.InvokeFunc())
                result.Add(new Entry(MoodlePrefix + m.ID, string.IsNullOrEmpty(m.FullPath) ? m.Title : m.FullPath));
        }
        catch { /* Moodles missing. */ }
        return result;
    }

    /// <summary>Applies or removes a linked preset or moodle on the local player.</summary>
    /// <returns>An error message, or null on success.</returns>
    public string? Set(string key, bool apply)
    {
        var player = Plugin.ObjectTable.LocalPlayer;
        if (player == null)
            return "Moodles: not logged in.";
        if (key.Length <= 2 || !Guid.TryParse(key[2..], out var id))
            return $"Moodles: bad link \"{key}\".";

        try
        {
            switch (key[..2], apply)
            {
                case (PresetPrefix, true): _applyPreset.InvokeAction(id, player.Address); break;
                case (PresetPrefix, false): _removePreset.InvokeAction(id, player); break;
                case (MoodlePrefix, true): _applyMoodle.InvokeAction(id, player.Address); break;
                case (MoodlePrefix, false): _removeMoodles.InvokeAction([id], player.Address); break;
                default: return $"Moodles: bad link \"{key}\".";
            }
            return null;
        }
        catch (Exception e)
        {
            return $"Moodles not available: {e.Message}";
        }
    }
}
