using Verse;
using Verse.AI;

namespace xyzf.GD5ME.LastStand;

internal sealed class JobGiver_LastStandExit : JobGiver_ExitMapBest
{
    internal static readonly JobGiver_LastStandExit Instance = new();

    private JobGiver_LastStandExit()
    {
        forceCanDigIfCantReachMapEdge = true;
        canFlyOutOfMap = false;
        defaultLocomotion = LocomotionUrgency.Walk;
    }

    internal Job Leave(Pawn pawn) => TryGiveJob(pawn);
}
