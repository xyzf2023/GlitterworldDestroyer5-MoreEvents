using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RimWorld;
using UnityEngine;
using Verse;

namespace xyzf.GD5ME.ChameleonRaid;

internal static class ChameleonDisguiseWeaponUI
{
    private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    private sealed class WeaponGizmo(Pawn pawn, IReadOnlyList<VerbProperties> verbs) : Command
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
        patch(typeof(Pawn).GetMethod(nameof(Pawn.GetInspectString)), null, Callback(nameof(AfterInspectString)));

        Type gearTab = typeof(ITab_Pawn_Gear);
        patch(gearTab.GetProperty(nameof(ITab_Pawn_Gear.IsVisible)).GetMethod, null, Callback(nameof(AfterGearTabVisible)));
        patch(gearTab.GetMethod("ShouldShowEquipment", PrivateInstance), Callback(nameof(BeforeShowEquipment)), null);
        patch(gearTab.GetMethod("TryDrawComfyTemperatureRange", PrivateInstance), null, Callback(nameof(DrawDisguisedEquipment)));
    }

    private static MethodInfo Callback(string name) => typeof(ChameleonDisguiseWeaponUI).GetMethod(name, PrivateStatic);

    private static bool BeforeEquipmentGizmos(Pawn ___pawn, ref IEnumerable<Gizmo> __result)
    {
        if (Hediff_ChameleonDisguise.For(___pawn) == null)
            return true;

        // 伪装期间过滤真实装备的指令，避免显示其武器图标、名称和射程。
        __result = [];
        return false;
    }

    private static void AfterPawnGizmos(Pawn __instance, ref IEnumerable<Gizmo> __result)
    {
        if (__instance.Dead || Hediff_ChameleonDisguise.For(__instance) is not { Weapon: { } weapon } disguise
            || !PawnAttackGizmoUtility.CanShowEquipmentGizmos())
            return;

        // 采用原版武器指令的筛选规则，同时只从 Def 读取招式。
        IReadOnlyList<VerbProperties> standardVerbs = [.. WeaponVerbs(weapon).Where(verb => verb.hasStandardCommand)];
        if (standardVerbs.Count == 0 && !(weapon.IsMeleeWeapon && !weapon.tools.NullOrEmpty()
            && WeaponVerbs(weapon).Any(verb => verb.IsMeleeAttack)))
            return;

        if (HasSelectedMatchingWeapon(weapon))
            return;

        __result = __result.Append(MakeWeaponGizmo(__instance, weapon, disguise.WeaponStuff, standardVerbs));
    }

    private static IEnumerable<VerbProperties> WeaponVerbs(ThingDef weapon)
    {
        return weapon.Verbs.Concat(weapon.tools?.SelectMany(tool => tool.VerbsProperties) ?? []);
    }

    private static bool HasSelectedMatchingWeapon(ThingDef weapon)
    {
        foreach (object selected in Find.Selector.SelectedObjectsListForReading)
        {
            if (selected is not Pawn { Dead: false } pawn || Hediff_ChameleonDisguise.For(pawn) != null
                || pawn.equipment == null)
                continue;

            foreach (ThingWithComps equipment in pawn.equipment.AllEquipmentListForReading)
            {
                if (equipment.def != weapon || equipment.TryGetComp<CompEquippable>() is not { } equippable)
                    continue;

                if (equippable.AllVerbs.Any(verb => verb.verbProps.hasStandardCommand
                    || (weapon.IsMeleeWeapon && !weapon.tools.NullOrEmpty() && verb.verbProps.IsMeleeAttack)))
                    return true;
            }
        }
        return false;
    }

    private static Gizmo MakeWeaponGizmo(Pawn pawn, ThingDef weapon, ThingDef stuff, IReadOnlyList<VerbProperties> verbs)
    {
        var command = new WeaponGizmo(pawn, verbs)
        {
            defaultDesc = WeaponLabel(weapon, stuff) + ": " + weapon.description.CapitalizeFirst(),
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
        if (!__instance.drawRadius || __instance.ownerThing?.ParentHolder is not Pawn_EquipmentTracker)
            return;

        // 同时选中持有同款武器的真机时沿用其武器卡，只补画伪装机体的范围。
        ThingDef weapon = __instance.ownerThing.def;
        foreach (object selected in Find.Selector.SelectedObjectsListForReading)
        {
            if (selected is Pawn pawn && Hediff_ChameleonDisguise.For(pawn)?.Weapon == weapon)
                DrawWeaponRanges(pawn, WeaponVerbs(weapon).Where(verb => verb.hasStandardCommand));
        }
    }

    private static void DrawWeaponRanges(Pawn pawn, IEnumerable<VerbProperties> verbs)
    {
        if (!pawn.Spawned || pawn.Map != Find.CurrentMap)
            return;

        foreach (VerbProperties verb in verbs)
            verb.DrawRadiusRing(pawn.Position);
    }

    private static void AfterInspectString(Pawn __instance, ref string __result)
    {
        if (Hediff_ChameleonDisguise.For(__instance) is not { } disguise)
            return;

        string prefix = "Equipped".TranslateSimple() + ": ";
        List<string> lines = __result.NullOrEmpty() ? [] : [.. __result.Split(Environment.NewLine)];
        int equippedLine = lines.FindIndex(line => line.StartsWith(prefix, StringComparison.Ordinal));
        if (disguise.Weapon is not { } weapon)
        {
            if (equippedLine < 0)
                return;
            lines.RemoveAt(equippedLine);
        }
        else
        {
            string replacement = prefix + WeaponLabel(weapon, disguise.WeaponStuff);
            if (equippedLine >= 0)
                lines[equippedLine] = replacement;
            else
                lines.Add(replacement);
        }
        __result = string.Join(Environment.NewLine, lines);
    }

    private static void AfterGearTabVisible(ref bool __result)
    {
        if (!__result && SelectedDisguise()?.Weapon != null)
            __result = true;
    }

    private static bool BeforeShowEquipment(Pawn p, ref bool __result)
    {
        if (Hediff_ChameleonDisguise.For(p) == null)
            return true;

        __result = false;
        return false;
    }

    private static void DrawDisguisedEquipment(ref float curY, float width)
    {
        if (SelectedDisguise() is not { Weapon: { } weapon } disguise)
            return;

        ThingDef stuff = disguise.WeaponStuff;
        // 装备栏使用定义绘制单个只读条目，沿用原版其余装备页内容。
        Widgets.ListSeparator(ref curY, width, "Equipment".Translate());
        Widgets.InfoCardButton(width - 24f, curY, weapon, stuff);
        Rect row = new(0f, curY, width - 24f, 28f);
        Widgets.DrawHighlightIfMouseover(row);
        Widgets.ThingIcon(new Rect(4f, curY, 28f, 28f), weapon, stuff);

        string label = WeaponLabel(weapon, stuff);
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

    private static string WeaponLabel(ThingDef weapon, ThingDef stuff) => GenLabel.ThingLabel(weapon, stuff).CapitalizeFirst();
}
