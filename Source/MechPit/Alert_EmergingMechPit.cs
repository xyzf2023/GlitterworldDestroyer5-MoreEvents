using RimWorld;
using Verse;

namespace xyzf.GD5ME.MechPit;

public sealed class Alert_EmergingMechPit : Alert_Critical
{
    // 事件已有预警信件，严重警报仅负责显示倒计时和定位。
    protected override bool DoMessage => false;

    public override string GetLabel()
    {
        MechPitGroundSpawner spawner = FindNextSpawner();
        return spawner == null
            ? "GD5ME_MechPitEmerging".Translate()
            : "GD5ME_MechPitEmergingIn".Translate(spawner.TicksUntilSpawn.ToStringTicksToPeriodVerbose());
    }

    public override TaggedString GetExplanation() => "GD5ME_MechPitEmergingDesc".Translate();

    public override AlertReport GetReport() => AlertReport.CulpritIs(FindNextSpawner());

    private static MechPitGroundSpawner FindNextSpawner()
    {
        Map map = Find.CurrentMap;
        ThingDef spawnerDef = MechPitDefOf.GD5ME_MechTunnelSpawner;
        if (map == null || spawnerDef == null)
            return null;

        MechPitGroundSpawner next = null;
        foreach (Thing thing in map.listerThings.ThingsOfDef(spawnerDef))
        {
            if (thing is MechPitGroundSpawner spawner && (next == null || spawner.TicksUntilSpawn < next.TicksUntilSpawn))
                next = spawner;
        }
        return next;
    }
}
