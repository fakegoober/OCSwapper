using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace OCSwapper.Ui;

/// <summary>Where the game's Character panel is, so both UI styles can dock to its right edge.</summary>
internal static unsafe class CharacterPanel
{
    public static bool TryGetDock(out Vector2 dock)
    {
        dock = default;
        var character = RaptureAtkUnitManager.Instance()->GetAddonByName("Character");
        if (character == null || !character->IsVisible || character->RootNode == null)
            return false;

        dock = new Vector2(character->X + character->RootNode->Width * character->Scale, character->Y);
        return true;
    }
}
