using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using RimWorld;
using UnityEngine;
using Verse;

namespace xyzf.GD5ME.ChameleonRaid;

internal static class ChameleonDisguiseVisuals
{
    private const BindingFlags InstancePrivate = BindingFlags.Instance | BindingFlags.NonPublic;
    private const BindingFlags StaticPrivate = BindingFlags.Static | BindingFlags.NonPublic;
    private static readonly ConditionalWeakTable<PawnKindDef, Appearance> Appearances = new();

    internal sealed record Appearance(Graphic Body, Graphic Silhouette, Graphic_Shadow SpecialShadow)
    {
        private Graphic silhouetteMaterialGraphic;

        internal Graphic GetSilhouetteMaterialGraphic() => silhouetteMaterialGraphic ??=
            Silhouette.GetColoredVersion(ShaderDatabase.Silhouette, Color.white, Color.white);
    }

    internal static void Register(Action<MethodBase, MethodInfo, MethodInfo> patch)
    {
        Type patches = typeof(ChameleonDisguiseVisuals);
        patch(typeof(PawnRenderNode_AnimalPart).GetMethod(nameof(PawnRenderNode_AnimalPart.GraphicFor), [typeof(Pawn)]),
            patches.GetMethod(nameof(GetDisguisedBody), StaticPrivate), null);
        patch(typeof(PawnRenderer).GetMethod("DrawShadowInternal", InstancePrivate),
            patches.GetMethod(nameof(DrawDisguisedShadow), StaticPrivate), null);
        patch(typeof(PawnRenderer).GetMethod(nameof(PawnRenderer.RenderPawnAt)),
            null, patches.GetMethod(nameof(SetDisguisedSilhouette), StaticPrivate));
        patch(typeof(SilhouetteUtility).GetMethod("GetCachedSilhouetteData", StaticPrivate),
            patches.GetMethod(nameof(GetDisguisedSilhouetteMaterial), StaticPrivate), null);
    }

    internal static bool CanDisplay(PawnKindDef kind) => FindBodyData(kind, out _) != null;

    internal static bool CanResolve(PawnKindDef kind) => kind != null && Appearances.GetValue(kind, CreateAppearance).Body != null;

    internal static void Refresh(Pawn pawn) => pawn.Drawer.renderer.SetAllGraphicsDirty();

    private static GraphicData FindBodyData(PawnKindDef kind, out PawnKindLifeStage stage)
    {
        if (kind?.lifeStages is { } stages)
        {
            // 优先使用机型后期的常规机体贴图，避免把新培育外观当作袭击机体。
            for (int index = stages.Count - 1; index >= 0; index--)
            {
                stage = stages[index];
                GraphicData body = kind.fixedGender == Gender.Female && IsDrawable(stage?.femaleGraphicData)
                    ? stage.femaleGraphicData
                    : stage?.bodyGraphicData;
                if (IsDrawable(body))
                    return body;
            }
        }

        stage = null;
        GraphicData raceGraphic = kind?.race?.graphicData;
        return IsDrawable(raceGraphic) ? raceGraphic : null;
    }

    private static bool IsDrawable(GraphicData data) => data is { graphicClass: not null, texPath.Length: > 0 }
        && float.IsFinite(data.drawSize.x) && data.drawSize.x > 0f
        && float.IsFinite(data.drawSize.y) && data.drawSize.y > 0f;

    private static Appearance CreateAppearance(PawnKindDef kind)
    {
        Graphic body = FindBodyData(kind, out PawnKindLifeStage stage)?.Graphic;
        if (!HasDrawableMaterial(body))
            return new Appearance(null, null, null);

        Graphic silhouette = IsDrawable(stage?.silhouetteGraphicData) ? stage.silhouetteGraphicData.Graphic : null;
        if (!HasDrawableMaterial(silhouette))
            silhouette = body;

        ShadowData shadow = kind.race.race.specialShadowData;
        return new Appearance(body, silhouette, shadow == null ? null : new Graphic_Shadow(shadow));
    }

    private static bool HasDrawableMaterial(Graphic graphic)
    {
        if (graphic == null)
            return false;

        // 模组图形可以随机选取材质，验证贴图不消耗玩法随机数。
        Rand.PushState();
        try
        {
            Material material = graphic.MatSouth;
            return material != null && material != BaseContent.BadMat && material.mainTexture != null;
        }
        finally
        {
            Rand.PopState();
        }
    }

    private static Appearance AppearanceFor(Pawn pawn)
    {
        if (!Hediff_ChameleonDisguise.HasAnyActive || pawn.Dead
            || Hediff_ChameleonDisguise.For(pawn) is not { } disguise)
            return null;

        if (!disguise.AppearanceResolved)
        {
            Appearance resolved = Appearances.GetValue(disguise.DisguiseKind, CreateAppearance);
            disguise.CachedAppearance = resolved.Body == null ? null : resolved;
            disguise.AppearanceResolved = true;
        }
        return disguise.CachedAppearance;
    }

    private static bool GetDisguisedBody(PawnRenderNode_AnimalPart __instance, Pawn pawn, ref Graphic __result)
    {
        if (!Hediff_ChameleonDisguise.HasAnyActive || __instance.Props.tagDef != PawnRenderNodeTagDefOf.Body
            || AppearanceFor(pawn) is not { } appearance)
            return true;

        // 原版机体节点同时用此图形选取方向材质和确定网格尺寸。
        __result = appearance.Body;
        return false;
    }

    private static bool DrawDisguisedShadow(Pawn ___pawn, Vector3 drawLoc)
    {
        if (!Hediff_ChameleonDisguise.HasAnyActive || AppearanceFor(___pawn) is not { } appearance || ___pawn.Flying
            || ___pawn.Swimming || ___pawn.DrawNonHumanlikeSwimmingGraphic
            || (appearance.SpecialShadow == null && ___pawn.RaceProps.specialShadowData == null))
            return true;

        appearance.SpecialShadow?.Draw(drawLoc, Rot4.North, ___pawn);
        appearance.Body.ShadowGraphic?.Draw(drawLoc, Rot4.North, ___pawn);
        return false;
    }

    private static void SetDisguisedSilhouette(Pawn ___pawn, ref Graphic ___silhouetteGraphic)
    {
        if (Hediff_ChameleonDisguise.HasAnyActive && AppearanceFor(___pawn) is { } appearance)
            ___silhouetteGraphic = appearance.Silhouette;
    }

    private static bool GetDisguisedSilhouetteMaterial(Thing thing, ref (Mesh mesh, Material material) __result)
    {
        if (!Hediff_ChameleonDisguise.HasAnyActive || thing is not Pawn pawn || AppearanceFor(pawn) is not { } appearance)
            return true;

        // 原版按真实种族缓存剪影材质。按伪装型号缓存，避免同种魔君在不同伪装间串用材质。
        Graphic graphic = appearance.GetSilhouetteMaterialGraphic();
        __result = pawn.Rotation == Rot4.West
            ? (MeshPool.GridPlaneFlip(Vector2.one), graphic.MatAt(Rot4.West, pawn))
            : (MeshPool.GridPlane(Vector2.one), graphic.MatAt(Rot4.East, pawn));
        return false;
    }
}
