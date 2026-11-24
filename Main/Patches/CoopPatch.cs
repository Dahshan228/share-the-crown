using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Events;

namespace ThronefallMP.Patches;

// Co-op fixes for vanilla code that assumes a single king. Two rules:
//  - Kingdom-wide upgrades (Royal Forge, Weapon Savvy, Dwarven Tech, temples...) apply to EVERY pawn.
//  - Effects that belong to one king (his shield, his Blood Wand, the coin he picked up) apply to THAT pawn,
//    and things that look for "the king" (bosses, Moth God, thorns, Lead by Example) consider every pawn.
// Every machine simulates every pawn; health only changes on the host (HpPatch), so the host's view decides
// damage/heals and each owner's view decides its own movement (slows, speed).
internal static class CoopPatch
{
    // Runs `call` once per pawn (scoped) unless we're already acting for one pawn; returns "run original".
    private static bool FanOut(Action call)
    {
        if (Pawn.Depth > 0)
        {
            return true;
        }

        Pawn.ForEach(call);
        return false;
    }

    private static ManualAttack[] AllPawnAttacks() =>
        Pawn.All.SelectMany(p => p.GetComponentsInChildren<ManualAttack>(true)).ToArray();

    // --- Components that live on a pawn: "the player" means their own pawn -------------------------------

    [HarmonyPatch]
    private static class OwnPawnScope
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(PlayerShieldMA), "EffectEnable");
            yield return AccessTools.Method(typeof(PlayerShieldMA), "EffectDisable");
            yield return AccessTools.Method(typeof(PlayerShieldMA), "AttackTargets");
            yield return AccessTools.Method(typeof(PlayerShiledExtMA), "EffectEnable");
            yield return AccessTools.Method(typeof(PlayerShiledExtMA), "EffectDisable");
            yield return AccessTools.Method(typeof(PlayerShiledExtMA), "AttackTargets");
            yield return AccessTools.Method(typeof(BarrageMA), "Start");
            yield return AccessTools.Method(typeof(RepairAura), "Update");
            // Risk Taker reads "the player's" HP inside PlayerDamageMultiplyer.
            yield return AccessTools.PropertyGetter(typeof(ManualAttack), nameof(ManualAttack.AttackDamageMultiplyer));
            yield return AccessTools.PropertyGetter(typeof(PlayerBallMovement), nameof(PlayerBallMovement.DamageMultiplyer));
            yield return AccessTools.PropertyGetter(typeof(RidingDamager), nameof(RidingDamager.DamageMultiplyer));
        }

        private static void Prefix(Component __instance, out Pawn.Scope __state) => __state = Pawn.Enter(Pawn.Of(__instance));
        private static void Finalizer(Pawn.Scope __state) => Pawn.Exit(__state);
    }

    // --- Effects whose owner arrives as an argument or field --------------------------------------------

    [HarmonyPatch(typeof(BloodWandActiveAttEffect), nameof(BloodWandActiveAttEffect.Effect))]
    private static class BloodWandOwner
    {
        // Self-slow and HP cost belong to whoever swung the wand, not the host.
        private static void Prefix(TaggedObject _attacker, out Pawn.Scope __state) => __state = Pawn.Enter(Pawn.Of(_attacker));
        private static void Finalizer(Pawn.Scope __state) => Pawn.Exit(__state);
    }

    [HarmonyPatch]
    private static class HealingGoldCollector
    {
        // Healing Gold heals the king who picked the coin up.
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Coin), "OnCurrencyCollected");
            yield return AccessTools.Method(typeof(EnergyCore), "OnCurrencyCollected");
        }

        private static void Prefix(Coin __instance, out Pawn.Scope __state) =>
            __state = Pawn.Enter(Pawn.Of(Traverse.Create(__instance).Field<PlayerInteraction>("target").Value));
        private static void Finalizer(Pawn.Scope __state) => Pawn.Exit(__state);
    }

    [HarmonyPatch(typeof(BeamProjectile), nameof(BeamProjectile.OnHit))]
    private static class BeamSlowsHitPawn
    {
        private static void Prefix(Transform target, out Pawn.Scope __state) => __state = Pawn.Enter(Pawn.Of(target));
        private static void Finalizer(Pawn.Scope __state) => Pawn.Exit(__state);
    }

    [HarmonyPatch(typeof(BouncingProjectile), "ReturnToPlayer")]
    private static class BounceBackToThrower
    {
        private static void Prefix(BouncingProjectile __instance, out Pawn.Scope __state) =>
            __state = Pawn.Enter(Pawn.Of(Traverse.Create(__instance).Field<TaggedObject>("firedBy").Value));
        private static void Finalizer(Pawn.Scope __state) => Pawn.Exit(__state);
    }

    // --- Kingdom upgrades that tune "the player's" attacks: apply to every pawn -------------------------

    [HarmonyPatch(typeof(RoyalForgeUpgrade), nameof(RoyalForgeUpgrade.ManualAttackMulti))]
    private static class RoyalForgeCooldown
    {
        private static bool Prefix(float _multi) => FanOut(() => RoyalForgeUpgrade.ManualAttackMulti(_multi));
    }

    [HarmonyPatch(typeof(RoyalForgeUpgrade), nameof(RoyalForgeUpgrade.AutoAttackMulti))]
    private static class RoyalForgeAttackSpeed
    {
        private static bool Prefix(float _multi) => FanOut(() => RoyalForgeUpgrade.AutoAttackMulti(_multi));
    }

    [HarmonyPatch]
    private static class AttackUpgradesForEveryone
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(UpgradeWeaponSavvy), "OnEnable");
            yield return AccessTools.Method(typeof(UpgradeDwarvenTech), "OnEnable");
        }

        private static bool Prefix(MonoBehaviour __instance, MethodBase __originalMethod) =>
            FanOut(() => __originalMethod.Invoke(__instance, null));
    }

    [HarmonyPatch]
    private static class OrdersWatchEveryPawn
    {
        // Absolute Order / Tower Order fire when "the player" locks a target; any king's lock counts.
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(UpgradeAbsoluteOrder), "OnEnable");
            yield return AccessTools.Method(typeof(UpgradeTowerOrder), "OnEnable");
        }

        private static void Postfix(MonoBehaviour __instance) =>
            Traverse.Create(__instance).Field("manualAttacks").SetValue(AllPawnAttacks());
    }

    [HarmonyPatch]
    private static class TempleBlessingSpeed
    {
        // Vanilla already scales every pawn's HP and the shared damage/regen; only speed is local-only.
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(TempleBlessing), nameof(TempleBlessing.EnableEffectAtDusk));
            yield return AccessTools.Method(typeof(TempleBlessing), nameof(TempleBlessing.DisableEffectAtDawn));
        }

        private static void Postfix(TempleBlessing __instance, MethodBase __originalMethod)
        {
            var multi = Traverse.Create(__instance).Field<float>("speedMulit").Value;
            if (__originalMethod.Name == nameof(TempleBlessing.DisableEffectAtDawn))
            {
                multi = 1f / multi;
            }

            foreach (var pawn in Pawn.All)
            {
                var movement = pawn.GetComponent<PlayerMovement>();
                if (movement != null && movement != PlayerMovement.instance)
                {
                    movement.speed *= multi;
                    movement.sprintSpeed *= multi;
                }
            }
        }
    }

    [HarmonyPatch(typeof(TempleIceAndFire), "SpawnIceBolt")]
    private static class IceAndFireForEveryKing
    {
        private static bool _running;

        private static bool Prefix(TempleIceAndFire __instance, MethodBase __originalMethod)
        {
            if (_running)
            {
                return true;
            }

            var playerTransform = Traverse.Create(__instance).Field<Transform>("playerTransform");
            var original = playerTransform.Value;
            _running = true;
            try
            {
                foreach (var pawn in Pawn.All.ToList())
                {
                    playerTransform.Value = pawn.transform;
                    __originalMethod.Invoke(__instance, null);
                }
            }
            finally
            {
                playerTransform.Value = original;
                _running = false;
            }

            return false;
        }
    }

    // --- Things that hunt or measure "the king": consider every pawn -----------------------------------

    [HarmonyPatch(typeof(PerkDamageModifyInPlayerRange), "UpdateDamageMultuplier")]
    private static class LeadByExampleAnyKing
    {
        private static void Prefix(Component __instance, out Pawn.Scope __state) =>
            __state = Pawn.Enter(Pawn.Nearest(__instance.transform.position, aliveOnly: false));
        private static void Finalizer(Pawn.Scope __state) => Pawn.Exit(__state);
    }

    [HarmonyPatch(typeof(CrystalDragonPhasing), "UpdateAngerPhase")]
    private static class DragonHuntsNearestKing
    {
        private static void Prefix(Component __instance, out Pawn.Scope __state) =>
            __state = Pawn.Enter(Pawn.Nearest(__instance.transform.position));
        private static void Finalizer(Pawn.Scope __state) => Pawn.Exit(__state);
    }

    [HarmonyPatch(typeof(CrystalDragonPhasing), "PutToAnger")]
    private static class DragonNoticesAnyKingFalling
    {
        private static readonly MethodInfo OnPlayerKilled = AccessTools.Method(typeof(CrystalDragonPhasing), "OnPlayerKilled");

        private static void Postfix(CrystalDragonPhasing __instance)
        {
            var handler = (UnityAction)Delegate.CreateDelegate(typeof(UnityAction), __instance, OnPlayerKilled);
            foreach (var pawn in Pawn.All)
            {
                var movement = pawn.GetComponent<PlayerMovement>();
                if (movement != null && movement != PlayerMovement.instance)
                {
                    movement.Hp.OnKillOrKnockout.AddListener(handler);
                }
            }
        }
    }

    [HarmonyPatch(typeof(Ghostqueen), "SpawnFireBolts")]
    private static class GhostQueenSpreadsFireBolts
    {
        private static void Postfix(ref IEnumerator __result) => __result = RotateTargets(__result);

        // Each bolt in the volley aims at the next living king in turn.
        private static IEnumerator RotateTargets(IEnumerator inner)
        {
            for (var i = 0; ; i++)
            {
                var alive = Pawn.Alive.ToList();
                var scope = alive.Count > 0 ? Pawn.Enter(alive[i % alive.Count]) : default;
                bool more;
                try { more = inner.MoveNext(); }
                finally { Pawn.Exit(scope); }

                if (!more)
                {
                    yield break;
                }

                yield return inner.Current;
            }
        }
    }

    [HarmonyPatch(typeof(MutatorMothGod), "RefreshEnemyStates")]
    private static class MothGodEveryKingGlows
    {
        // Vanilla only lights the local king; every other living king is added as an extra light source.
        private static void Prefix(MutatorMothGod __instance, out int __state)
        {
            var t = Traverse.Create(__instance);
            var count = t.Field<int>("lightSourceCount");
            var positions = t.Field<Vector3[]>("lightPositions");
            var radii = t.Field<float[]>("lightRadiiSqr");
            var kingRadius = t.Field<float>("kingRadiusSqr").Value;
            __state = count.Value;
            foreach (var pawn in Pawn.Alive)
            {
                if (pawn.GetComponent<PlayerMovement>() == PlayerMovement.instance)
                {
                    continue;
                }

                if (count.Value >= positions.Value.Length)
                {
                    var p = positions.Value;
                    var r = radii.Value;
                    Array.Resize(ref p, p.Length * 2 + 4);
                    Array.Resize(ref r, r.Length * 2 + 4);
                    positions.Value = p;
                    radii.Value = r;
                }

                positions.Value[count.Value] = pawn.transform.position;
                radii.Value[count.Value] = kingRadius;
                count.Value++;
            }
        }

        private static void Finalizer(MutatorMothGod __instance, int __state) =>
            Traverse.Create(__instance).Field<int>("lightSourceCount").Value = __state;
    }

    [HarmonyPatch(typeof(DamagePlayerWhenEnteringRange), "Update")]
    private static class ThornsHurtEveryKing
    {
        private static readonly MethodInfo ApplyDamage = AccessTools.Method(typeof(DamagePlayerWhenEnteringRange), "ApplyDamage");
        // ponytail: keys of destroyed hazards linger until restart; a few bytes each, clear per scene if it ever matters.
        private static readonly HashSet<(int hazard, ushort pawn)> Inside = new();

        private static bool Prefix(DamagePlayerWhenEnteringRange __instance)
        {
            var t = Traverse.Create(__instance);
            var range = t.Field<float>("range").Value;
            var origin = __instance.transform.position;
            foreach (var pawn in Pawn.All)
            {
                var key = (__instance.GetInstanceID(), pawn.id);
                var position = pawn.transform.position;
                if (Vector3.Distance(origin, position) > range)
                {
                    Inside.Remove(key);
                    continue;
                }

                var movement = pawn.GetComponent<PlayerMovement>();
                if (!Inside.Contains(key) && movement != null &&
                    Vector3.Dot(movement.Velocity, (position - origin).normalized) < 0f)
                {
                    t.Field("transformPlayer").SetValue(pawn.transform);
                    t.Field("playerMovement").SetValue(movement);
                    t.Field("playerHp").SetValue(movement.Hp);
                    ApplyDamage.Invoke(__instance, null);
                }

                Inside.Add(key);
            }

            return false;
        }
    }

    // --- PlayerUpgradeManager: one shared set of kingdom multipliers --------------------------------------

    private static readonly AccessTools.FieldRef<PlayerUpgradeManager, float> DamageRef =
        AccessTools.FieldRefAccess<PlayerUpgradeManager, float>("playerDamageMultiplyer");
    private static readonly AccessTools.FieldRef<PlayerUpgradeManager, float> RegenRef =
        AccessTools.FieldRefAccess<PlayerUpgradeManager, float>("playerHealthRegenerationMultiplyer");
    private static readonly AccessTools.FieldRef<PlayerUpgradeManager, Hp> HpRef =
        AccessTools.FieldRefAccess<PlayerUpgradeManager, Hp>("hp");

    // Every pawn carries a PlayerUpgradeManager; the local one holds the kingdom's multipliers. Code that cached
    // another pawn's manager still reads and writes the shared values.
    private static PlayerUpgradeManager Shared(PlayerUpgradeManager self) =>
        PlayerUpgradeManager.instance != null ? PlayerUpgradeManager.instance : self;

    [HarmonyPatch(typeof(PlayerUpgradeManager), "Awake")]
    private static class UpgradeManagerSingleton
    {
        // Only the local pawn may claim the singleton (remote pawns instantiated later used to steal it).
        private static bool Prefix(PlayerUpgradeManager __instance)
        {
            var pawn = Pawn.Of(__instance);
            return pawn == null ? PlayerUpgradeManager.instance == null : pawn.IsLocal;
        }
    }

    [HarmonyPatch(typeof(PlayerUpgradeManager), nameof(PlayerUpgradeManager.PlayerDamageMultiplyer), MethodType.Getter)]
    private static class SharedDamageGet
    {
        private static bool Prefix(PlayerUpgradeManager __instance, ref float __result)
        {
            __result = DamageRef(Shared(__instance));
            var perks = PerkManager.instance;
            if (perks != null && perks.RiskTakerEquipped)
            {
                // Risk Taker scales with the attacking king's own HP (the attack scopes PlayerMovement.instance).
                // ponytail: spawned ability objects read this a frame later, outside the scope, and use the local
                // king's HP; carry the owner on those objects if that ever matters.
                var hp = PlayerMovement.instance != null ? PlayerMovement.instance.Hp : HpRef(__instance);
                if (hp != null)
                {
                    __result *= Mathf.Lerp(perks.riskTakerMaxBonusDamageMultiplyer, 1f, hp.HpPercentage);
                }
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(PlayerUpgradeManager), nameof(PlayerUpgradeManager.PlayerDamageMultiplyer), MethodType.Setter)]
    private static class SharedDamageSet
    {
        private static bool Prefix(PlayerUpgradeManager __instance, float value)
        {
            DamageRef(Shared(__instance)) = value;
            return false;
        }
    }

    [HarmonyPatch(typeof(PlayerUpgradeManager), nameof(PlayerUpgradeManager.PlayerHealthRegenerationMultiplyer), MethodType.Getter)]
    private static class SharedRegenGet
    {
        private static bool Prefix(PlayerUpgradeManager __instance, ref float __result)
        {
            __result = RegenRef(Shared(__instance));
            return false;
        }
    }

    [HarmonyPatch(typeof(PlayerUpgradeManager), nameof(PlayerUpgradeManager.PlayerHealthRegenerationMultiplyer), MethodType.Setter)]
    private static class SharedRegenSet
    {
        private static bool Prefix(PlayerUpgradeManager __instance, float value)
        {
            RegenRef(Shared(__instance)) = value;
            return false;
        }
    }
}
