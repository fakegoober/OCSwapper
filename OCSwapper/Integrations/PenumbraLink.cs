using System;
using System.Collections.Generic;
using Dalamud.Plugin.Ipc;

namespace OCSwapper.Integrations;

/// <summary>Penumbra over its public IPC: switches the "Yourself" collection and redraws.</summary>
internal sealed class PenumbraLink
{
    private const byte CollectionTypeYourself = 0;
    private const int RedrawNormal = 0;

    private readonly ICallGateSubscriber<Dictionary<Guid, string>> _collections;
    private readonly ICallGateSubscriber<byte, (Guid, string)?> _getCollection;
    private readonly ICallGateSubscriber<byte, Guid?, bool, bool, (int, (Guid, string)?)> _setCollection;
    private readonly ICallGateSubscriber<int, int, object> _redraw;
    private readonly ICallGateSubscriber<int, (bool, bool, (Guid, string))> _collectionForObject;
    private readonly ICallGateSubscriber<Guid, int, int> _removeTemporary;

    public PenumbraLink()
    {
        var pi = Plugin.PluginInterface;
        _collections = pi.GetIpcSubscriber<Dictionary<Guid, string>>("Penumbra.GetCollections.V5");
        _getCollection = pi.GetIpcSubscriber<byte, (Guid, string)?>("Penumbra.GetCollection");
        _setCollection = pi.GetIpcSubscriber<byte, Guid?, bool, bool, (int, (Guid, string)?)>("Penumbra.SetCollection");
        _redraw = pi.GetIpcSubscriber<int, int, object>("Penumbra.RedrawObject.V5");
        _collectionForObject = pi.GetIpcSubscriber<int, (bool, bool, (Guid, string))>("Penumbra.GetCollectionForObject.V5");
        _removeTemporary = pi.GetIpcSubscriber<Guid, int, int>("Penumbra.RemoveAllTemporaryModSettings.V5");
    }

    public Dictionary<Guid, string> GetCollections()
    {
        try { return _collections.InvokeFunc(); }
        catch { return []; }
    }

    public Guid? GetYourself()
    {
        try { return _getCollection.InvokeFunc(CollectionTypeYourself)?.Item1; }
        catch { return null; }
    }

    /// <returns>An error message, or null on success. <paramref name="changed"/> is false when it was already set.</returns>
    public string? SetYourself(Guid collection, out bool changed)
    {
        changed = false;
        try
        {
            var (code, _) = _setCollection.InvokeFunc(CollectionTypeYourself, collection, true, false);
            // 0 = Success, 1 = NothingChanged.
            changed = code == 0;
            return code is 0 or 1 ? null : $"Penumbra refused the collection (code {code}).";
        }
        catch (Exception e)
        {
            return $"Penumbra not available: {e.Message}";
        }
    }

    /// <summary>the collection the player's own character is using.</summary>
    public Guid? GetOwn()
    {
        try
        {
            var (valid, _, collection) = _collectionForObject.InvokeFunc(0);
            return valid ? collection.Item1 : null;
        }
        catch { return null; }
    }

    /// <summary>drops temporary settings we set earlier, in any collection. true if there were some.</summary>
    public bool RemoveTemporary(int key)
    {
        var removed = false;
        foreach (var id in GetCollections().Keys)
        {
            try { removed |= _removeTemporary.InvokeFunc(id, key) == 0; }
            catch { /* Penumbra missing. */ }
        }
        return removed;
    }

    public void RedrawSelf()
    {
        try { _redraw.InvokeAction(0, RedrawNormal); }
        catch { /* Penumbra missing: nothing to redraw with. */ }
    }
}
