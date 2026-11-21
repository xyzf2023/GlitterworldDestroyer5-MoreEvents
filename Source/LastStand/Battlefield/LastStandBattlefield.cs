using System;
using System.Collections.Generic;
using System.Linq;
using GD3;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using xyzf.GD5ME.BlackMechShelter;

namespace xyzf.GD5ME.LastStand;

internal static class LastStandBattlefield
{
    internal static bool CanDeploy
    {
        get
        {
            Faction black = GDDefOf.BlackMechanoid == null ? null : GDUtility.BlackMechanoid;
            Faction hive = Faction.OfMechanoids;
            return black is { deactivated: false } && hive is { deactivated: false } &&
                !black.HostileTo(Faction.OfPlayer) && black.HostileTo(hive) && hive.HostileTo(black) &&
                GDDefOf.Mech_BlackScyther != null && GDDefOf.Mech_BlackLancer != null &&
                LastStandAssaultDefOf.GD5ME_LastStandAssault != null &&
                ShelterBehaviorDefOf.GD5ME_BlackMechShelter != null &&
                ShelterBehaviorDefOf.GD5ME_BlackMechShelterWalk != null &&
                ShelterBehaviorDefOf.GD5ME_BlackMechShelterWait != null;
        }
    }

    internal static bool Start(Map map, LastStandQuestPart encounter, int elapsedTicks,
        out Pawn scyther, out Pawn lancer)
    {
        scyther = lancer = null;
        if (map is not { Disposed: false, CanEverExit: true } || !CanDeploy)
            return false;

        List<Pawn> generated = new();
        bool deployed = false;
        try
        {
            int seed = encounter.seed;
            bool bladeHeavier = Rand.ChanceSeeded(0.5f, Gen.HashCombineInt(seed, 658291));
            Pawn blade = MakeDefender(GDDefOf.Mech_BlackScyther, map, generated, elapsedTicks, bladeHeavier);
            Pawn gun = MakeDefender(GDDefOf.Mech_BlackLancer, map, generated, elapsedTicks, !bladeHeavier);
            if (!IsStanding(blade) || !IsStanding(gun))
                return false;

            List<List<Pawn>> squads = new();
            int lastWave = Math.Min(LastStandForces.FinalWave, elapsedTicks / LastStandQuestPart.WaveInterval);
            for (int wave = 0; wave <= lastWave; wave++)
            {
                if (!GenerateWave(map, seed, wave, elapsedTicks, encounter.TeamsForWave(wave), generated, squads))
                    return false;
            }

            if (!LastStandDeployment.TryPlanOpening(map, squads, out var opening))
                return false;
            if (!SpawnAt(map, blade, opening.ScytherCell, opening.MeleeTarget.Cell) ||
                !SpawnAt(map, gun, opening.LancerCell, opening.RangedTarget.Cell) ||
                !SpawnRaiders(map, opening.Raiders, opening.Center) ||
                !ShelterBehavior.Start(blade, opening.Center, combat: true) ||
                !ShelterBehavior.Start(gun, opening.Center, combat: true))
                return false;

            LordMaker.MakeNewLord(Faction.OfMechanoids, new LordJob_LastStandAssault(opening.Center, blade, gun),
                map, opening.Raiders.Select(entry => entry.Pawn).Where(pawn => !pawn.Dead));
            if (!BeginOpening(blade, opening.MeleeTarget.Pawn, gun, opening.RangedTarget.Pawn))
                return false;

            scyther = blade;
            lancer = gun;
            deployed = true;
            return true;
        }
        catch (Exception exception)
        {
            Log.Error($"背水一战初始布置失败：{exception}");
            return false;
        }
        finally
        {
            if (!deployed)
                DiscardDeployment(generated);
        }
    }

    internal static Lord Reinforce(Map map, int seed, int wave, IReadOnlyList<List<PawnKindDef>> rosters,
        Pawn scyther, Pawn lancer)
    {
        if (map is not { Disposed: false } || wave < 1 || wave > LastStandForces.FinalWave || !CanDeploy)
            return null;

        List<Pawn> defenders = new[] { scyther, lancer }.Where(pawn => IsDefender(pawn, map)).ToList();
        if (defenders.Count == 0)
            return null;
        IntVec3 center = ShelterBehavior.GetJob(defenders[0]).FixedCenter;

        List<Pawn> generated = new();
        Lord assault = null;
        try
        {
            List<List<Pawn>> squads = new();
            int elapsedTicks = wave * LastStandQuestPart.WaveInterval;
            if (!GenerateWave(map, seed, wave, elapsedTicks, rosters, generated, squads))
                return null;

            // 首选黑衣被封在不可达区域时，改用另一台幸存黑衣的可达边缘。
            List<LastStandDeployment.Entry> raiders = null;
            foreach (Pawn defender in defenders)
            {
                if (LastStandDeployment.TryPlanEdge(map, seed, wave, defender.Position, squads, out var planned))
                {
                    raiders = planned;
                    break;
                }
            }
            if (raiders == null || !SpawnRaiders(map, raiders, center))
                return null;

            assault = LordMaker.MakeNewLord(Faction.OfMechanoids, new LordJob_LastStandAssault(center, scyther, lancer),
                map, raiders.Select(entry => entry.Pawn).Where(pawn => !pawn.Dead));
            return assault;
        }
        catch (Exception exception)
        {
            Log.Error($"背水一战第 {wave} 波支援布置失败：{exception}");
            return null;
        }
        finally
        {
            if (assault == null)
                DiscardDeployment(generated);
        }
    }

    internal static bool StartRealtime(Map map, int seed, out Pawn scyther, out Pawn lancer)
    {
        scyther = lancer = null;
        if (map is not { Disposed: false, CanEverExit: true } || !CanDeploy)
            return false;

        List<Pawn> generated = new();
        bool deployed = false;
        Rand.PushState(Gen.HashCombineInt(seed, 658292));
        try
        {
            Pawn blade = MakeDefender(GDDefOf.Mech_BlackScyther, map, generated, elapsedTicks: null);
            Pawn gun = MakeDefender(GDDefOf.Mech_BlackLancer, map, generated, elapsedTicks: null);
            if (!IsStanding(blade) || !IsStanding(gun) ||
                !LastStandDeployment.TryPlanRealtimeDefenders(map, blade.def, gun.def, out IntVec3 center,
                    out IntVec3 gunCell) ||
                !SpawnAt(map, blade, center, center) || !SpawnAt(map, gun, gunCell, center) ||
                !ShelterBehavior.Start(blade, center, combat: true) ||
                !ShelterBehavior.Start(gun, center, combat: true))
                return false;

            scyther = blade;
            lancer = gun;
            deployed = true;
            return true;
        }
        catch (Exception exception)
        {
            Log.Error($"[GD5ME] 背水一战实时守军布置失败。\n{exception}");
            return false;
        }
        finally
        {
            Rand.PopState();
            if (!deployed)
                DiscardDeployment(generated);
        }
    }

    internal static bool TryDeployRealtimeBatch(Map map, int batchSeed, IReadOnlyList<PawnKindDef> roster,
        IReadOnlyList<IntVec3> cells, IntVec3 center, Pawn scyther, Pawn lancer, ref Lord assault)
    {
        List<Pawn> generated = new(cells.Count);
        bool deployed = false;
        Rand.PushState(batchSeed);
        try
        {
            Faction hive = Faction.OfMechanoids;
            for (int i = 0; i < cells.Count; i++)
            {
                Pawn raider = LastStandForces.GenerateRaider(map, roster[i], hive);
                if (raider != null)
                    generated.Add(raider);
                if (!IsStanding(raider) || !LastStandDeployment.CanSpawnRealtime(map, cells[i], raider.def, center) ||
                    !SpawnAt(map, raider, cells[i], center))
                    return false;
            }

            if (assault != null && map.lordManager.lords.Contains(assault))
                assault.AddPawns(generated);
            else
                assault = LordMaker.MakeNewLord(hive, new LordJob_LastStandAssault(center, scyther, lancer), map, generated);
            Lord deployedLord = assault;
            deployed = deployedLord != null && generated.All(pawn => pawn.GetLord() == deployedLord);
            return deployed;
        }
        catch (Exception exception)
        {
            Log.Error($"[GD5ME] 背水一战实时机械巢机体进场失败。\n{exception}");
            return false;
        }
        finally
        {
            Rand.PopState();
            if (!deployed)
                DiscardDeployment(generated);
        }
    }

    internal static IEnumerable<Gizmo> CombatGizmos(ISelectable target, Pawn scyther, Pawn lancer)
    {
        if (target is Pawn pawn && (pawn == scyther || pawn == lancer) && ShelterBehavior.CombatGizmo(pawn) is { } gizmo)
            yield return gizmo;
    }

    internal static bool Retreat(Pawn pawn) => ShelterBehavior.Leave(pawn);

    internal static bool IsDefender(Pawn pawn, Map map) => pawn is { Spawned: true, Dead: false } &&
        pawn.Map == map && pawn.Faction?.def == GDDefOf.BlackMechanoid &&
        ShelterBehavior.GetJob(pawn) is { FixedCenter.IsValid: true };

    internal static bool IsStanding(Pawn pawn) => pawn is { Dead: false, Destroyed: false, Downed: false };

    private static Pawn MakeDefender(PawnKindDef kind, Map map, List<Pawn> generated, int? elapsedTicks, bool heavier = false)
    {
        const int attempts = 3;
        for (int attempt = 0; attempt < attempts; attempt++)
        {
            Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, GDUtility.BlackMechanoid,
                PawnGenerationContext.NonPlayer, map.Tile, forceGenerateNewPawn: true));
            if (pawn == null)
                continue;

            generated.Add(pawn);
            if (elapsedTicks is int elapsed ? LastStandForces.PrepareDefender(pawn, elapsed, heavier) : IsStanding(pawn))
            {
                if (pawn.TryGetComp<CompBlackFaction>() is { } black)
                    black.inMission = true;
                return pawn;
            }

            DiscardPawn(pawn);
            generated.RemoveAt(generated.Count - 1);
        }
        return null;
    }

    private static bool GenerateWave(Map map, int seed, int wave, int elapsedTicks, IReadOnlyList<List<PawnKindDef>> rosters,
        List<Pawn> generated, List<List<Pawn>> squads)
    {
        for (int team = 0; team < rosters.Count; team++)
        {
            List<PawnKindDef> roster = rosters[team];
            if (roster.NullOrEmpty())
                return false;

            List<Pawn> squad = LastStandForces.MakeGroup(map, seed, wave, team, elapsedTicks, roster);
            generated.AddRange(squad);
            if (squad.Count != roster.Count || squad.Any(pawn => !CanSpawnRaider(pawn)))
                return false;
            squads.Add(squad);
        }
        return true;
    }

    private static bool CanSpawnRaider(Pawn pawn)
    {
        if (pawn == null || pawn.Spawned || pawn.Discarded || pawn.Faction != Faction.OfMechanoids)
            return false;
        return pawn.Dead ? pawn.Corpse is { Spawned: false, Destroyed: false } : !pawn.Destroyed;
    }

    private static bool SpawnRaiders(Map map, IEnumerable<LastStandDeployment.Entry> raiders, IntVec3 center)
    {
        foreach (LastStandDeployment.Entry entry in raiders)
        {
            Pawn pawn = entry.Pawn;
            if (!SpawnAt(map, pawn.Dead ? pawn.Corpse : (Thing)pawn, entry.Cell, center))
                return false;
            if (pawn.Corpse is { Spawned: true } corpse)
                corpse.SetForbiddenIfOutsideHomeArea();
        }
        return true;
    }

    private static bool SpawnAt(Map map, Thing thing, IntVec3 cell, IntVec3 lookAt)
    {
        return GenSpawn.Spawn(thing, cell, map, LastStandDeployment.Facing(cell, lookAt)) is
            { Spawned: true } spawned && spawned.Map == map;
    }

    private static bool BeginOpening(Pawn scyther, Pawn meleeTarget, Pawn lancer, Pawn rangedTarget)
    {
        if (!IsStanding(meleeTarget) || !meleeTarget.Spawned || !scyther.HostileTo(meleeTarget) ||
            !IsStanding(rangedTarget) || !rangedTarget.Spawned || !lancer.HostileTo(rangedTarget))
            return false;

        Verb blade = scyther.meleeVerbs.TryGetMeleeVerb(meleeTarget);
        Job melee = JobGiver_BlackMechShelter.TryGetAttackJob(scyther, meleeTarget);
        Job aim = JobGiver_BlackMechShelter.TryGetAttackJob(lancer, rangedTarget);
        if (melee == null || aim == null || blade == null || !blade.CanHitTarget(meleeTarget))
            return false;

        lancer.jobs.StartJob(aim, JobCondition.InterruptForced);
        if (lancer.CurJob != aim)
            return false;

        // 远程 Job 的起始 Toil 会停步，正式举枪发生在第一个逻辑步。因此在入图时立即执行它。
        lancer.jobs.curDriver.DriverTickInterval(1);
        if (lancer.stances.curStance is not Stance_Warmup)
            return false;
        lancer.rotationTracker.FaceTarget(rangedTarget);

        scyther.jobs.StartJob(melee, JobCondition.InterruptForced);
        // 近战 Job 会先设置寻路目标，再在后续逻辑步挥击。开场直接使用同一个原版近战动词挥击。
        return scyther.CurJob == melee && blade.TryStartCastOn(meleeTarget);
    }

    private static void DiscardDeployment(List<Pawn> pawns)
    {
        // 布置尚未完成时仅清理本次生成的单位，原版会随最后一个队员离开回收其队伍。
        foreach (Pawn pawn in pawns)
            DiscardPawn(pawn);
    }

    private static void DiscardPawn(Pawn pawn)
    {
        if (pawn?.Corpse is { Destroyed: false } corpse)
            corpse.Destroy();
        else if (pawn is { Destroyed: false, Discarded: false })
            pawn.Destroy();
    }
}
