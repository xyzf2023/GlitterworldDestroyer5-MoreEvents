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
        return spawner == null ? "机械族破土而出" : $"机械族即将破土而出：{spawner.TicksUntilSpawn.ToStringTicksToPeriodVerbose()}";
    }

    public override TaggedString GetExplanation() => "一大批机械族即将通过地下通道进攻殖民地。做好战斗准备！";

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
