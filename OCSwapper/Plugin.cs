using System;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using KamiToolKit;
using OCSwapper.Ui;

namespace OCSwapper;

public sealed class Plugin : IAsyncDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IObjectTable ObjectTable { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static IChatGui Chat { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private const string Command = "/ocs";

    private Configuration _config = null!;
    private OcService _service = null!;
    private CharacterInline _inline = null!;
    private EditorAddon _editor = null!;
    private readonly WindowSystem _windows = new("OCSwapper");
    private ImGuiSelector _imSelector = null!;
    private ImGuiEditor _imEditor = null!;
    private volatile bool _disposed;

    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        await KamiToolKitLibrary.InitializeAsync(PluginInterface, "OC Swapper");

        _config = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        _service = new OcService(_config);

        _inline = new CharacterInline(_config, ApplyByName, OpenEditor);
        _editor = new EditorAddon(_config, _service, OnChanged, () => SetMode(UiMode.ImGui))
        {
            InternalName = "OCSwapperEditor",
            Title = "OC Swapper",
            Subtitle = "",
            Size = new Vector2(316, 358),
        };

        _imSelector = new ImGuiSelector(_config, ApplyByName, OpenEditor);
        _imEditor = new ImGuiEditor(_config, _service, OnChanged, () => SetMode(UiMode.GameUi));
        _windows.AddWindow(_imSelector);
        _windows.AddWindow(_imEditor);
        PluginInterface.UiBuilder.Draw += _windows.Draw;
        Framework.Update += OnFrameworkUpdate;
        ClientState.Login += OnLogin;
        // presets are temporary and came off at unload, so a reload puts them back
        if (ClientState.IsLoggedIn && _config.ActiveOc is { } active && _service.Find(active)?.ModPreset != null)
            OnLogin();

        if (_config.Mode == UiMode.GameUi)
            await Framework.RunOnFrameworkThread(() => _inline.Enable());

        CommandManager.AddHandler(Command, new CommandInfo(OnCommand)
        {
            HelpMessage = "Open OC Swapper. /ocs <name> swaps to that OC. /ocs gui switches the selector between the Character window and an ImGui panel beside it.",
        });
        PluginInterface.UiBuilder.OpenConfigUi += OpenEditor;
        PluginInterface.UiBuilder.OpenMainUi += OpenEditor;
    }

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        PluginInterface.UiBuilder.OpenConfigUi -= OpenEditor;
        PluginInterface.UiBuilder.OpenMainUi -= OpenEditor;
        Framework.Update -= OnFrameworkUpdate;
        ClientState.Login -= OnLogin;
        PluginInterface.UiBuilder.Draw -= _windows.Draw;
        _windows.RemoveAllWindows();
        CommandManager.RemoveHandler(Command);

        // A load that failed part-way leaves some of these unset.
        if (_service != null)
            await Framework.RunOnFrameworkThread(_service.RemovePresets);
        await AddonReopen.WaitAll();
        if (_inline != null)
            await Framework.RunOnFrameworkThread(_inline.Dispose);

        // The await above resumes on the main thread, where KTK's addon CloseAsync throws
        // ("On main thread!"), so the rest of the disposal runs on a pool thread.
        await Task.Run(async () =>
        {
            if (_editor != null)
                await _editor.DisposeAsync();
            await KamiToolKitLibrary.DisposeAsync();
        });
    }

    /// <summary>Runs on the next framework tick, unless the plugin has been unloaded by then.</summary>
    private void Later(Action action)
        => Framework.RunOnTick(() =>
        {
            if (!_disposed)
                action();
        });

    // Open and close only when the window isn't being rebuilt, which would race the rebuild.
    private static void OpenWindow(KamiToolKit.Core.Primitives.NativeAddon addon)
    {
        if (!addon.IsOpen && !AddonReopen.IsBusy(addon))
            addon.Open();
    }

    private static void CloseWindow(KamiToolKit.Core.Primitives.NativeAddon addon)
    {
        if (addon.IsOpen && !AddonReopen.IsBusy(addon))
            addon.Close();
    }

    private void OpenEditor()
        => Later(() =>
        {
            if (_config.Mode == UiMode.ImGui)
                _imEditor.IsOpen = true;
            else
                OpenWindow(_editor);
        });

    /// <summary>
    /// Switches between the game-UI and ImGui styles. The editor moves across when it is open, or always
    /// when <paramref name="openEditor"/> is set (the editor's own switch button).
    /// </summary>
    private void SetMode(UiMode mode, bool openEditor = true)
        => Later(() =>
        {
            var editorOpen = openEditor || _editor.IsOpen || _imEditor.IsOpen;
            _config.Mode = mode;
            _config.Save();

            if (mode == UiMode.ImGui)
            {
                _inline.Disable();
                CloseWindow(_editor);
                _imEditor.IsOpen = editorOpen;
            }
            else
            {
                _imEditor.IsOpen = false;
                _inline.Enable();
                if (editorOpen)
                    OpenWindow(_editor);
            }
        });

    /// <summary>/ocs gui: the selector moves between the Character window and the ImGui panel beside it.</summary>
    private void ToggleSelectorPlace()
    {
        var next = _config.Mode == UiMode.GameUi ? UiMode.ImGui : UiMode.GameUi;
        SetMode(next, openEditor: false);
        Chat.Print(next == UiMode.GameUi
            ? "[OC Swapper] Selector is now inside the Character window."
            : "[OC Swapper] Selector is now an ImGui panel beside the Character window.");
    }

    private void OnChanged(string? status) => Later(_inline.Refresh);

#if DEBUG
    /// <summary>for ui-sweep: "debug pages" writes every page and its window to the log, "debug page name" opens one, "debug page none" closes them</summary>
    private bool DebugPage(string args)
    {
        if (args == "debug pages") Log.Information("ui-pages {\"Editor\":\"editor\"}");
        else if (args.StartsWith("debug page ", StringComparison.Ordinal)) _imEditor.IsOpen = args != "debug page none";
        else return false;
        return true;
    }
#endif

    private void OnCommand(string command, string args)
    {
        var name = args.Trim();
#if DEBUG
        if (DebugPage(name)) return;
#endif
        if (name.Length == 0)
            OpenEditor();
        else if (name.Equals("gui", StringComparison.OrdinalIgnoreCase))
            ToggleSelectorPlace();
        else
            ApplyByName(name);
    }

    /// <summary>
    /// Queues a swap. Quick repeated picks collapse into one swap to the last pick, which runs once the
    /// character has finished loading and at least <see cref="SwapSpacing"/> after the previous swap:
    /// a swap that starts while the last one is still loading leaves some textures unloaded.
    /// </summary>
    private void ApplyByName(string name) => Later(() => QueueSwap(name));

    private void QueueSwap(string name)
    {
        var oc = _service.Find(name);
        if (oc == null)
        {
            Chat.PrintError($"[OC Swapper] No OC called \"{name}\". Use /ocs to add one.");
            return;
        }

        // Kept by name and looked up again when it runs, so a rename or delete in between is seen.
        _pending = oc.Name;
        _requestedAt = DateTime.UtcNow;
    }

    private static readonly TimeSpan SwapDelay = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan SwapSpacing = TimeSpan.FromMilliseconds(1500);
    // If the character never reports loaded (hidden, cutscene), swap anyway after this long.
    private static readonly TimeSpan LoadWaitLimit = TimeSpan.FromSeconds(10);
    private string? _pending;
    private DateTime _requestedAt;
    private DateTime _nextSwapAllowed;

    // After login the other plugins apply the saved state while the character is still spawning, which
    // can leave it half drawn. Once it has loaded and settled, the active OC is applied again with a redraw.
    private static readonly TimeSpan LoginSettle = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan LoginWaitLimit = TimeSpan.FromSeconds(60);
    private DateTime? _loginAt;
    private DateTime? _loginLoadedAt;

    private void OnLogin()
    {
        _loginAt = DateTime.UtcNow;
        _loginLoadedAt = null;
    }

    private void ReapplyAfterLogin(DateTime now)
    {
        if (now - _loginAt!.Value > LoginWaitLimit)
        {
            _loginAt = null;
            return;
        }
        if (!LocalPlayerLoaded())
        {
            _loginLoadedAt = null;
            return;
        }
        _loginLoadedAt ??= now;
        if (now - _loginLoadedAt.Value < LoginSettle || now < _nextSwapAllowed)
            return;

        _loginAt = null;
        // A pick made during login wins over the saved OC.
        if (_pending != null || _config.ActiveOc is not { } name || _service.Find(name) is not { } oc)
            return;
        _nextSwapAllowed = now + SwapSpacing;
        foreach (var problem in _service.Apply(oc, forceRedraw: true))
            Chat.PrintError($"[OC Swapper] {problem}");
        _inline.Refresh();
    }

    private void OnFrameworkUpdate(IFramework framework)
    {
        if (_loginAt != null)
            ReapplyAfterLogin(DateTime.UtcNow);
        if (_pending == null)
            return;
        var now = DateTime.UtcNow;
        if (now - _requestedAt < SwapDelay || now < _nextSwapAllowed)
            return;
        if (ObjectTable.LocalPlayer == null)
        {
            // Logged out or between characters: forget the pick rather than apply it at a later login.
            if (now - _requestedAt >= LoadWaitLimit)
                _pending = null;
            return;
        }
        if (!LocalPlayerLoaded() && now - _requestedAt < LoadWaitLimit)
            return;

        var oc = _service.Find(_pending);
        _pending = null;
        if (oc == null)
            return;
        _nextSwapAllowed = now + SwapSpacing;
        Swap(oc);
    }

    private static unsafe bool LocalPlayerLoaded()
    {
        var player = ObjectTable.LocalPlayer;
        if (player == null)
            return false;
        var gameObject = (FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject*)player.Address;
        return gameObject->DrawObject != null && gameObject->IsReadyToDraw() && gameObject->RenderFlags == 0;
    }

    private void Swap(OcLink oc)
    {
        var problems = _service.Apply(oc);
        if (problems.Count == 0)
            Chat.Print($"[OC Swapper] Swapped to {oc.Name}.");
        else
            foreach (var problem in problems)
                Chat.PrintError($"[OC Swapper] {problem}");
        _inline.Refresh();
    }
}
