using System.Collections;
using HarmonyLib;

namespace ThronefallMP.Patches;

// The end-of-match "Level Up" screen is pushed on top of the victory/defeat screen with keepOldFrameGameObjectActive,
// so the screen underneath stays visible while it sits on the frame stack. Vanilla CloseAllFrames clears the stack and
// only deactivates the TOP frame, leaving that screen on display for good. The player who presses the buttons pops the
// stack properly; every other player is closed by the host-driven transition and was left staring at the old
// victory/defeat screen (over the map, or over the restarted day).
[HarmonyPatch(typeof(UIFrameManager), nameof(UIFrameManager.CloseAllFrames))]
public static class CloseAllFramesPatch
{
    [HarmonyPrefix]
    private static void Prefix(UIFrameManager __instance)
    {
        var stack = Traverse.Create(__instance).Field("frameStack").GetValue() as IEnumerable;
        if (stack == null || Test.LocalLink.DisableCloseAllFix)
        {
            return;
        }

        foreach (var element in stack)
        {
            var frame = Traverse.Create(element).Field("frame").GetValue<UIFrame>();
            // Frames pushed the normal way are already inactive; only the kept-visible ones need hiding.
            if (frame != null && frame.gameObject.activeSelf)
            {
                frame.Deactivate(false);
            }
        }
    }
}
