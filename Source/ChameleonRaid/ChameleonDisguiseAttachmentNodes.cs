using System;
using System.Collections.Generic;
using GD3;
using RimWorld;
using UnityEngine;
using Verse;

namespace xyzf.GD5ME.ChameleonRaid;

public sealed class ChameleonDisguiseAttachmentNodes : DynamicPawnRenderNodeSetup
{
    private static readonly Dictionary<PawnRenderNodeProperties, PawnRenderNodeProperties> ClonedPropsCache = new();

    public override bool HumanlikeOnly => false;

    public override IEnumerable<(PawnRenderNode node, PawnRenderNode parent)> GetDynamicNodes(Pawn pawn,
        PawnRenderTree tree)
    {
        if (!Hediff_ChameleonDisguise.HasAnyActive
            || Hediff_ChameleonDisguise.For(pawn)?.DisguiseKind?.race is not ThingDef race)
            return Array.Empty<(PawnRenderNode, PawnRenderNode)>();

        List<(PawnRenderNode node, PawnRenderNode parent)> result = null;
        List<CompProperties> comps = race.comps;
        for (int i = 0; i < comps.Count; i++)
        {
            switch (comps[i])
            {
                // 派生的巢母历练浮游炮只为满足条件的玩家机体显示，敌对伪装不接入。
                case CompProperties_FloatingCannon floating when floating.GetType() == typeof(CompProperties_FloatingCannon):
                    AddTurretNodes(pawn, tree, floating.renderNodeProperties, floating.turretDef, floating, ref result);
                    break;
                case CompProperties_TurretGun turret:
                    // 原版只绘制声明了渲染节点的炮座。巢母的内置电荷炮没有独立节点。
                    AddTurretNodes(pawn, tree, turret.renderNodeProperties, turret.turretDef, null, ref result);
                    break;
            }
        }

        if (race.defName == "Mech_BlackApocriton" && race.race.renderTree?.root?.children is { } rootChildren)
        {
            for (int i = 0; i < rootChildren.Count; i++)
            {
                PawnRenderNodeProperties cane = rootChildren[i];
                if (cane.workerClass == typeof(PawnRenderNodeWorker_Cane))
                {
                    (result ??= new()).Add((new AttachmentNode(pawn, tree, cane, requireStanding: true), null));
                    break;
                }
            }
        }

        return (IEnumerable<(PawnRenderNode, PawnRenderNode)>)result ?? Array.Empty<(PawnRenderNode, PawnRenderNode)>();
    }

    private static void AddTurretNodes(Pawn pawn, PawnRenderTree tree,
        List<PawnRenderNodeProperties> renderNodes, ThingDef turret, CompProperties_FloatingCannon floating,
        ref List<(PawnRenderNode node, PawnRenderNode parent)> result)
    {
        if (renderNodes == null || turret?.graphicData?.texPath is not { Length: > 0 } path)
            return;

        for (int i = 0; i < renderNodes.Count; i++)
        {
            PawnRenderNodeProperties node = renderNodes[i];
            if (node.workerClass == typeof(PawnRenderNodeWorker_TurretGun)
                || node.workerClass == typeof(PawnRenderNodeWorker_FloatingCannon))
                (result ??= new()).Add((new AttachmentNode(pawn, tree, node, turretPath: path, floating: floating), null));
        }
    }

    private static PawnRenderNodeProperties GetCachedProps(PawnRenderNodeProperties source)
    {
        if (!ClonedPropsCache.TryGetValue(source, out PawnRenderNodeProperties cached))
        {
            cached = new PawnRenderNodeProperties
            {
                workerClass = typeof(AttachmentWorker),
                parentTagDef = source.parentTagDef,
                texPath = source.texPath,
                shaderTypeDef = source.shaderTypeDef,
                skipFlag = source.skipFlag,
                visibleFacing = source.visibleFacing,
                pawnType = PawnRenderNodeProperties.RenderNodePawnType.Any,
                rotDrawMode = source.rotDrawMode,
                color = source.color,
                colorRGBPostFactor = source.colorRGBPostFactor,
                baseLayer = source.baseLayer,
                drawData = source.drawData,
                drawSize = source.drawSize,
                overrideMeshSize = source.overrideMeshSize,
                flipGraphic = source.flipGraphic,
                rotateIndependently = source.rotateIndependently,
                oppositeFacingLayerWhenFlipped = source.oppositeFacingLayerWhenFlipped,
                debugLabel = source.debugLabel
            };
            ClonedPropsCache[source] = cached;
        }
        return cached;
    }

    private sealed class AttachmentNode(Pawn pawn, PawnRenderTree tree, PawnRenderNodeProperties source,
        bool requireStanding = false, string turretPath = null, CompProperties_FloatingCannon floating = null)
        : PawnRenderNode(pawn, GetCachedProps(source), tree)
    {
        internal bool RequireStanding { get; } = requireStanding;
        internal CompProperties_FloatingCannon Floating { get; } = floating;

        public override Graphic GraphicFor(Pawn pawn) => turretPath == null ? base.GraphicFor(pawn)
            : GraphicDatabase.Get<Graphic_Single>(turretPath, ShaderDatabase.Cutout);
    }

    public sealed class AttachmentWorker : PawnRenderNodeWorker
    {
        public override bool CanDrawNow(PawnRenderNode node, PawnDrawParms parms)
        {
            return !parms.Portrait && parms.pawn.Spawned && !parms.pawn.Dead
                && (!(node is AttachmentNode { RequireStanding: true }) || !parms.pawn.Downed)
                && base.CanDrawNow(node, parms);
        }

        public override Vector3 OffsetFor(PawnRenderNode node, PawnDrawParms parms, out Vector3 pivot)
        {
            Vector3 offset = base.OffsetFor(node, parms, out pivot);
            if (node is AttachmentNode { Floating: { } floating })
            {
                // GD5 的浮游炮每刻环绕一度。这里只计算贴图方位。
                float radians = (Find.TickManager.TicksGame % 360 + floating.angle) * Mathf.Deg2Rad;
                offset += new Vector3(Mathf.Cos(radians), 0f, Mathf.Sin(radians)) * floating.offset;
            }
            return offset;
        }
    }
}
