using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit.Core.Primitives;
using KamiToolKit.UI.Nodes;
using KamiToolKit.UI.Nodes.Components;

namespace OCSwapper.Ui;

/// <summary>
/// Native editor: pick an OC (or make one), name it, and link a Penumbra collection, a Glamourer
/// automation set, a Customize+ profile and Moodles to it.
/// </summary>
internal sealed unsafe class EditorAddon : NativeAddon
{
    // Layout, in the style of the game's Character window: underlined section headers, rows indented
    // under them, a separator line, then the buttons. Everything is relative to the content origin.
    private const float ContentWidth = 300;
    private const float Margin = 10;
    private const float LabelWidth = 82;
    private const float FieldWidth = ContentWidth - 2 * Margin - LabelWidth;
    private const float RowHeight = 28;
    private const float ButtonWidth = 64;
    private const float ButtonGap = 4;
    private const float BottomPadding = 12;

    private readonly Configuration _config;
    private readonly OcService _service;
    private readonly Action<string?> _changed;
    private readonly Action _useImGui;

    private DropDownNode<Choice>? _ocList;
    private TextInputNode? _name;
    private DropDownNode<Choice>? _penumbra;
    private DropDownNode<Choice>? _preset;
    private DropDownNode<Choice>? _glamourer;
    private DropDownNode<Choice>? _customize;
    private DropDownNode<Choice>? _moodles;
    private TextNode? _status;

    private OcLink? _editing;

    // What to show the next time the window is built (after a reopen).
    private string? _selectOnSetup;
    private string _statusOnSetup = "";

    public EditorAddon(Configuration config, OcService service, Action<string?> changed, Action useImGui)
    {
        _useImGui = useImGui;
        _config = config;
        _service = service;
        _changed = changed;
    }

    protected override void OnSetup(AtkUnitBase* addon, Span<AtkValue> atkValueSpan)
    {
        var origin = ContentStartPosition;
        Vector2 At(float x, float y) => origin + new Vector2(x, y);

        // y positions of each part
        const float ocHeader = 0, ocRow = 26, nameRow = ocRow + RowHeight;
        const float linksHeader = nameRow + RowHeight + 10, linkRow = linksHeader + 26;
        const float separator = linkRow + 5 * RowHeight + 4, buttons = separator + 10, status = buttons + 30;

        // Nodes added later draw on top, so parts are added bottom-up: an open dropdown list then
        // covers what is beneath it instead of hiding behind it.
        _status = new TextNode
        {
            Position = At(Margin, status),
            Size = new Vector2(ContentWidth - 2 * Margin, 16),
            FontSize = 12,
            TextColor = new Vector4(0.8f, 0.8f, 0.8f, 1f),
            String = _statusOnSetup,
        };
        AddNode(_status);
        _statusOnSetup = "";

        AddNode(Button(At(Margin, buttons), "New", New));
        AddNode(Button(At(Margin + ButtonWidth + ButtonGap, buttons), "Delete", Delete));
        AddNode(Button(At(ContentWidth - Margin - 2 * ButtonWidth - ButtonGap, buttons), "ImGui", _useImGui));
        AddNode(Button(At(ContentWidth - Margin - ButtonWidth, buttons), "Save", Save));
        AddNode(new HorizontalLineNode { Position = At(0, separator), Size = new Vector2(ContentWidth, 4) });

        _moodles = AddField(At(Margin, linkRow + 4 * RowHeight), "Moodles");
        _customize = AddField(At(Margin, linkRow + 3 * RowHeight), "Customize+");
        _glamourer = AddField(At(Margin, linkRow + 2 * RowHeight), "Glamourer");
        _preset = AddField(At(Margin, linkRow + RowHeight), "Preset");
        _penumbra = AddField(At(Margin, linkRow), "Penumbra");
        AddHeader(At(0, linksHeader), "Links");

        AddNode(Label(At(Margin, nameRow), "Name"));
        _name = new TextInputNode
        {
            Position = At(Margin + LabelWidth, nameRow),
            Size = new Vector2(FieldWidth, 26),
            MaxCharacters = 32,
            ShowLimitText = false,
            PlaceholderString = "OC name",
        };
        AddNode(_name);

        _ocList = new DropDownNode<Choice>
        {
            Position = At(Margin, ocRow + 1),
            Size = new Vector2(ContentWidth - 2 * Margin, 24),
            MaxListOptions = 10,
            GetLabelFunction = c => c.Label,
            PlaceholderString = "No OCs yet: press New",
            OnOptionSelected = c => Plugin.Framework.RunOnTick(() => Load(_config.Ocs.FirstOrDefault(o => o.Name == c.Key))),
        };
        AddNode(_ocList);
        AddHeader(At(0, ocHeader), "OC");

        SetWindowSize(new Vector2(ContentWidth + 2 * origin.X, origin.Y + status + 16 + BottomPadding));

        // Every dropdown list is filled here and only here. KamiToolKit frees and rebuilds a list's
        // native nodes when its options change, and doing that on a live window (worst of all inside a
        // click) crashed the game. Anything that changes the OC list reopens the window instead.
        _ocList.Options = _config.Ocs.Select(o => new Choice(o.Name, o.Name)).ToList();
        RefreshSources();

        var select = _selectOnSetup ?? _config.ActiveOc;
        _selectOnSetup = null;
        Load(_config.Ocs.FirstOrDefault(o => o.Name == select) ?? _config.Ocs.FirstOrDefault());
    }

    /// <summary>Closes and rebuilds the window, showing <paramref name="select"/> and a status line.</summary>
    private void Reopen(string? select, string status)
    {
        _selectOnSetup = select;
        _statusOnSetup = status;
        AddonReopen.Start(this, failed: () =>
        {
            _selectOnSetup = null;
            _statusOnSetup = "";
        });
    }

    // The game shows the "9/32" counter again on its own, so keep it hidden.
    protected override void OnUpdate(AtkUnitBase* addon)
    {
        if (_name is { ShowLimitText: true })
            _name.ShowLimitText = false;
    }

    private void AddHeader(Vector2 position, string text)
    {
        AddNode(new HorizontalLineNode { Position = position + new Vector2(0, 18), Size = new Vector2(ContentWidth, 4) });
        AddNode(new CategoryTextNode { Position = position, String = text });
    }

    protected override void OnFinalize(AtkUnitBase* addon)
    {
        _ocList = _penumbra = _preset = _glamourer = _customize = _moodles = null;
        _name = null;
        _status = null;
        _editing = null;
        base.OnFinalize(addon);
    }

    private DropDownNode<Choice> AddField(Vector2 position, string label)
    {
        var dropDown = new DropDownNode<Choice>
        {
            Position = position + new Vector2(LabelWidth, 1),
            Size = new Vector2(FieldWidth, 24),
            MaxListOptions = 10,
            GetLabelFunction = c => c.Label,
        };
        AddNode(dropDown);
        AddNode(Label(position, label));
        return dropDown;
    }

    private static TextNode Label(Vector2 position, string text) => new()
    {
        Position = position + new Vector2(0, 3),
        Size = new Vector2(LabelWidth - 6, 20),
        FontSize = 14,
        String = text,
    };

    private static TextButtonNode Button(Vector2 position, string text, Action onClick, float width = ButtonWidth) => new()
    {
        Position = position,
        Size = new Vector2(width, 26),
        String = text,
        OnClick = onClick,
    };

    /// <summary>Fills the link dropdowns from what the plugins report right now. Called once per build.</summary>
    private void RefreshSources()
    {
        if (_penumbra == null || _preset == null || _glamourer == null || _customize == null || _moodles == null)
            return;

        _penumbra.Options = WithMissing([.. _service.Penumbra.GetCollections()
            .OrderBy(c => c.Value)
            .Select(c => new Choice(c.Value, c.Key.ToString()))], o => o.PenumbraCollection?.ToString());

        _preset.Options = WithMissing([.. _service.Presets.GetNames()
            .Select(p => new Choice(Choice.PresetLabel(p.Name, p.Mods), p.Name))], o => o.ModPreset);
        if (_service.Presets.Status.Length > 0)
            SetStatus(_service.Presets.Status);

        _glamourer.Options = WithMissing([.. _service.Glamourer.GetSets()
            .Select(s => s.Name)
            .Distinct()
            .OrderBy(n => n)
            .Select(n => new Choice(n, n))], o => o.GlamourerSet);

        _customize.Options = WithMissing([.. _service.CustomizePlus.GetProfiles()
            .OrderBy(p => p.Name)
            .Select(p => new Choice(p.Name, p.Id.ToString()))], o => o.CustomizeProfile?.ToString());

        _moodles.Options = WithMissing([.. _service.Moodles.GetEntries()
            .Select(e => new Choice(e.Label, e.Key))], o => o.Moodles);

        if (_glamourer.Options.Count == 1)
            SetStatus(_service.Glamourer.Status);
    }

    /// <summary>
    /// "(don't change)", then the available entries, then a "(missing)" entry for every key an OC links
    /// that the plugin no longer has, so such a link still shows instead of being dropped on Save.
    /// </summary>
    private List<Choice> WithMissing(List<Choice> available, Func<OcLink, string?> keyOf)
    {
        var missing = _config.Ocs
            .Select(keyOf)
            .Where(k => !string.IsNullOrEmpty(k) && available.All(c => c.Key != k))
            .Distinct()
            .Select(k => new Choice($"(missing) {k}", k!));
        return [Choice.DontChange, .. available, .. missing];
    }

    private static void Select(DropDownNode<Choice>? dropDown, string? key)
    {
        if (dropDown?.Options.FirstOrDefault(c => c.Key == (key ?? Choice.None)) is { } match)
            dropDown.SetValueSilent(match);
    }

    private void Load(OcLink? oc)
    {
        _editing = oc;
        if (oc != null)
            Select(_ocList, oc.Name);
        if (_name != null)
            _name.SetValueSilent(oc?.Name ?? "");
        Select(_penumbra, oc?.PenumbraCollection?.ToString());
        Select(_preset, oc?.ModPreset);
        Select(_glamourer, oc?.GlamourerSet);
        Select(_customize, oc?.CustomizeProfile?.ToString());
        Select(_moodles, oc?.Moodles);
    }

    private static string? KeyOf(DropDownNode<Choice>? dropDown)
        => dropDown?.SelectedOption is { Key: not Choice.None } c ? c.Key : null;

    private bool StoreEdits(out bool renamed)
    {
        renamed = false;
        if (_editing == null)
        {
            SetStatus("Press New to make an OC first.");
            return false;
        }

        var name = _name?.String.ExtractText().Trim() ?? "";
        if (name.Length == 0)
        {
            SetStatus("The OC needs a name.");
            return false;
        }
        if (_config.Ocs.Any(o => o != _editing && string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            SetStatus($"There is already an OC called {name}.");
            return false;
        }

        renamed = name != _editing.Name;
        if (_config.ActiveOc == _editing.Name)
            _config.ActiveOc = name;
        _editing.Name = name;
        _editing.PenumbraCollection = Guid.TryParse(KeyOf(_penumbra), out var collection) ? collection : null;
        _editing.ModPreset = KeyOf(_preset);
        _editing.GlamourerSet = KeyOf(_glamourer);
        _editing.CustomizeProfile = Guid.TryParse(KeyOf(_customize), out var profile) ? profile : null;
        _editing.Moodles = KeyOf(_moodles);
        _config.Save();
        return true;
    }

    private void Save()
    {
        if (!StoreEdits(out var renamed))
            return;
        var name = _editing!.Name;
        if (renamed)
            Reopen(name, $"Saved {name}.");
        else
            SetStatus($"Saved {name}.");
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
        Reopen(name, "Name it, pick its links, then Save.");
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
        Reopen(null, $"Deleted {name}. Its plugin settings are untouched.");
        _changed(null);
    }

    private void SetStatus(string text)
    {
        if (_status != null)
            _status.String = text;
    }
}
