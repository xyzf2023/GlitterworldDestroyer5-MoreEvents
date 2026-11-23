using System;
using RimWorld;
using UnityEngine;
using Verse;

namespace xyzf.GD5ME.CrashedMechCluster;

[StaticConstructorOnStartup]
public sealed class CrashedClusterPod : Skyfaller
{
    // 舱体距落点这么多格时，阴影达到落地时一半的浓度。
    private const float ShadowHalfOpacityDistance = 24f;
    private static readonly MaterialPropertyBlock ShadowProperties = new();

    private CellRect clusterBounds;

    internal static CrashedClusterPod Make(ThingDef podDef, Thing cargo, Rot4 rotation, CellRect clusterBounds)
    {
        var pod = (CrashedClusterPod)SkyfallerMaker.MakeSkyfaller(podDef);
        pod.clusterBounds = clusterBounds;
        cargo.Rotation = rotation;
        if (!pod.innerContainer.TryAdd(cargo, canMergeWithExistingStacks: false))
            throw new InvalidOperationException($"无法将{cargo}装入坠毁机械舱。");
        return pod;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref clusterBounds, "clusterBounds");
    }

    protected override void DrawDropSpotShadow()
    {
        var material = ShadowMaterial;
        if (material == null)
            return;

        Vector3 center = this.TrueCenter();
        float distance = Vector3.Distance(DrawPos, center);
        float opacity = ShadowHalfOpacityDistance / (ShadowHalfOpacityDistance + distance);
        Vector2 size = def.skyfaller.shadowSize * Mathf.Lerp(1.8f, 1f, opacity);

        center.y = AltitudeLayer.Shadows.AltitudeFor();
        Matrix4x4 matrix = Matrix4x4.TRS(center, Rotation.AsQuat, new Vector3(size.x, 1f, size.y));
        ShadowProperties.SetColor(ShaderPropertyIDs.Color, new Color(1f, 1f, 1f, opacity));
        Graphics.DrawMesh(MeshPool.plane10Back, matrix, material, 0, null, 0, ShadowProperties);
    }

    protected override void SpawnThings()
    {
        if (innerContainer.Count != 1)
            return;

        Thing cargo = innerContainer[0];
        Map map = Map;
        if (!CrashedClusterLayout.TryFindLandingCell(map, Position, cargo, this, clusterBounds, out IntVec3 cell))
            return;

        GenSpawn.Spawn(cargo, cell, map, cargo.Rotation);
        if (!cargo.Spawned)
            return;

        if (cargo is Building building)
            CrashedClusterBuildings.ApplyImpactDamage(building, Rand.Range(0.2f, 0.8f));
        else if (cargo is Corpse corpse)
            corpse.SetForbidden(true);

        ShowImpactBlast(map, Position);
    }

    private static void ShowImpactBlast(Map map, IntVec3 cell)
    {
        SkyfallerProperties explosion = ThingDefOf.ShipChunkIncoming_SmallExplosion.skyfaller;
        float radius = explosion.explosionRadius;
        DamageDef damage = explosion.explosionDamage;

        // 复用原版小爆炸的视觉素材。坠毁伤害由每个舱单独结算，电池爆炸仍走原版流程。
        FleckMaker.Static(cell, map, FleckDefOf.ExplosionFlash, radius * 6f);
        if (damage.explosionCellFleck == null)
            return;

        foreach (IntVec3 blastCell in GenRadial.RadialCellsAround(cell, radius, useCenter: true))
        {
            if (!blastCell.InBounds(map))
                continue;

            Color color = Color.Lerp(damage.explosionColorCenter, damage.explosionColorEdge,
                (blastCell - cell).LengthHorizontal / radius);
            FleckMaker.ThrowExplosionCell(blastCell, map, damage.explosionCellFleck, color);
        }
    }
}
