using UnityEngine;

namespace ThronefallMP.Patches;

public static class WeaponEquipperPatch
{
    public static void Apply()
    {
        On.WeaponEquipper.Start += Start;
    }

    private static void Start(On.WeaponEquipper.orig_Start original, WeaponEquipper self)
    {
        var equipment = Equip.Convert(self.requiredWeapon);
        var pawn = Pawn.Of(self);
        if (pawn == null || !Equip.Weapons.Contains(equipment))
        {
            original(self);
            return;
        }

        // CurrentlyEquipped only holds the LOCAL king's weapon, so vanilla would hand that weapon to every pawn.
        if (pawn.Player?.Weapon != equipment)
        {
            Object.Destroy(self.gameObject);
            return;
        }

        // Let vanilla equip it for this pawn: it checks IsEquipped(requiredWeapon) and applies Light Materials /
        // Spell Scroll to "the player", so briefly equip the weapon and point the singletons at this pawn.
        var equipped = PerkManager.instance.CurrentlyEquipped;
        var added = !equipped.Contains(self.requiredWeapon);
        if (added)
        {
            equipped.Add(self.requiredWeapon);
        }

        try
        {
            Pawn.As(pawn, () => original(self));
        }
        finally
        {
            if (added)
            {
                equipped.Remove(self.requiredWeapon);
            }
        }
    }
}
