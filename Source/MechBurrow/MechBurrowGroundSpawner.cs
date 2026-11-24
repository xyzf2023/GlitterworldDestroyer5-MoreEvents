using RimWorld;
using Verse;

namespace xyzf.GD5ME.MechBurrow;

public class MechBurrowGroundSpawner : HeldBuildingGroundSpawner
{
    protected override string HeldBuildingScribeLabel => "heldBuilding";

    protected override SoundDef ResolveOpeningSound() => def.building.groundSpawnerSustainerSound ?? SoundDefOf.Tunnel;

    protected override EffecterDef ResolveSustainedEffecter() => MechBurrowDefOf.EmergencePointSustained2X2;

    protected override void OnBuildingHeld(Thing building)
    {
        (building as Building_MechBurrow)?.HoldPendingMechanoids();
    }
}
