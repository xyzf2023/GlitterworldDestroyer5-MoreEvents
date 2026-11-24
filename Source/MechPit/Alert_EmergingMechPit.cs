using System.Collections.Generic;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.MechPit;

public sealed class Alert_EmergingMechPit : Alert_Critical
{
    private MechPitGroundSpawner cachedSpawner;
    private int cachedSeconds = -1;
    private string cachedLabel;

    // 事件已有预警信件，严重警报仅负责显示倒计时和定位。
    protected override bool DoMessage => false;

    public Alert_EmergingMechPit()
    {
        defaultExplanation = "GD5ME_MechPitEmergingDesc".Translate();
    }

    public override string GetLabel()
    {
        MechPitGroundSpawner spawner = cachedSpawner;
        if (spawner is not { Spawned: true } || spawner.Map != Find.CurrentMap)
        {
            spawner = FindNextSpawner();
            cachedSpawner = spawner;
        }
        if (spawner == null)
            return "GD5ME_MechPitEmerging".Translate();

        int remainingTicks = spawner.TicksUntilSpawn;
        int seconds = remainingTicks / 60;
        if (seconds != cachedSeconds || cachedLabel == null)
        {
            cachedSeconds = seconds;
            cachedLabel = "GD5ME_MechPitEmergingIn".Translate(remainingTicks.ToStringTicksToPeriodVerbose());
        }
        return cachedLabel;
    }

    public override AlertReport GetReport()
    {
        cachedSpawner = FindNextSpawner();
        return AlertReport.CulpritIs(cachedSpawner);
    }

    private static MechPitGroundSpawner FindNextSpawner()
    {
        ThingDef spawnerDef = MechPitDefOf.GD5ME_MechTunnelSpawner;
        if (spawnerDef == null)
            return null;

        Map map = Find.CurrentMap;
        if (map == null)
            return null;

        List<Thing> things = map.listerThings.ThingsOfDef(spawnerDef);
        MechPitGroundSpawner next = null;
        for (int i = 0; i < things.Count; i++)
        {
            if (things[i] is MechPitGroundSpawner spawner && (next == null || spawner.TicksUntilSpawn < next.TicksUntilSpawn))
                next = spawner;
        }
        return next;
    }
}
