using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading.Tasks;
using KamiToolKit.Core.Primitives;

namespace OCSwapper.Ui;

/// <summary>
/// Closes a native window, waits until the game has freed it, then opens it again. While that runs the
/// window is "busy": other code must not open or close it, or the two would race.
/// </summary>
internal static class AddonReopen
{
    private static readonly ConcurrentDictionary<NativeAddon, Task> Running = new();

    public static bool IsBusy(NativeAddon addon) => Running.ContainsKey(addon);

    /// <param name="failed">Runs if the window could not be reopened, to drop state meant for it.</param>
    public static void Start(NativeAddon addon, Action? failed = null)
    {
        if (IsBusy(addon))
            return;

        Running[addon] = Task.Run(async () =>
        {
            try
            {
                await addon.CloseAsync();
            }
            catch (Exception e)
            {
                Plugin.Log.Warning(e, $"Could not close {addon.InternalName} to rebuild it");
            }

            try
            {
                await addon.OpenAsync();
            }
            catch (Exception e)
            {
                Plugin.Log.Warning(e, $"Could not reopen {addon.InternalName}");
                failed?.Invoke();
            }
            finally
            {
                Running.TryRemove(addon, out _);
            }
        });
    }

    /// <summary>Waits for every reopen in flight, so nothing opens a window after unload.</summary>
    public static Task WaitAll() => Task.WhenAll(Running.Values.ToArray());
}
