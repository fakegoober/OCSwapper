using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace OCSwapper.Ui;

/// <summary>ImGui version of the docked selector: one combo and an edit button.</summary>
internal sealed class ImGuiSelector : Window
{
    private readonly Configuration _config;
    private readonly Action<string> _apply;
    private readonly Action _openEditor;

    public ImGuiSelector(Configuration config, Action<string> apply, Action openEditor)
        : base("OC Swapper##selector",
               ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings
               | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoFocusOnAppearing)
    {
        _config = config;
        _apply = apply;
        _openEditor = openEditor;
        IsOpen = true;
        RespectCloseHotkey = false;
        PositionCondition = ImGuiCond.Always;
    }

    public override bool DrawConditions()
    {
        if (_config.Mode != UiMode.ImGui || !CharacterPanel.TryGetDock(out var dock))
            return false;
        Position = dock;
        return true;
    }

    public override void Draw()
    {
        ImGui.SetNextItemWidth(160 * ImGuiHelpers.GlobalScale);
        using (var combo = ImRaii.Combo("##oc", _config.ActiveOc ?? "Choose OC"))
        {
            if (combo)
                foreach (var oc in _config.Ocs)
                    if (ImGui.Selectable(oc.Name, oc.Name == _config.ActiveOc))
                        _apply(oc.Name);
        }

        ImGui.SameLine();
        using (ImRaii.PushFont(UiBuilder.IconFont))
        {
            if (ImGui.Button(FontAwesomeIcon.Cog.ToIconString()))
                _openEditor();
        }
    }
}
