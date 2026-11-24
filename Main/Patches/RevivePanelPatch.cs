using HarmonyLib;

namespace ThronefallMP.Patches;

public static class RevivePanelPatch
{
    private static bool _shown;

    public static void Apply()
    {
        On.RevivePanel.Update += Update;
    }

    private static void Update(On.RevivePanel.orig_Update original, RevivePanel self)
    {
        var local = Plugin.Instance.PlayerManager.LocalPlayer;
        var data = local?.Data;
        if (data != null)
        {
            self.playerReviveComponent = data.GetComponent<AutoRevive>();
        }

        original(self);

        // The panel is only ever correct while the local pawn is actually knocked out. Resolve that pawn from
        // either handle (Data can be unset while Object is not), and hide the panel whenever it is alive.
        var hp = data != null ? data.GetComponent<Hp>() : null;
        if (hp == null && local != null && local.Object != null)
        {
            hp = local.Object.GetComponent<Hp>();
        }

        var showing = self.revivePanel != null && self.revivePanel.activeSelf;
        if (showing && !_shown)
        {
            var source = self.playerReviveComponent != null ? self.playerReviveComponent.gameObject : null;
            var sourceHp = source != null ? source.GetComponent<Hp>() : null;
            Plugin.Log.LogInfo($"[ReviveDiag] panel shown: localPlayer={local != null} data={data != null} " +
                               $"localHp={(hp != null ? $"{hp.HpValue}/{hp.maxHp}" : "null")} " +
                               $"source={(source != null ? source.name : "null")} " +
                               $"sourceHp={(sourceHp != null ? sourceHp.HpValue.ToString() : "null")} " +
                               $"timeTillRevive={(self.playerReviveComponent != null ? self.playerReviveComponent.TimeTillRevive : -2f)} " +
                               $"scene={SceneTransitionManagerPatch.CurrentScene}");
        }

        _shown = showing;
        if (showing && hp != null && !hp.KnockedOut)
        {
            self.revivePanel.SetActive(false);
            _shown = false;
            if (self.playerReviveComponent != null)
            {
                Traverse.Create(self.playerReviveComponent).Field<float>("hasBeenKnockedOutFor").Value = 0f;
            }
        }
    }
}
