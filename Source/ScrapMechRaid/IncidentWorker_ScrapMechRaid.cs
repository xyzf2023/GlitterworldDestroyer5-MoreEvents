using System;
using System.Collections.Generic;
using System.Linq;
using GD3;
using RimWorld;
using Verse;
using xyzf.GD5ME.HostileMechRefits;

namespace xyzf.GD5ME.ScrapMechRaid;

public sealed class IncidentWorker_ScrapMechRaid : IncidentWorker_RaidEnemy
{
    private bool executing;

    internal bool TryExecuteDebug(Map map)
    {
        if (!Prefs.DevMode || map == null
            || (def.requireColonistsPresent && map.mapPawns.FreeColonistsSpawnedCount == 0))
            return false;

        return TryExecute(new DebugIncidentParms
        {
            target = map,
            points = 10000f
        });
    }

    protected override bool CanFireNowSub(IncidentParms parms)
    {
        return HasRequiredDefs && TryGetRaidFaction(parms, debug: false, out _);
    }

    protected override bool TryResolveRaidFaction(IncidentParms parms)
    {
        if (!TryGetRaidFaction(parms, Prefs.DevMode && parms is DebugIncidentParms, out Faction faction))
            return false;

        // 原始点数用于判断袭击资格，选定派系后再计算实际袭击点数。
        float points = parms.points * MoreEventsMod.RaidStrength.scrapMechRaid;
        if (!float.IsFinite(points) || points <= 0f)
            return false;

        parms.faction = faction;
        parms.points = Math.Max(points, faction.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat));
        return true;
    }

    protected override bool TryExecuteWorker(IncidentParms parms)
    {
        if (executing || !HasRequiredDefs || parms.target is not Map || !HasValidPoints(parms))
            return false;

        IncidentParms raidParms = parms.ShallowCopy();
        raidParms.customLetterLabel = def.letterLabel;
        raidParms.customLetterText = "{BASETEXT}\n\n" + def.letterText;
        raidParms.customLetterDef = def.letterDef;

        // 原版步行袭击在后处理前就已入图，须在同步执行期间先暂停闪毁的入图强化。
        bool previousReinforceNotApply = GDSettings.ReinforceNotApply;
        executing = true;
        try
        {
            GDSettings.ReinforceNotApply = true;
            return base.TryExecuteWorker(raidParms);
        }
        finally
        {
            GDSettings.ReinforceNotApply = previousReinforceNotApply;
            executing = false;
        }
    }

    protected override void PostProcessSpawnedPawns(IncidentParms parms, List<Pawn> pawns)
    {
        // 基类后处理为空，闪毁在其上挂接呼援补丁。本事件只处理原版交回的这批单位。
        HediffDef scrap = GDDefOf.Reinforce_Scrap;
        foreach (Pawn pawn in pawns)
        {
            if (!pawn.RaceProps.IsMechanoid)
                continue;

            // 空投舱和延迟生成队列中的机体也随存档保存此标记，落地时跳过入图强化。
            if (pawn.TryGetComp<CompReinforceHediff>() is CompReinforceHediff reinforcement)
                reinforcement.applied = true;
            pawn.TryGetComp<CompHostileMechRefit>()?.Exclude();

            if (!pawn.health.hediffSet.HasHediff(scrap))
                pawn.health.AddHediff(scrap, pawn.health.hediffSet.GetBrain());
        }
    }

    private bool HasRequiredDefs => def.letterDef != null && GDDefOf.Reinforce_Scrap != null;

    private static bool HasValidPoints(IncidentParms parms) => float.IsFinite(parms.points) && parms.points > 0f;

    private bool TryGetRaidFaction(IncidentParms parms, bool debug, out Faction faction)
    {
        faction = null;
        if (parms.target is not Map map || !map.Tile.Valid || !def.TargetAllowed(map) || !HasValidPoints(parms)
            || Faction.OfMechanoids is not Faction mechanoids
            || (parms.faction != null && parms.faction != mechanoids))
            return false;

        if (!debug)
        {
            // 复用原版编组、最低点数和派系权重检查，仅把候选范围收窄为机械族。
            return PawnGroupMakerUtility.TryGetRandomFactionForCombatPawnGroupWeighted(parms, out faction,
                f => f == mechanoids && base.FactionCanBeGroupSource(f, parms),
                allowNonHostileToPlayer: true, allowHidden: true, allowDefeated: true);
        }

        // 开发测试跳过叙事门槛，保留派系、地图地层和生成所需的编组检查。
        if (mechanoids.def.raidsForbidden
            || mechanoids.def.pawnGroupMakers?.Any(group => group.kindDef == PawnGroupKindDefOf.Combat) != true
            || parms.points < mechanoids.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat)
            || !base.FactionCanBeGroupSource(mechanoids, parms, desperate: true))
            return false;

        faction = mechanoids;
        return true;
    }
}
