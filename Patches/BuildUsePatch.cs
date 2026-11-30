using UnityEngine;

namespace StabbyMcStabface.Patches
{
    /// <summary>
    /// Use while a build tool is out. The game forgets what you are looking at in place mode, and that is left alone: giving
    /// it back would also let hotbar keys and the radial menu hand items to whatever is under the build cursor (an item
    /// stand would take your weapon). Only the Use key looks, at the moment it is pressed.
    /// Keyboard only: on a gamepad the same button opens the piece menu.
    /// </summary>
    internal static class BuildUse
    {
        internal static void Tick(Player player)
        {
            if (!StabbyConfig.UseWhileBuilding.Value || player.GetDoodadController() != null || ZInput.IsGamepadActive()) return;
            // in the open build menu the same key switches tabs
            if (Hud.InRadial() || Hud.IsPieceSelectionVisible()) return;

            bool pressed = ZInput.GetButtonDown("Use");
            if (!pressed && !ZInput.GetButton("Use")) return;

            Refs.FindHoverObject(player, out GameObject hover, out _);
            if (!hover || hover.GetComponentInParent<Interactable>() == null) return;
            Refs.Interact(player, hover, !pressed, ZInput.GetButton("AltPlace"));
        }
    }
}
