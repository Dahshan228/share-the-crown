using System.Collections.Generic;
using System.Linq;
using ThronefallMP.Components;
using UnityEngine;

namespace ThronefallMP;

// The game was written for one king and reaches him through singletons (PlayerMovement.instance,
// PlayerInteraction.instance). Each machine points those at its own pawn; code acting for another pawn
// (its shield, its coin, its Blood Wand hit) runs inside a Scope that briefly points them at that pawn.
public static class Pawn
{
    public struct Scope
    {
        public bool Counted;
        public bool Swapped;
        public PlayerMovement Movement;
        public PlayerInteraction Interaction;
    }

    // > 0 while code runs on behalf of one specific pawn (even the local one).
    public static int Depth { get; private set; }

    public static IEnumerable<PlayerNetworkData> All =>
        Plugin.Instance.PlayerManager.GetAllPlayerData().Where(d => d != null).OrderBy(d => d.id);

    public static IEnumerable<PlayerNetworkData> Alive => All.Where(d =>
    {
        var hp = d.GetComponent<Hp>();
        return hp != null && !hp.KnockedOut;
    });

    public static PlayerNetworkData Of(Component c) => c == null ? null : c.GetComponentInParent<PlayerNetworkData>();

    public static PlayerNetworkData Nearest(Vector3 position, bool aliveOnly = true)
    {
        PlayerNetworkData best = null;
        var bestDistance = float.MaxValue;
        foreach (var pawn in aliveOnly ? Alive : All)
        {
            var distance = (pawn.transform.position - position).sqrMagnitude;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = pawn;
            }
        }

        return best;
    }

    public static Scope Enter(PlayerNetworkData pawn)
    {
        if (pawn == null)
        {
            return default;
        }

        Depth++;
        var movement = pawn.GetComponent<PlayerMovement>();
        var interaction = pawn.GetComponent<PlayerInteraction>();
        var scope = new Scope { Counted = true };
        if (movement == null || (PlayerMovement.instance == movement && PlayerInteraction.instance == interaction))
        {
            return scope;
        }

        scope.Swapped = true;
        scope.Movement = PlayerMovement.instance;
        scope.Interaction = PlayerInteraction.instance;
        PlayerMovement.instance = movement;
        PlayerInteraction.instance = interaction;
        return scope;
    }

    public static void Exit(Scope scope)
    {
        if (scope.Swapped)
        {
            PlayerMovement.instance = scope.Movement;
            PlayerInteraction.instance = scope.Interaction;
        }

        if (scope.Counted)
        {
            Depth--;
        }
    }

    public static void As(PlayerNetworkData pawn, System.Action body)
    {
        var scope = Enter(pawn);
        try { body(); }
        finally { Exit(scope); }
    }

    // Runs body once per pawn, each time with the singletons pointed at that pawn.
    public static void ForEach(System.Action body)
    {
        foreach (var pawn in All.ToList())
        {
            As(pawn, body);
        }
    }
}
