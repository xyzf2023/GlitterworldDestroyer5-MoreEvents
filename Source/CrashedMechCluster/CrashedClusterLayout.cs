using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.CrashedMechCluster;

internal sealed class CrashedClusterLayout
{
    internal readonly record struct Entry(IntVec3 Cell, Rot4 Rotation, ThingDef Def, ThingDef Stuff = null,
        PawnKindDef Kind = null)
    {
        internal CellRect OccupiedRect => GenAdj.OccupiedRect(Cell, Rotation, Def.size);
    }

    private const int PositionAttempts = 3;
    private const int RecoveryRings = 4;

    private static readonly List<CellRect> TempPodFootprints = new();

    internal IntVec3 Center { get; }
    internal IReadOnlyList<Entry> Entries { get; }

    private CrashedClusterLayout(IntVec3 center, IReadOnlyList<Entry> entries)
    {
        Center = center;
        Entries = entries;
    }

    internal static CrashedClusterLayout TryCreate(MechClusterSketch sketch, Map map)
    {
        if (map == null || sketch?.buildingsSketch == null)
            return null;

        List<Entry> relativeEntries = ConvertSketch(sketch);
        if (relativeEntries == null || relativeEntries.Count == 0)
            return null;

        var blockedCells = new HashSet<IntVec3>();
        for (int i = 0; i < relativeEntries.Count; i++)
        {
            foreach (IntVec3 cell in relativeEntries[i].OccupiedRect)
            {
                if (!blockedCells.Add(cell))
                    return null;
            }
        }

        FillPodFootprints(map, null, TempPodFootprints);
        try
        {
            for (int attempt = 0; attempt < PositionAttempts; attempt++)
            {
                IntVec3 center = MechClusterUtility.FindClusterPosition(map, sketch, 100, 0.5f);
                if (!center.IsValid || !sketch.buildingsSketch.OccupiedRect.MovedBy(center).InBounds(map))
                    continue;

                // 原版集群用同一个中心偏移放置建筑和机体，坠毁后仍沿用草图相对位置。
                var entries = new List<Entry>(relativeEntries.Count);
                for (int i = 0; i < relativeEntries.Count; i++)
                {
                    Entry relative = relativeEntries[i];
                    Entry entry = relative with { Cell = center + relative.Cell };
                    if (!CanLand(map, entry.Cell, entry.Def, entry.Rotation, null, entry.Stuff, TempPodFootprints))
                        break;
                    entries.Add(entry);
                }

                if (entries.Count == relativeEntries.Count)
                    return new CrashedClusterLayout(center, entries);
            }
        }
        finally
        {
            TempPodFootprints.Clear();
        }

        return null;
    }

    private static List<Entry> ConvertSketch(MechClusterSketch sketch)
    {
        List<SketchThing> buildings = sketch.buildingsSketch.Things;
        HashSet<IntVec3> fortificationCells = SelectFortifications(buildings);
        var entries = new List<Entry>(buildings.Count + (sketch.pawns?.Count ?? 0));
        for (int i = 0; i < buildings.Count; i++)
        {
            SketchThing thing = buildings[i];
            ThingDef def = thing.def;
            if (def.category != ThingCategory.Building)
                continue;

            if (def.building?.IsTurret == true || typeof(Building_Turret).IsAssignableFrom(def.thingClass)
                || def.building?.buildingTags?.Contains(MechClusterGenerator.MechClusterProblemCauserTag) == true
                || def.HasComp<CompCauseGameCondition>())
            {
                // 炮台与特殊设施在草图原位投放对应残骸，跳过普通设备的钢渣抽选。
                ThingDef wreck = DefDatabase<ThingDef>.GetNamedSilentFail("GD5ME_Damaged" + def.defName);
                if (wreck != null)
                    entries.Add(new Entry(thing.pos, thing.rot, wreck));
                continue;
            }

            if (IsFortification(def))
            {
                if (!fortificationCells.Contains(thing.pos))
                    continue;
            }
            else if (!Rand.Chance(1f / 3f))
            {
                entries.Add(new Entry(thing.pos, Rot4.North, ThingDefOf.ChunkSlagSteel));
                continue;
            }
            else if (def == CrashedClusterDefOf.LargeMechCapsule)
            {
                def = CrashedClusterDefOf.GD5ME_DamagedLargeMechCapsule;
            }

            entries.Add(new Entry(thing.pos, thing.rot, def, thing.stuff ?? GenStuff.DefaultStuffFor(def)));
        }

        if (sketch.pawns != null)
        {
            for (int i = 0; i < sketch.pawns.Count; i++)
            {
                MechClusterSketch.Mech mech = sketch.pawns[i];
                ThingDef corpse = mech.kindDef?.race?.race?.corpseDef;
                if (corpse == null || !mech.position.IsValid)
                    return null;
                entries.Add(new Entry(mech.position, Rot4.North, corpse, Kind: mech.kindDef));
            }
        }

        return entries;
    }

    private static bool IsFortification(ThingDef def) =>
        def == ThingDefOf.Wall || def == ThingDefOf.Barricade || def == ThingDefOf.Sandbags;

    private static HashSet<IntVec3> SelectFortifications(List<SketchThing> buildings)
    {
        var available = new HashSet<IntVec3>();
        for (int i = 0; i < buildings.Count; i++)
        {
            SketchThing thing = buildings[i];
            if (IsFortification(thing.def))
                available.Add(thing.pos);
        }

        var selected = new HashSet<IntVec3>();
        int budget = Math.Max(2, available.Count / 3);
        int segmentCount = Rand.RangeInclusive(1, 2);
        List<IntVec3> starts = new(available.Count);
        IntVec3[] dirs = new IntVec3[4];

        for (int segment = 0; segment < segmentCount && budget >= 2; segment++)
        {
            starts.Clear();
            foreach (IntVec3 cell in available)
            {
                for (int d = 0; d < 4; d++)
                {
                    if (available.Contains(cell + GenAdj.CardinalDirections[d]))
                    {
                        starts.Add(cell);
                        break;
                    }
                }
            }
            if (starts.Count == 0)
                break;

            IntVec3 start = starts[Rand.Range(0, starts.Count)];
            int dirCount = 0;
            for (int d = 0; d < 4; d++)
            {
                IntVec3 dir = GenAdj.CardinalDirections[d];
                if (available.Contains(start + dir))
                    dirs[dirCount++] = dir;
            }
            IntVec3 direction = dirs[Rand.Range(0, dirCount)];

            int length = Math.Min(budget, Rand.RangeInclusive(2, 4));
            for (IntVec3 cell = start; length > 0 && available.Remove(cell); cell += direction)
            {
                selected.Add(cell);
                length--;
                budget--;
            }

            // 给两段之间留断口，避免抽到的残段合并成长墙。
            foreach (IntVec3 cell in selected)
            {
                for (int d = 0; d < 4; d++)
                    available.Remove(cell + GenAdj.CardinalDirections[d]);
            }
        }

        return selected;
    }

    internal static bool TryFindLandingCell(Map map, IntVec3 origin, Thing cargo, Thing ignoredPod,
        CellRect clusterBounds, out IntVec3 cell)
    {
        cell = origin;
        // 大多数残骸直接在草图原位着陆：内联检查待降舱重叠，避免无谓填充列表。
        if (!OverlapsAnyPendingPod(map, GenAdj.OccupiedRect(origin, cargo.Rotation, cargo.def.size), ignoredPod)
            && CanLandIgnoringPods(map, origin, cargo.def, cargo.Rotation, ignoredPod, cargo.Stuff, null))
        {
            return true;
        }

        cell = IntVec3.Invalid;
        if (cargo is not Corpse && cargo.def != ThingDefOf.ChunkSlagSteel)
            return false;

        FillPodFootprints(map, ignoredPod, TempPodFootprints);
        try
        {
            // 尸体和钢渣只在草图外另找空格，以免占用建筑落点或填上残墙的缺口。
            int bestDistance = int.MaxValue;
            for (int ring = 1; ring <= RecoveryRings; ring++)
            {
                foreach (IntVec3 candidate in clusterBounds.ExpandedBy(ring).EdgeCells)
                {
                    int distance = (candidate - origin).LengthHorizontalSquared;
                    if (distance >= bestDistance
                        || !CanLand(map, candidate, cargo.def, cargo.Rotation, ignoredPod, cargo.Stuff, TempPodFootprints, clusterBounds))
                        continue;

                    cell = candidate;
                    bestDistance = distance;
                }
            }
        }
        finally
        {
            TempPodFootprints.Clear();
        }

        return cell.IsValid;
    }

    private static bool CanLand(Map map, IntVec3 cell, ThingDef def, Rot4 rotation, Thing ignoredPod, ThingDef stuff,
        List<CellRect> pendingPods, CellRect? recoveryExclusion = null)
    {
        CellRect footprint = GenAdj.OccupiedRect(cell, rotation, def.size);
        if (!footprint.InBounds(map) || recoveryExclusion?.Overlaps(footprint) == true)
            return false;

        for (int i = 0; i < pendingPods.Count; i++)
        {
            if (footprint.Overlaps(pendingPods[i]))
                return false;
        }

        return CanLandFootprint(map, footprint, cell, def, rotation, ignoredPod, stuff, recoveryExclusion.HasValue);
    }

    private static bool CanLandIgnoringPods(Map map, IntVec3 cell, ThingDef def, Rot4 rotation, Thing ignoredPod, ThingDef stuff,
        CellRect? recoveryExclusion)
    {
        CellRect footprint = GenAdj.OccupiedRect(cell, rotation, def.size);
        if (!footprint.InBounds(map) || recoveryExclusion?.Overlaps(footprint) == true)
            return false;

        return CanLandFootprint(map, footprint, cell, def, rotation, ignoredPod, stuff, recoveryExclusion.HasValue);
    }

    private static bool CanLandFootprint(Map map, CellRect footprint, IntVec3 cell, ThingDef def, Rot4 rotation,
        Thing ignoredPod, ThingDef stuff, bool isRecovery)
    {
        bool building = def.category == ThingCategory.Building;
        bool avoidPawns = building || isRecovery;
        TerrainGrid terrainGrid = map.terrainGrid;
        RoofGrid roofGrid = map.roofGrid;
        ThingGrid thingGrid = map.thingGrid;

        foreach (IntVec3 tile in footprint)
        {
            if (terrainGrid.TerrainAt(tile).passability == Traversability.Impassable || roofGrid.RoofAt(tile)?.isThickRoof == true)
                return false;

            List<Thing> things = thingGrid.ThingsListAtFast(tile);
            for (int i = 0; i < things.Count; i++)
            {
                Thing thing = things[i];
                if (thing == ignoredPod)
                    continue;

                ThingDef blocker = thing.def;
                if (blocker.preventSkyfallersLandingOn || thing is Building or Skyfaller or IActiveTransporter
                    || (avoidPawns && thing is Pawn)
                    || blocker.IsBlueprint || blocker.IsFrame || blocker.category == ThingCategory.Item
                    || blocker.passability == Traversability.Impassable)
                    return false;

                // 原版直接生成会清除冲突物。地表植被和污物按原版方式处理。
                if (blocker.category is not (ThingCategory.Plant or ThingCategory.Filth)
                    && GenSpawn.SpawningWipes(def, blocker))
                    return false;
            }
        }

        return !building || GenConstruct.CanBuildOnTerrain(def, cell, map, rotation, ignoredPod, stuff);
    }

    private static bool OverlapsAnyPendingPod(Map map, CellRect footprint, Thing ignoredPod)
    {
        List<Thing> crashedPods = map.listerThings.ThingsOfDef(CrashedClusterDefOf.GD5ME_CrashedClusterPod);
        for (int i = 0; i < crashedPods.Count; i++)
        {
            Thing thing = crashedPods[i];
            if (thing == ignoredPod || thing is not CrashedClusterPod { innerContainer.Count: > 0 } pod)
                continue;

            Thing payload = pod.innerContainer[0];
            if (footprint.Overlaps(GenAdj.OccupiedRect(pod.Position, payload.Rotation, payload.def.size)))
                return true;
        }

        List<Thing> transporters = map.listerThings.ThingsInGroup(ThingRequestGroup.ActiveTransporter);
        for (int i = 0; i < transporters.Count; i++)
        {
            Thing thing = transporters[i];
            ActiveTransporter transporter = thing switch
            {
                ActiveTransporter landed => landed,
                DropPodIncoming { innerContainer.Count: > 0 } incoming => incoming.innerContainer[0] as ActiveTransporter,
                _ => null
            };
            if (transporter?.Contents is not { } contents)
                continue;

            Rot4 rotation = contents.setRotation ?? Rot4.North;
            ThingOwner inner = contents.innerContainer;
            for (int j = 0; j < inner.Count; j++)
            {
                Thing payload = inner[j];
                if (payload.def.category == ThingCategory.Building
                    && footprint.Overlaps(GenAdj.OccupiedRect(thing.Position, rotation, payload.def.size)))
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static void FillPodFootprints(Map map, Thing ignoredPod, List<CellRect> footprints)
    {
        footprints.Clear();
        List<Thing> crashedPods = map.listerThings.ThingsOfDef(CrashedClusterDefOf.GD5ME_CrashedClusterPod);
        for (int i = 0; i < crashedPods.Count; i++)
        {
            Thing thing = crashedPods[i];
            if (thing == ignoredPod || thing is not CrashedClusterPod { innerContainer.Count: > 0 } pod)
                continue;

            // 舱体可能只占一格，实际载荷的建筑占地可能延伸到邻格。
            Thing payload = pod.innerContainer[0];
            footprints.Add(GenAdj.OccupiedRect(pod.Position, payload.Rotation, payload.def.size));
        }

        List<Thing> transporters = map.listerThings.ThingsInGroup(ThingRequestGroup.ActiveTransporter);
        for (int i = 0; i < transporters.Count; i++)
        {
            Thing thing = transporters[i];
            ActiveTransporter transporter = thing switch
            {
                ActiveTransporter landed => landed,
                DropPodIncoming { innerContainer.Count: > 0 } incoming => incoming.innerContainer[0] as ActiveTransporter,
                _ => null
            };
            if (transporter?.Contents is not { } contents)
                continue;

            Rot4 rotation = contents.setRotation ?? Rot4.North;
            ThingOwner inner = contents.innerContainer;
            for (int j = 0; j < inner.Count; j++)
            {
                Thing payload = inner[j];
                if (payload.def.category == ThingCategory.Building)
                    footprints.Add(GenAdj.OccupiedRect(thing.Position, rotation, payload.def.size));
            }
        }
    }
}
