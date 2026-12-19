using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit.Core.Enums;
using KamiToolKit.Services.Controllers;
using KamiToolKit.UI.Nodes;
using KamiToolKit.UI.Nodes.Components;

namespace OCSwapper.Ui;

/// <summary>
/// The OC selector drawn inside the game's Character window, in the empty strip under the gear
/// preview, centred under the portrait: the OC dropdown, and below it one letter per linked plugin
/// (green when connected, red when not) followed by a gear button that opens the editor.
/// </summary>
internal sealed unsafe class CharacterInline : IDisposable
{
    // Positions are relative to the Character window's root node and measured from its bottom-right
    // corner, so they follow the window's own size. Tune these in game.
    private const float AreaWidth = 306;
    // Horizontal centre of the gear preview portrait (and the buttons under it), from the root's
    // right edge.
    private const float PortraitCenterFromRight = 179;
    private const float RowFromBottom = 72;
    private const float RowHeight = 24;
    private const float StatusGap = 4;
    private const float StatusHeight = 16;
    private const float EditWidth = 24;
    private const float FieldGap = 4;
    private const float LetterWidth = 16;
    // The open list is the narrow part: its entries use a 14 px font and get the dropdown's width
    // minus 50 (popup insets 8, list insets 16, scrollbar 16, entry indent 10). A little extra
    // keeps the longest name clear of the ellipsis.
    private const float ListFontSize = 14;
    private const float ListPadding = 50 + 8;
    private const float MinDropDownWidth = 90;

    private static readonly Vector4 ConnectedColor = new(0.55f, 0.85f, 0.45f, 1f);
    private static readonly Vector4 DisconnectedColor = new(0.9f, 0.35f, 0.35f, 1f);

    private readonly Configuration _config;
    private readonly Action<string> _apply;
    private readonly Action _openEditor;
    private readonly AddonController _controller;

    private StringDropDownNode? _dropDown;
    private CircleButtonNode? _edit;
    private readonly List<TextNode> _statusNodes = [];
    private Vector2 _areaOrigin;
    private DateTime _nextStatusCheck;
    private bool _enabled;
    private bool _rebuildQueued;

    public CharacterInline(Configuration config, Action<string> apply, Action openEditor)
    {
        _config = config;
        _apply = apply;
        _openEditor = openEditor;
        _controller = new AddonController
        {
            AddonName = "Character",
            OnPostSetup = Build,
            OnFinalize = _ => Teardown(),
            OnPostUpdate = _ => Update(),
        };
    }

    /// <summary>Shows the selector in the Character window from now on (and now, if it is open). Main thread.</summary>
    public void Enable()
    {
        if (_enabled)
            return;
        _enabled = true;
        _controller.Enable();
    }

    /// <summary>Removes the selector from the Character window. Main thread.</summary>
    public void Disable()
    {
        if (!_enabled)
            return;
        _enabled = false;
        _controller.Disable();
        Teardown();
    }

    public void Dispose() => Disable();

    private void Build(AtkUnitBase* addon)
    {
        Teardown();
        if (addon == null || addon->RootNode == null)
            return;

        var root = addon->RootNode;
        // _areaOrigin.X is the centre line both lines are centred on; Y is the dropdown's top.
        _areaOrigin = new Vector2(root->Width - PortraitCenterFromRight, root->Height - RowFromBottom);

        // Nodes added later draw on top, so the status line goes first: the open OC list covers it.
        // Second line: the letters, then the gear button, centred together.
        var plugins = OcService.GetStatus();
        var lineY = _areaOrigin.Y + RowHeight + StatusGap;
        var lineLeft = _areaOrigin.X - (plugins.Count * LetterWidth + FieldGap + EditWidth) / 2;
        for (var i = 0; i < plugins.Count; i++)
        {
            var node = new TextNode
            {
                Position = new Vector2(lineLeft + i * LetterWidth, lineY),
                Size = new Vector2(LetterWidth, StatusHeight),
                FontSize = 12,
                AlignmentType = AlignmentType.Center,
                TextColor = DisconnectedColor,
                String = "",
            };
            node.AttachNode(addon);
            _statusNodes.Add(node);
        }

        // The game's own round gear button (ui/uld/CircleButtons.tex), like the icons under the preview.
        _edit = new CircleButtonNode
        {
            // Vertically centred on the letters.
            Position = new Vector2(lineLeft + plugins.Count * LetterWidth + FieldGap, lineY + (StatusHeight - EditWidth) / 2),
            Size = new Vector2(EditWidth, EditWidth),
            Icon = CircleButtonIcon.GearCog,
            TextTooltip = "Edit OCs",
            OnClick = _openEditor,
        };
        _edit.AttachNode(addon);

        BuildDropDown(addon);
        _nextStatusCheck = DateTime.MinValue;
    }

    private void BuildDropDown(AtkUnitBase* addon)
    {
        _dropDown = new StringDropDownNode
        {
            Position = _areaOrigin,
            Size = new Vector2(AreaWidth, RowHeight),
            MaxListOptions = 8,
            PlaceholderString = "Choose OC",
            // Applied a frame later: refreshing the list inside the click handler let the same
            // click also select the previous entry, which swapped straight back.
            OnOptionSelected = name => Plugin.Framework.RunOnTick(() => _apply(name)),
        };

        // The list is filled only here; see Refresh.
        _dropDown.Options = _config.Ocs.Select(o => o.Name).ToList();

        // As wide as the longest name (or the placeholder) in the open list's larger font, so the
        // row grows leftwards with the OCs you have.
        var label = _dropDown.LabelNode;
        var labelFontSize = label.FontSize;
        label.FontSize = (uint)ListFontSize;
        var textWidth = _dropDown.Options.Append("Choose OC")
            .Max(name => label.GetTextDrawSize(name, considerScale: false).X);
        label.FontSize = labelFontSize;
        var width = Math.Clamp(textWidth + ListPadding, MinDropDownWidth, AreaWidth);
        _dropDown.Size = new Vector2(width, RowHeight);
        _dropDown.Position = new Vector2(_areaOrigin.X - width / 2, _areaOrigin.Y);

        _dropDown.AttachNode(addon);
        ShowActive();
    }

    private void Teardown()
    {
        _dropDown?.Dispose();
        _dropDown = null;
        _edit?.Dispose();
        _edit = null;
        foreach (var node in _statusNodes)
            node.Dispose();
        _statusNodes.Clear();
    }

    /// <summary>Reloads the OC list and the shown selection from the config. Main thread.</summary>
    public void Refresh()
    {
        if (_dropDown == null)
            return;

        // Changing a live dropdown's options frees its native list nodes and can crash the game, so a
        // changed OC list replaces the dropdown with a new one, a frame later so it is never disposed
        // from inside its own event handler.
        if (!_config.Ocs.Select(o => o.Name).SequenceEqual(_dropDown.Options))
        {
            if (_rebuildQueued)
                return;
            _rebuildQueued = true;
            Plugin.Framework.RunOnTick(() =>
            {
                _rebuildQueued = false;
                if (_dropDown == null)
                    return;
                var addon = RaptureAtkUnitManager.Instance()->GetAddonByName("Character");
                if (addon == null)
                    return;
                _dropDown.Dispose();
                _dropDown = null;
                BuildDropDown(addon);
            });
            return;
        }

        ShowActive();
    }

    private void ShowActive()
    {
        if (_dropDown != null && _config.ActiveOc != null && _dropDown.Options.Contains(_config.ActiveOc))
            _dropDown.SetValueSilent(_config.ActiveOc);
    }

    /// <summary>Recolours the plugin letters once a second; hovering one names the plugin and its state.</summary>
    private void Update()
    {
        if (_statusNodes.Count == 0 || DateTime.UtcNow < _nextStatusCheck)
            return;
        _nextStatusCheck = DateTime.UtcNow + TimeSpan.FromSeconds(1);

        var status = OcService.GetStatus();
        for (var i = 0; i < status.Count && i < _statusNodes.Count; i++)
        {
            var node = _statusNodes[i];
            var (letter, plugin, connected) = status[i];
            var color = connected ? ConnectedColor : DisconnectedColor;
            var tooltip = $"{plugin}: {(connected ? "connected" : "disconnected")}";
            if (node.String.ToString() != letter)
                node.String = letter;
            if (node.TextColor != color)
                node.TextColor = color;
            if (node.TextTooltip.ToString() != tooltip)
                node.TextTooltip = tooltip;
        }
    }
}
