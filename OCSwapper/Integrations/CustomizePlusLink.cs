using System;
using System.Collections.Generic;
using Dalamud.Plugin.Ipc;

namespace OCSwapper.Integrations;

/// <summary>Customize+ over its public IPC: lists profiles and turns them on or off.</summary>
internal sealed class CustomizePlusLink
{
    public readonly record struct Profile(Guid Id, string Name, bool Enabled);

    private readonly ICallGateSubscriber<IList<(Guid UniqueId, string Name, string VirtualPath,
        List<(string Name, ushort WorldId, byte CharacterType, ushort CharacterSubType)> Characters,
        int Priority, bool IsEnabled)>> _getList;
    private readonly ICallGateSubscriber<Guid, int> _enable;
    private readonly ICallGateSubscriber<Guid, int> _disable;

    public CustomizePlusLink()
    {
        var pi = Plugin.PluginInterface;
        _getList = pi.GetIpcSubscriber<IList<(Guid, string, string,
            List<(string, ushort, byte, ushort)>, int, bool)>>("CustomizePlus.Profile.GetList");
        _enable = pi.GetIpcSubscriber<Guid, int>("CustomizePlus.Profile.EnableByUniqueId");
        _disable = pi.GetIpcSubscriber<Guid, int>("CustomizePlus.Profile.DisableByUniqueId");
    }

    public List<Profile> GetProfiles()
    {
        var result = new List<Profile>();
        try
        {
            foreach (var p in _getList.InvokeFunc())
                result.Add(new Profile(p.UniqueId, p.Name, p.IsEnabled));
        }
        catch { /* Customize+ missing. */ }
        return result;
    }

    /// <returns>An error message, or null on success.</returns>
    public string? SetEnabled(Guid id, bool enabled)
    {
        try
        {
            var code = enabled ? _enable.InvokeFunc(id) : _disable.InvokeFunc(id);
            return code == 0 ? null : $"Customize+ returned code {code} for profile {id}.";
        }
        catch (Exception e)
        {
            return $"Customize+ not available: {e.Message}";
        }
    }
}
