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
            yield return $"[GD5ME]受损炮头 {parentDef.defName} 缺少来源炮台或武器贴图。";

        if (parentDef.drawerType != DrawerType.MapMeshOnly && parentDef.drawerType != DrawerType.MapMeshAndRealTime)
            yield return $"[GD5ME]受损炮头 {parentDef.defName} 需要静态地图网格绘制。";
    }
}

public sealed class CompDamagedTurretTop : ThingComp
{
    private CompProperties_DamagedTurretTop Props => (CompProperties_DamagedTurretTop)props;

    public override void PostPrintOnto(SectionLayer layer)
    {
        BuildingProperties source = Props.sourceTurret.building;
        Vector3 offset = new(source.turretTopOffset.x, 0f, source.turretTopOffset.y);
        float size = source.turretTopDrawSize;

        // 静态烘焙进地图网格，与原版静止炮头保持完全一致的材质、偏移、尺寸和朝向，彻底免除每帧实时渲染开销。
        Printer_Plane.PrintPlane(
            layer,
            parent.DrawPos + Altitudes.AltIncVect + offset,
            new Vector2(size, size),
            source.turretTopMat,
            TurretTop.ArtworkRotation + parent.Rotation.AsAngle);
    }
}
