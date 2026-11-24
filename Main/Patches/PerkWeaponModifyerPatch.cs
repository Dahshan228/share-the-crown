using UnityEngine;

namespace ThronefallMP.Patches;

public static class PerkWeaponModifyerPatch
{
    public static void Apply()
    {
        On.PerkWeaponModifyer.Start += Start;
    }

    private static void Start(On.PerkWeaponModifyer.orig_Start original, PerkWeaponModifyer self)
    {
        var equipment = Equip.Convert(self.requiredPerk);
        var pawn = Pawn.Of(self);
        if (pawn == null || !Equip.Weapons.Contains(equipment))
        {
            // Perks are shared by the whole party, so vanilla's IsEquipped check is right for every pawn.
            original(self);
            return;
        }

        // Weapon-specific modifiers follow this pawn's own weapon, not the local king's.
        if (pawn.Player?.Weapon == equipment)
        {
            self.autoAttack.weapon = self.weaponToInsert;
        }

        Object.Destroy(self);
    }
}
