using System;
using System.Collections.Generic;
using System.Reflection;
using RimWorld;
using UnityEngine;
using Verse;

namespace xyzf.GD5ME.ChameleonRaid;

internal static class ChameleonDisguiseWeaponUI
{
    private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    private readonly record struct WeaponVerbInfo(VerbProperties[] StandardVerbs, bool HasGizmo);

    private static readonly Dictionary<ThingDef, WeaponVerbInfo> WeaponVerbCache = new();

    private sealed class WeaponGizmo(Pawn pawn, VerbProperties[] verbs) : Command
    {
        public override void GizmoUpdateOnMouseover() => DrawWeaponRanges(pawn, verbs);
    }

    internal static void Register(Action<MethodBase, MethodInfo, MethodInfo> patch)
    {
        patch(typeof(Pawn).GetMethod(nameof(Pawn.GetGizmos)), null, Callback(nameof(AfterPawnGizmos)));
        patch(typeof(Pawn_EquipmentTracker).GetMethod(nameof(Pawn_EquipmentTracker.GetGizmos)),
            Callback(nameof(BeforeEquipmentGizmos)), null);
        patch(typeof(Command_VerbTarget).GetMethod(nameof(Command_VerbTarget.GizmoUpdateOnMouseover)),
            null, Callback(nameof(AfterWeaponGizmoMouseover)));

        Type gearTab = typeof(ITab_Pawn_Gear);
        patch(gearTab.GetProperty(nameof(ITab_Pawn_Gear.IsVisible)).GetMethod, null, Callback(nameof(AfterGearTabVisible)));
        patch(gearTab.GetMethod("ShouldShowEquipment", PrivateInstance), Callback(nameof(BeforeShowEquipment)), null);
        patch(gearTab.GetMethod("TryDrawComfyTemperatureRange", PrivateInstance), null, Callback(nameof(DrawDisguisedEquipment)));
    }

    private static MethodInfo Callback(string name) => typeof(ChameleonDisguiseWeaponUI).GetMethod(name, PrivateStatic);

    private static WeaponVerbInfo GetWeaponVerbInfo(ThingDef weapon)
    {
        if (WeaponVerbCache.TryGetValue(weapon, out WeaponVerbInfo cached))
            return cached;

        List<VerbProperties> standard = new();
        bool hasMelee = false;
        bool checkMelee = weapon.IsMeleeWeapon && !weapon.tools.NullOrEmpty();

        List<VerbProperties> verbs = weapon.Verbs;
        if (verbs != null)
        {
            for (int i = 0; i < verbs.Count; i++)
            {
                VerbProperties verb = verbs[i];
                if (verb.hasStandardCommand)
                    standard.Add(verb);
                if (checkMelee && verb.IsMeleeAttack)
                    hasMelee = true;
            }
        }

        List<Tool> tools = weapon.tools;
        if (tools != null)
        {
            for (int i = 0; i < tools.Count; i++)
            {
                IEnumerable<VerbProperties> toolVerbs = tools[i].VerbsProperties;
                if (toolVerbs == null)
                    continue;
                foreach (VerbProperties verb in toolVerbs)
                {
                    if (verb.hasStandardCommand)
                        standard.Add(verb);
                    if (checkMelee && verb.IsMeleeAttack)
                        hasMelee = true;
                }
            }
        }

        cached = new WeaponVerbInfo(standard.ToArray(), standard.Count > 0 || hasMelee);
        WeaponVerbCache[weapon] = cached;
        return cached;
    }

    private static bool BeforeEquipmentGizmos(Pawn ___pawn, ref IEnumerable<Gizmo> __result)
    {
        if (!Hediff_ChameleonDisguise.HasAnyActive || Hediff_ChameleonDisguise.For(___pawn) == null)
            return true;

        // 伪装期间过滤真实装备的指令，避免显示其武器图标、名称和射程。
        __result = Array.Empty<Gizmo>();
        return false;
    }

    private static void AfterPawnGizmos(Pawn __instance, ref IEnumerable<Gizmo> __result)
    {
        if (!Hediff_ChameleonDisguise.HasAnyActive || __instance.Dead
            || Hediff_ChameleonDisguise.For(__instance) is not { Weapon: { } weapon } disguise
            || !PawnAttackGizmoUtility.CanShowEquipmentGizmos())
        {
            return;
        }

        // 采用原版武器指令的筛选规则，同时只从 Def 读取招式并复用缓存。
        WeaponVerbInfo verbInfo = GetWeaponVerbInfo(weapon);
        if (!verbInfo.HasGizmo || HasSelectedMatchingWeapon(weapon))
            return;

        Command gizmo = disguise.CachedWeaponGizmo ??= MakeWeaponGizmo(__instance, disguise, weapon, verbInfo.StandardVerbs);
        __result = AppendGizmo(__result, gizmo);
    }

    private static IEnumerable<Gizmo> AppendGizmo(IEnumerable<Gizmo> existing, Gizmo extra)
    {
        foreach (Gizmo gizmo in existing)
            yield return gizmo;
        yield return extra;
    }

    private static bool HasSelectedMatchingWeapon(ThingDef weapon)
    {
        bool checkMelee = weapon.IsMeleeWeapon && !weapon.tools.NullOrEmpty();
        List<object> selectedObjects = Find.Selector.SelectedObjectsListForReading;
        for (int i = 0; i < selectedObjects.Count; i++)
        {
            if (selectedObjects[i] is not Pawn { Dead: false } pawn
                || Hediff_ChameleonDisguise.For(pawn) != null
                || pawn.equipment == null)
            {
                continue;
            }

            List<ThingWithComps> equipmentList = pawn.equipment.AllEquipmentListForReading;
            for (int j = 0; j < equipmentList.Count; j++)
            {
                ThingWithComps equipment = equipmentList[j];
                if (equipment.def != weapon || equipment.TryGetComp<CompEquippable>() is not { } equippable)
                    continue;

                List<Verb> allVerbs = equippable.AllVerbs;
                for (int k = 0; k < allVerbs.Count; k++)
                {
                    VerbProperties props = allVerbs[k].verbProps;
                    if (props.hasStandardCommand || (checkMelee && props.IsMeleeAttack))
                        return true;
                }
            }
        }
        return false;
    }

    private static Command MakeWeaponGizmo(Pawn pawn, Hediff_ChameleonDisguise disguise, ThingDef weapon, VerbProperties[] verbs)
    {
        ThingDef stuff = disguise.WeaponStuff;
        var command = new WeaponGizmo(pawn, verbs)
        {
            defaultDesc = WeaponLabel(disguise) + ": " + weapon.description.CapitalizeFirst(),
            icon = Widgets.GetIconFor(weapon, stuff),
            defaultIconColor = stuff != null ? weapon.GetColorForStuff(stuff) : weapon.uiIconColor,
            iconAngle = weapon.uiIconAngle,
            iconOffset = weapon.uiIconOffset,
            iconDrawScale = GenUI.IconDrawScale(weapon),
            hotKey = weapon.IsMeleeWeapon ? KeyBindingDefOf.Misc2 : KeyBindingDefOf.Misc1,
            groupable = false
        };
        command.Disable("CannotOrderNonControlled".Translate());
        return command;
    }

    private static void AfterWeaponGizmoMouseover(Command_VerbTarget __instance)
    {
        if (!Hediff_ChameleonDisguise.HasAnyActive
            || !__instance.drawRadius || __instance.ownerThing?.ParentHolder is not Pawn_EquipmentTracker)
        {
            return;
        }

        // 同时选中持有同款武器的真机时沿用其武器卡，只补画伪装机体的范围。
        ThingDef weapon = __instance.ownerThing.def;
        VerbProperties[] standardVerbs = GetWeaponVerbInfo(weapon).StandardVerbs;
        if (standardVerbs.Length == 0)
            return;

        List<object> selectedObjects = Find.Selector.SelectedObjectsListForReading;
        for (int i = 0; i < selectedObjects.Count; i++)
        {
            if (selectedObjects[i] is Pawn pawn && Hediff_ChameleonDisguise.For(pawn)?.Weapon == weapon)
                DrawWeaponRanges(pawn, standardVerbs);
        }
    }

    private static void DrawWeaponRanges(Pawn pawn, VerbProperties[] verbs)
    {
        if (!pawn.Spawned || pawn.Map != Find.CurrentMap)
            return;

        for (int i = 0; i < verbs.Length; i++)
            verbs[i].DrawRadiusRing(pawn.Position);
    }

    internal static void ApplyDisguisedEquipmentInspectLine(Hediff_ChameleonDisguise disguise, ref string text)
    {
        string prefix = "Equipped".TranslateSimple() + ": ";
        string newLine = Environment.NewLine;

        int lineStart = -1;
        if (!text.NullOrEmpty())
        {
            if (text.StartsWith(prefix, StringComparison.Ordinal))
            {
                lineStart = 0;
            }
            else
            {
                int found = text.IndexOf(newLine + prefix, StringComparison.Ordinal);
                if (found >= 0)
                    lineStart = found + newLine.Length;
            }
        }

        if (disguise.Weapon == null)
        {
            if (lineStart < 0)
                return;

            int lineEnd = text.IndexOf(newLine, lineStart, StringComparison.Ordinal);
            if (lineEnd >= 0)
            {
                text = text.Remove(lineStart, lineEnd + newLine.Length - lineStart);
            }
            else if (lineStart >= newLine.Length)
            {
                text = text.Substring(0, lineStart - newLine.Length);
            }
            else
            {
                text = string.Empty;
            }
            return;
        }

        string replacement = prefix + WeaponLabel(disguise);
        if (lineStart < 0)
        {
            text = text.NullOrEmpty() ? replacement : text + newLine + replacement;
            return;
        }

        int endIdx = text.IndexOf(newLine, lineStart, StringComparison.Ordinal);
        if (endIdx < 0)
            text = text.Substring(0, lineStart) + replacement;
        else
            text = text.Substring(0, lineStart) + replacement + text.Substring(endIdx);
    }

    private static void AfterGearTabVisible(ref bool __result)
    {
        if (!__result && Hediff_ChameleonDisguise.HasAnyActive && SelectedDisguise()?.Weapon != null)
            __result = true;
    }

    private static bool BeforeShowEquipment(Pawn p, ref bool __result)
    {
        if (!Hediff_ChameleonDisguise.HasAnyActive || Hediff_ChameleonDisguise.For(p) == null)
            return true;

        __result = false;
        return false;
    }

    private static void DrawDisguisedEquipment(ref float curY, float width)
    {
        if (!Hediff_ChameleonDisguise.HasAnyActive || SelectedDisguise() is not { Weapon: { } weapon } disguise)
            return;

        ThingDef stuff = disguise.WeaponStuff;
        // 装备栏使用定义绘制单个只读条目，沿用原版其余装备页内容。
        Widgets.ListSeparator(ref curY, width, "Equipment".Translate());
        Widgets.InfoCardButton(width - 24f, curY, weapon, stuff);
        Rect row = new(0f, curY, width - 24f, 28f);
        Widgets.DrawHighlightIfMouseover(row);
        Widgets.ThingIcon(new Rect(4f, curY, 28f, 28f), weapon, stuff);

        string label = WeaponLabel(disguise);
        using (new TextBlock(ITab_Pawn_Gear.ThingLabelColor, TextAnchor.MiddleLeft, false))
        {
            Rect labelRect = new(36f, curY, row.width - 96f, row.height);
            Widgets.Label(labelRect, label.Truncate(labelRect.width));
        }
        using (new TextBlock(TransferableOneWayWidget.ItemMassColor, TextAnchor.MiddleLeft, false))
            Widgets.Label(new Rect(row.xMax - 60f, curY, 60f, row.height), weapon.GetStatValueAbstract(StatDefOf.Mass, stuff).ToStringMass());

        if (Mouse.IsOver(row))
            TooltipHandler.TipRegion(row, label + "\n\n" + weapon.description.CapitalizeFirst());
        curY += row.height;
    }

    private static Hediff_ChameleonDisguise SelectedDisguise() => Hediff_ChameleonDisguise.For(Find.Selector.SingleSelectedThing as Pawn);

    private static string WeaponLabel(Hediff_ChameleonDisguise disguise)
    {
        return disguise.CachedWeaponLabel ??= GenLabel.ThingLabel(disguise.Weapon, disguise.WeaponStuff).CapitalizeFirst();
    }
}
