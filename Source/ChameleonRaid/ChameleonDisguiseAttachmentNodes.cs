using System.Collections.Generic;
using GD3;
using RimWorld;
using UnityEngine;
using Verse;

namespace xyzf.GD5ME.ChameleonRaid;

public sealed class ChameleonDisguiseAttachmentNodes : DynamicPawnRenderNodeSetup
{
    public override bool HumanlikeOnly => false;

    public override IEnumerable<(PawnRenderNode node, PawnRenderNode parent)> GetDynamicNodes(Pawn pawn,
        PawnRenderTree tree)
    {
        if (Hediff_ChameleonDisguise.For(pawn)?.DisguiseKind?.race is not ThingDef race)
            yield break;

        foreach (CompProperties comp in race.comps)
        {
            switch (comp)
            {
                // 派生的巢母历练浮游炮只为满足条件的玩家机体显示，敌对伪装不接入。
                case CompProperties_FloatingCannon floating when floating.GetType() == typeof(CompProperties_FloatingCannon):
                    foreach (AttachmentNode node in TurretNodes(pawn, tree, floating.renderNodeProperties,
                        floating.turretDef, floating))
                        yield return (node, null);
                    break;
                case CompProperties_TurretGun turret:
                    // 原版只绘制声明了渲染节点的炮座。巢母的内置电荷炮没有独立节点。
                    foreach (AttachmentNode node in TurretNodes(pawn, tree, turret.renderNodeProperties, turret.turretDef))
                        yield return (node, null);
                    break;
            }
        }

        if (race.defName == "Mech_BlackApocriton" && race.race.renderTree?.root?.children is { } rootChildren)
        {
            PawnRenderNodeProperties cane = rootChildren.Find(node => node.workerClass == typeof(PawnRenderNodeWorker_Cane));
            if (cane != null)
                yield return (new AttachmentNode(pawn, tree, cane, requireStanding: true), null);
        }
    }

    private static IEnumerable<AttachmentNode> TurretNodes(Pawn pawn, PawnRenderTree tree,
        List<PawnRenderNodeProperties> renderNodes, ThingDef turret, CompProperties_FloatingCannon floating = null)
    {
        if (renderNodes == null || turret?.graphicData?.texPath is not { Length: > 0 } path)
            yield break;

        foreach (PawnRenderNodeProperties node in renderNodes)
        {
            if (node.workerClass == typeof(PawnRenderNodeWorker_TurretGun)
                || node.workerClass == typeof(PawnRenderNodeWorker_FloatingCannon))
                yield return new AttachmentNode(pawn, tree, node, turretPath: path, floating: floating);
        }
    }

    private sealed class AttachmentNode(Pawn pawn, PawnRenderTree tree, PawnRenderNodeProperties source,
        bool requireStanding = false, string turretPath = null, CompProperties_FloatingCannon floating = null)
        : PawnRenderNode(pawn, new PawnRenderNodeProperties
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
        }, tree)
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
