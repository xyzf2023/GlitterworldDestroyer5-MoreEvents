using RimWorld;
using Verse;

namespace xyzf.GD5ME.CrashedMechCluster;

public sealed class CompProperties_DamagedClusterEmpEffect : CompProperties
{
    public CompProperties_DamagedClusterEmpEffect()
    {
        compClass = typeof(CompDamagedClusterEmpEffect);
    }
}

public sealed class CompDamagedClusterEmpEffect : ThingComp
{
    // 原版随机电弧子特效有生命周期上限，提前重建以保持长期显示。
    private const int EffectLifetimeTicks = 900000;

    private Effecter effecter;

    public override void CompTick()
    {
        if (!parent.Spawned || parent.Map != Find.CurrentMap
            || !Find.CameraDriver.CurrentViewRect.ExpandedBy(2).Overlaps(parent.OccupiedRect()))
        {
            ClearEffect();
            return;
        }

        if (effecter != null && Find.TickManager.TicksGame - effecter.spawnTick >= EffectLifetimeTicks)
            ClearEffect();

        if (effecter == null)
        {
            // 与原版 EMP 眩晕使用相同的视觉定义，不施加伤害或眩晕。
            effecter = EffecterDefOf.DisabledByEMP.Spawn();
            effecter.children.RemoveAll(child => child is SubEffecter_Sustainer);
        }

        // 直接传入建筑可让原版按占地随机放置电弧，避免多格建筑的额外位置补偿。
        effecter.EffectTick(parent, parent);
    }

    public override void PostDeSpawn(Map map, DestroyMode mode = DestroyMode.Vanish)
    {
        ClearEffect();
    }

    private void ClearEffect()
    {
        effecter?.Cleanup();
        effecter = null;
    }
}
