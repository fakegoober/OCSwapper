using System.Collections;
using System.Reflection;

namespace OCSwapper.Integrations;

/// <summary>
/// Finds another loaded plugin's instance through Dalamud's internal PluginManager, the same way
/// ECommons' DalamudReflector does. Used only where a plugin has no IPC for what we need.
/// </summary>
internal static class PluginReflector
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

    public static object? GetPluginInstance(string internalName)
    {
        var dalamud = Plugin.PluginInterface.GetType().Assembly;
        var managerType = dalamud.GetType("Dalamud.Plugin.Internal.PluginManager", true)!;
        var manager = dalamud.GetType("Dalamud.Service`1", true)!
            .MakeGenericType(managerType)
            .GetMethod("Get")!
            .Invoke(null, null)!;

        var installed = (IList)managerType.GetProperty("InstalledPlugins")!.GetValue(manager)!;
        foreach (var local in installed)
        {
            var type = local.GetType();
            if ((string?)type.GetProperty("InternalName")?.GetValue(local) != internalName)
                continue;
            if (type.Name == "LocalDevPlugin")
                type = type.BaseType!;
            return type.GetField("instance", All)?.GetValue(local);
        }

        return null;
    }

    public static object? Get(object target, string member)
    {
        var type = target.GetType();
        return type.GetField(member, All)?.GetValue(target) ?? type.GetProperty(member, All)?.GetValue(target);
    }
}
