using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace xyzf.GD5ME.CrashedMechCluster;

public sealed class CompProperties_DamagedTurretTop : CompProperties
{
    public ThingDef sourceTurret;

    public CompProperties_DamagedTurretTop()
    {
        compClass = typeof(CompDamagedTurretTop);
    }

    public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
    {
        foreach (string error in base.ConfigErrors(parentDef))
            yield return error;

        if (sourceTurret?.building?.turretGunDef?.graphicData?.texPath.NullOrEmpty() != false)
            yield return parentDef.defName + " 的受损炮头缺少来源炮台或武器贴图";

        if (parentDef.drawerType != DrawerType.RealtimeOnly && parentDef.drawerType != DrawerType.MapMeshAndRealTime)
            yield return parentDef.defName + " 的受损炮头需要实时绘制";
    }
}

public sealed class CompDamagedTurretTop : ThingComp
{
    private CompProperties_DamagedTurretTop Props => (CompProperties_DamagedTurretTop)props;

    public override void DrawAt(Vector3 drawLoc, bool flip = false)
    {
        BuildingProperties source = Props.sourceTurret.building;
        Vector3 offset = new Vector3(source.turretTopOffset.x, 0f, source.turretTopOffset.y);
        float size = source.turretTopDrawSize;

        // 与原版炮头的静止状态一致：使用来源炮台的材质、偏移和尺寸，朝向与建筑一致。
        Matrix4x4 matrix = Matrix4x4.TRS(
            drawLoc + Altitudes.AltIncVect + offset,
            (TurretTop.ArtworkRotation + parent.Rotation.AsAngle).ToQuat(),
            new Vector3(size, 1f, size));
        Graphics.DrawMesh(MeshPool.plane10, matrix, source.turretTopMat, 0);
    }
}
