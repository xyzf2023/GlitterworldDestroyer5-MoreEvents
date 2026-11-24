using System.Collections.Generic;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.MechPit;

public sealed class MechPitGroundSpawner : HeldBuildingGroundSpawner
{
    protected override string HeldBuildingScribeLabel => "heldPit";

    protected override SoundDef ResolveOpeningSound() => MechPitDefOf.PitGateOpening ?? SoundDefOf.Tunnel;

    protected override EffecterDef ResolveSustainedEffecter() => MechPitDefOf.EmergencePointSustained8X8;

    protected override void Spawn(Map map, IntVec3 pos)
    {
        base.Spawn(map, pos);
        if (thingToSpawn is { Spawned: true })
            Find.LetterStack.ReceiveLetter("GD5ME_MechPitOpenedLabel".Translate(), "GD5ME_MechPitOpenedText".Translate(),
                LetterDefOf.NegativeEvent, new TargetInfo(thingToSpawn));
    }

    public override IEnumerable<Gizmo> GetGizmos()
    {
        foreach (Gizmo gizmo in base.GetGizmos())
        {
            if (gizmo is Command_Action command && command.defaultLabel == "DEV: Set spawn delay")
            {
                command.defaultLabel = "DEV：立刻出坑";
                command.action = delegate
                {
                    if (!Spawned)
                        return;

                    secondarySpawnTick = Find.TickManager.TicksGame;
                    Tick();
                };
            }
            yield return gizmo;
        }
    }
}
