using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace xyzf.GD5ME.LostAssaultTyrant;

public sealed class IncidentWorker_LostAssaultTyrant : IncidentWorker
{
    internal const string IncidentDefName = "GD5ME_LostAssaultTyrant";

    private const string SequenceDefName = "GD5ME_LostAssaultTyrantSequence";

    private static ThingDef cachedSequenceDef;
    private static bool sequenceDefResolved;

    internal string ExecuteDebug(Map map)
    {
        if (!Prefs.DevMode)
        {
            return "开发者模式未启用。";
        }

        DebugIncidentParms parms = new() { target = map };
        return TryExecute(parms) ? null : parms.FailureReason;
    }

    protected override bool CanFireNowSub(IncidentParms parms)
    {
        return GetContextFailure(parms, debug: false, out Map map, out _, out ThingDef sequenceDef) == null
            && !HasActiveSequence(sequenceDef) && LostAssaultTyrantSite.HasDestination(map);
    }

    protected override bool TryExecuteWorker(IncidentParms parms)
    {
        DebugIncidentParms debugParms = Prefs.DevMode ? parms as DebugIncidentParms : null;
        string failure;
        try
        {
            failure = Execute(parms, debugParms != null);
        }
        catch (Exception exception) when (debugParms != null)
        {
            Log.Error($"[GD5ME]迷路的强袭暴君测试执行异常：{exception}");
            failure = $"启动事件时发生异常（{exception.GetType().Name}），详情见开发者日志。";
        }

        if (debugParms != null)
        {
            debugParms.FailureReason = failure;
        }

        return failure == null;
    }

    private string Execute(IncidentParms parms, bool debug)
    {
        string failure = GetContextFailure(parms, debug, out Map map, out LostAssaultTyrantGameComponent state,
            out ThingDef sequenceDef);
        if (failure != null)
        {
            return failure;
        }

        if (!debug && !state.CanStartNaturally)
        {
            return "本存档暂不能自然触发此事件。";
        }

        if (HasActiveSequence(sequenceDef))
        {
            return "本存档已有一次演出正在进行。";
        }

        if (!LostAssaultTyrantSite.TryFind(map, out IntVec3 start, out IntVec3 destination))
        {
            return "当前地图没有合适的室内目标格。目标格须位于家园区内，已揭雾、可站立且未被建筑占用。";
        }

        bool committed = TryStartSequence(map, sequenceDef, start, destination);
        if (committed && !debug)
        {
            state.MarkOccurred();
        }
        return committed ? null : $"演出对象未能在选定的地图边缘格 {start} 生成。";
    }

    private bool TryStartSequence(Map map, ThingDef sequenceDef, IntVec3 start, IntVec3 destination)
    {
        LostAssaultTyrantSequence sequence = (LostAssaultTyrantSequence)ThingMaker.MakeThing(sequenceDef);
        sequence.Initialize(start, destination);
        ChoiceLetter letter = null;
        try
        {
            // 演出体可与起点原有物体共存，直接登记生成以避免生成器清理同格物体。
            sequence.Position = start;
            sequence.SpawnSetup(map, respawningAfterLoad: false);
            if (!sequence.Spawned)
            {
                return false;
            }

            letter = LetterMaker.MakeLetter(def.letterLabel, def.letterText, def.letterDef, new LookTargets(sequence));
            Find.LetterStack.ReceiveLetter(letter);
            sequence.BeginTravel(letter);
            return true;
        }
        catch
        {
            if (sequence.Spawned)
            {
                sequence.Destroy();
            }

            if (letter != null)
            {
                if (Find.LetterStack.LettersListForReading.Contains(letter))
                {
                    Find.LetterStack.RemoveLetter(letter);
                }

                Find.Archive.Remove(letter);
            }

            throw;
        }
    }

    private string GetContextFailure(IncidentParms parms, bool debug, out Map map, out LostAssaultTyrantGameComponent state,
        out ThingDef sequenceDef)
    {
        map = parms.target as Map;
        Game game = Current.Game;
        state = game?.GetComponent<LostAssaultTyrantGameComponent>();
        if (!sequenceDefResolved)
        {
            sequenceDefResolved = true;
            cachedSequenceDef = DefDatabase<ThingDef>.GetNamedSilentFail(SequenceDefName);
        }
        sequenceDef = cachedSequenceDef;

        if (map == null || map.Disposed || game == null || !game.Maps.Contains(map))
        {
            return "当前地图无效或尚未加载。";
        }

        if (map.Tile.Valid && map.Tile.LayerDef.isSpace)
        {
            return "当前地图位于太空，无法触发此事件。";
        }

        if (state == null)
        {
            return "当前存档的事件状态组件未初始化。";
        }

        if (!debug && !(state.CanStartNaturally && map.IsPlayerHome))
        {
            return "当前存档或地图不符合自然触发条件。";
        }

        if (sequenceDef == null)
        {
            return $"未加载演出对象定义 {SequenceDefName}。";
        }

        if (sequenceDef.thingClass != typeof(LostAssaultTyrantSequence))
        {
            return $"演出对象定义 {SequenceDefName} 的类型配置不正确。";
        }

        if (def.GetModExtension<LostAssaultTyrantLetterSettings>() is not { IsValid: true })
        {
            return "事件缺少接近或离去时所需的信件标题或正文。";
        }

        return LostAssaultTyrantVisuals.MissingAssetReason();
    }

    private static bool HasActiveSequence(ThingDef sequenceDef)
    {
        List<Map> maps = Find.Maps;
        for (int i = 0; i < maps.Count; i++)
        {
            Map map = maps[i];
            if (!map.Disposed && map.listerThings.AnyThingWithDef(sequenceDef))
                return true;
        }
        return false;
    }
}
