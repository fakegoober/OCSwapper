using System;
using System.Collections.Generic;
using Dalamud.Configuration;

namespace OCSwapper;

/// <summary>One OC and the things it switches. A null link means "leave that plugin alone".</summary>
[Serializable]
public class OcLink
{
    public string Name { get; set; } = "";
    public Guid? PenumbraCollection { get; set; }
    // every mod with a saved preset of this name gets it
    public string? ModPreset { get; set; }
    public string? GlamourerSet { get; set; }
    public Guid? CustomizeProfile { get; set; }
    public string? Moodles { get; set; }
}

public enum UiMode
{
    GameUi,
    ImGui,
}

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;
    public List<OcLink> Ocs { get; set; } = [];
    public string? ActiveOc { get; set; }
    public UiMode Mode { get; set; } = UiMode.GameUi;

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
