using RimWorld;
using Verse;

namespace xyzf.GD5ME.CrashedMechCluster;

internal static class CrashedClusterCorpses
{
    internal static Corpse Generate(PawnKindDef kind, Map map)
    {
        Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, Faction.OfMechanoids,
            tile: map.Tile, forceGenerateNewPawn: true, forceDead: true));
        Corpse corpse = pawn?.Corpse;
        if (corpse == null && pawn != null && !pawn.Destroyed)
            pawn.Destroy();
        return corpse;
    }
}
