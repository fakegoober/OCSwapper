using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace OCSwapper.Ui;

/// <summary>ImGui version of the editor: the same fields as the game-UI one.</summary>
internal sealed class ImGuiEditor : Window
{
    private readonly Configuration _config;
    private readonly OcService _service;
    private readonly Action<string?> _changed;
    private readonly Action _useGameUi;

    private OcLink? _editing;
    private string _name = "";
    private string _status = "";
    private List<Choice> _collections = [];
    private List<Choice> _presets = [];
    private List<Choice> _sets = [];
    private List<Choice> _profiles = [];
    private List<Choice> _moodles = [];
    private string _preset = Choice.None;
    private string _collection = Choice.None, _set = Choice.None, _profile = Choice.None, _moodle = Choice.None;

    public ImGuiEditor(Configuration config, OcService service, Action<string?> changed, Action useGameUi)
        : base("OC Swapper##editor", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse)
    {
        _config = config;
        _service = service;
        _changed = changed;
        _useGameUi = useGameUi;
    }

    public override void OnOpen()
    {
        _collections = [Choice.DontChange, .. _service.Penumbra.GetCollections()
            .OrderBy(c => c.Value).Select(c => new Choice(c.Value, c.Key.ToString()))];
        _presets = [Choice.DontChange, .. _service.Presets.GetNames()
            .Select(p => new Choice(Choice.PresetLabel(p.Name, p.Mods), p.Name))];
        _sets = [Choice.DontChange, .. _service.Glamourer.GetSets()
            .Select(s => s.Name).Distinct().OrderBy(n => n).Select(n => new Choice(n, n))];
        _profiles = [Choice.DontChange, .. _service.CustomizePlus.GetProfiles()
            .OrderBy(p => p.Name).Select(p => new Choice(p.Name, p.Id.ToString()))];
        _moodles = [Choice.DontChange, .. _service.Moodles.GetEntries().Select(e => new Choice(e.Label, e.Key))];
        _status = _sets.Count == 1 ? _service.Glamourer.Status : "";
        Load(_config.Ocs.FirstOrDefault(o => o.Name == _config.ActiveOc) ?? _config.Ocs.FirstOrDefault());
    }

    private void Load(OcLink? oc)
    {
        _editing = oc;
        _name = oc?.Name ?? "";
        _collection = oc?.PenumbraCollection?.ToString() ?? Choice.None;
        _preset = oc?.ModPreset ?? Choice.None;
        _set = oc?.GlamourerSet ?? Choice.None;
        _profile = oc?.CustomizeProfile?.ToString() ?? Choice.None;
        _moodle = oc?.Moodles ?? Choice.None;
    }

    public override void Draw()
    {
        const float fieldWidth = 220;
        var scale = ImGuiHelpers.GlobalScale;

        ImGui.SetNextItemWidth(fieldWidth * scale);
        using (var combo = ImRaii.Combo("##oc", _editing?.Name ?? "No OCs yet"))
        {
            if (combo)
                foreach (var oc in _config.Ocs)
                    if (ImGui.Selectable(oc.Name, oc == _editing))
                        Load(oc);
        }
        ImGui.SameLine();
        if (ImGui.Button("New"))
            New();
        ImGui.SameLine();
        using (ImRaii.Disabled(_editing == null))
        {
            if (ImGui.Button("Delete"))
                Delete();
        }

        using (ImRaii.Disabled(_editing == null))
        {
            ImGui.Separator();
            ImGui.SetNextItemWidth(fieldWidth * scale);
            ImGui.InputText("Name", ref _name, 32);
            Pick("Penumbra", _collections, ref _collection, fieldWidth * scale);
            Pick("Preset", _presets, ref _preset, fieldWidth * scale);
            Pick("Glamourer", _sets, ref _set, fieldWidth * scale);
            Pick("Customize+", _profiles, ref _profile, fieldWidth * scale);
            Pick("Moodles", _moodles, ref _moodle, fieldWidth * scale);

            if (ImGui.Button("Save"))
                Save();
        }
        ImGui.SameLine();
        if (ImGui.SmallButton("Game UI"))
            _useGameUi();

        if (_status.Length > 0)
            ImGui.TextDisabled(_status);
    }

    private static void Pick(string label, List<Choice> choices, ref string key, float width)
    {
        var current = key;
        var shown = choices.FirstOrDefault(c => c.Key == current)?.Label ?? $"(missing) {current}";
        ImGui.SetNextItemWidth(width);
        using var combo = ImRaii.Combo(label, shown);
        if (!combo)
            return;
        foreach (var c in choices)
            if (ImGui.Selectable(c.Label, c.Key == current))
                key = c.Key;
    }

    private void Save()
    {
        var name = _name.Trim();
        if (_editing == null)
            return;
        if (name.Length == 0)
        {
            _status = "The OC needs a name.";
            return;
        }
        if (_config.Ocs.Any(o => o != _editing && string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            _status = $"There is already an OC called {name}.";
            return;
        }

        if (_config.ActiveOc == _editing.Name)
            _config.ActiveOc = name;
        _editing.Name = name;
        _editing.PenumbraCollection = Guid.TryParse(_collection, out var c) ? c : null;
        _editing.ModPreset = _preset.Length > 0 ? _preset : null;
        _editing.GlamourerSet = _set.Length > 0 ? _set : null;
        _editing.CustomizeProfile = Guid.TryParse(_profile, out var p) ? p : null;
        _editing.Moodles = _moodle.Length > 0 ? _moodle : null;
        _config.Save();
        _status = $"Saved {name}.";
        _changed(null);
    }

    private void New()
    {
        var name = "New OC";
        for (var i = 2; _config.Ocs.Any(o => o.Name == name); i++)
            name = $"New OC {i}";
        var oc = new OcLink { Name = name };
        _config.Ocs.Add(oc);
        _config.Save();
        Load(oc);
        _status = "Name it, pick its links, then Save.";
        _changed(null);
    }

    private void Delete()
    {
        if (_editing == null)
            return;
        var name = _editing.Name;
        _config.Ocs.Remove(_editing);
        if (_config.ActiveOc == name)
            _config.ActiveOc = null;
        _config.Save();
        Load(_config.Ocs.FirstOrDefault());
        _status = $"Deleted {name}.";
        _changed(null);
    }
}
