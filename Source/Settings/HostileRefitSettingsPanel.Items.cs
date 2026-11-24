using System.Collections.Generic;
using UnityEngine;
using Verse;
using xyzf.GD5ME.HostileMechRefits;

namespace xyzf.GD5ME.Settings;

internal sealed partial class HostileRefitSettingsPanel
{
    private const float ItemPadding = 4f;
    private const float ItemIconSize = 28f;
    private const float ItemControlHeight = 28f;
    private const float ItemGap = 8f;
    private const float ItemColumnGap = 12f;
    private const float ItemWeightWidth = 96f;
    private const float ItemCheckboxSize = 24f;
    private const float MinimumInlineNameWidth = 128f;

    private bool showSpecialItems = true;
    private bool showGeneralItems = true;
    private bool showBlacklisted = true;

    private SpecialItemEntry[] cachedSpecialItems;
    private ItemGridEntry[] cachedGeneralItems;
    private ItemGridEntry[] cachedBlacklistedItems;

    private void ResetItemSections()
    {
        showSpecialItems = true;
        showGeneralItems = true;
        showBlacklisted = true;
        cachedSpecialItems = null;
        cachedGeneralItems = null;
        cachedBlacklistedItems = null;
    }

    private void EnsureItemCache()
    {
        if (cachedSpecialItems != null)
            return;

        IReadOnlyList<HostileMechRefitPool.Refit> allowed = HostileMechRefitPool.Allowed;
        List<SpecialItemEntry> special = new();
        List<ItemGridEntry> general = new(allowed.Count);
        for (int i = 0; i < allowed.Count; i++)
        {
            HostileMechRefitPool.Refit item = allowed[i];
            string controlName = ControlPrefix + "item." + item.Id;
            if (item.IsSpecial)
                special.Add(new SpecialItemEntry(item, controlName));
            else
                general.Add(new ItemGridEntry(item.Label, item.ItemDef, item.Id, controlName));
        }
        cachedSpecialItems = special.ToArray();
        cachedGeneralItems = general.ToArray();

        IReadOnlyList<Def> blacklisted = HostileMechRefitPool.Blacklisted;
        ItemGridEntry[] blacklistedEntries = new ItemGridEntry[blacklisted.Count];
        for (int i = 0; i < blacklisted.Count; i++)
        {
            Def def = blacklisted[i];
            blacklistedEntries[i] = new ItemGridEntry(def.LabelCap.ToString(), def);
        }
        cachedBlacklistedItems = blacklistedEntries;
    }

    private void DrawItems(EventSettingsListing ui, HostileRefitSettings settings)
    {
        EnsureItemCache();

        DrawItemFoldout(ui, "GD5ME_HostileRefitSpecialItems".Translate(), ref showSpecialItems,
            "GD5ME_HostileRefitSpecialItemsTip".Translate());
        if (showSpecialItems)
            DrawSpecialItems(ui, settings);

        ui.Gap();
        DrawItemFoldout(ui, "GD5ME_HostileRefitGeneralItems".Translate(), ref showGeneralItems,
            "GD5ME_HostileRefitGeneralItemsTip".Translate());
        if (showGeneralItems)
        {
            ui.Check("GD5ME_HostileRefitEditItemWeights".Translate(), ref settings.editItemWeights,
                "GD5ME_HostileRefitEditItemWeightsTip".Translate());
            DrawItemGrid(ui, cachedGeneralItems, settings);
        }

        ui.Gap();
        ui.Foldout("GD5ME_HostileRefitBlacklisted".Translate(), ref showBlacklisted,
            "GD5ME_HostileRefitBlacklistedTip".Translate());
        if (showBlacklisted)
            DrawItemGrid(ui, cachedBlacklistedItems);
    }

    private void DrawItemFoldout(EventSettingsListing ui, string label, ref bool open, string description)
    {
        bool wasOpen = open;
        ui.Foldout(label, ref open, description);
        if (wasOpen && !open)
        {
            CommitPending();
            GUI.FocusControl(null);
        }
    }

    private void DrawSpecialItems(EventSettingsListing ui, HostileRefitSettings settings)
    {
        string disabled = "GD5ME_HostileRefitModeDisabled".Translate();
        string guaranteed = "GD5ME_HostileRefitModeGuaranteed".Translate();
        string optional = "GD5ME_HostileRefitModeOptional".Translate();
        string disabledTip = "GD5ME_HostileRefitModeDisabledTip".Translate();
        string guaranteedTip = "GD5ME_HostileRefitModeGuaranteedTip".Translate();
        string optionalTip = "GD5ME_HostileRefitModeOptionalTip".Translate();
        float width = Mathf.Max(1f, ui.ContentWidth - ItemPadding * 2f);
        float modeWidth = Mathf.Min(width, 24f + Mathf.Max(Text.CalcSize(disabled).x,
            Mathf.Max(Text.CalcSize(guaranteed).x, Text.CalcSize(optional).x)));
        float weightWidth = Mathf.Min(ItemWeightWidth, width);

        for (int i = 0; i < cachedSpecialItems.Length; i++)
        {
            SpecialItemEntry entry = cachedSpecialItems[i];
            HostileMechRefitPool.Refit item = entry.Refit;
            string id = item.Id;
            string label = item.Label;
            RefitMode mode = settings.GetMode(id);
            string selected = mode switch
            {
                RefitMode.Guaranteed => guaranteed,
                RefitMode.Optional => optional,
                _ => disabled
            };
            bool hasWeight = settings.editItemWeights && mode != RefitMode.Guaranteed;
            string controlName = hasWeight ? entry.ControlName : null;
            float modeHeight = Mathf.Max(ItemControlHeight, Text.CalcHeight(selected, Mathf.Max(1f, modeWidth - 8f)) + 6f);
            float controlsWidth = modeWidth + (hasWeight ? weightWidth + ItemGap : 0f);
            bool splitControls = controlsWidth > width;
            bool controlsBelow = width < ItemIconSize + MinimumInlineNameWidth + controlsWidth + ItemGap * 2f;
            float nameWidth = controlsBelow ? width : width - controlsWidth - ItemGap;
            float nameHeight = ItemNameHeight(label, nameWidth);
            float controlsHeight = splitControls ? modeHeight + ItemGap + ItemControlHeight : modeHeight;
            float rowHeight = controlsBelow ? nameHeight + ItemGap + controlsHeight : Mathf.Max(nameHeight, controlsHeight);

            Rect row = ui.TakeRow(rowHeight + ItemPadding * 2f);
            if (!IsRowVisible(ui, row, controlName))
                continue;

            DrawItemBackground(row, i, controlName);
            Rect content = row.ContractedBy(ItemPadding);
            Rect name = new(content.x, content.y, nameWidth, controlsBelow ? nameHeight : content.height);
            float controlsY = controlsBelow ? name.yMax + ItemGap : content.center.y - controlsHeight / 2f;
            Rect modeButton = new(content.xMax - modeWidth, controlsY, modeWidth, modeHeight);

            DrawItemName(name, label, item.ItemDef);
            DrawItemDescription(name, item.ItemDef);
            if (Mouse.IsOver(modeButton))
            {
                TooltipHandler.TipRegion(modeButton, mode switch
                {
                    RefitMode.Guaranteed => guaranteedTip,
                    RefitMode.Optional => optionalTip,
                    _ => disabledTip
                });
            }
            if (Widgets.ButtonText(modeButton, selected))
            {
                CommitPending();
                GUI.FocusControl(null);
                Find.WindowStack.Add(new FloatMenu(
                [
                    new FloatMenuOption(disabled, () => settings.SetMode(id, RefitMode.Disabled)) { tooltip = new TipSignal(disabledTip) },
                    new FloatMenuOption(guaranteed, () => settings.SetMode(id, RefitMode.Guaranteed)) { tooltip = new TipSignal(guaranteedTip) },
                    new FloatMenuOption(optional, () => settings.SetMode(id, RefitMode.Optional)) { tooltip = new TipSignal(optionalTip) }
                ]));
            }

            if (hasWeight)
            {
                Rect input = splitControls
                    ? new Rect(content.xMax - weightWidth, modeButton.yMax + ItemGap, weightWidth, ItemControlHeight)
                    : new Rect(modeButton.x - ItemGap - weightWidth, modeButton.center.y - ItemControlHeight / 2f,
                        weightWidth, ItemControlHeight);
                DrawItemWeight(input, settings, id, controlName, special: true);
            }
        }
    }

    private void DrawItemGrid(EventSettingsListing ui, ItemGridEntry[] items,
        HostileRefitSettings settings = null)
    {
        bool editable = settings != null;
        bool editWeights = editable && settings.editItemWeights;
        float preferredControlWidth = !editable ? 0f : editWeights ? ItemWeightWidth : ItemCheckboxSize;
        float minimumColumnWidth = ItemPadding * 2f + ItemIconSize + ItemGap + MinimumInlineNameWidth
            + (editable ? preferredControlWidth + ItemGap : 0f);
        bool twoColumns = ui.ContentWidth >= minimumColumnWidth * 2f + ItemColumnGap;
        float columnWidth = twoColumns ? (ui.ContentWidth - ItemColumnGap) / 2f : ui.ContentWidth;
        float width = Mathf.Max(1f, columnWidth - ItemPadding * 2f);
        float controlWidth = editWeights ? Mathf.Min(preferredControlWidth, width * 0.4f) : preferredControlWidth;
        float nameWidth = Mathf.Max(1f, width - (editable ? controlWidth + ItemGap : 0f));

        int step = twoColumns ? 2 : 1;
        for (int index = 0, rowIndex = 0; index < items.Length; index += step, rowIndex++)
        {
            ItemGridEntry first = items[index];
            bool hasSecond = twoColumns && index + 1 < items.Length;
            ItemGridEntry second = hasSecond ? items[index + 1] : default;
            float rowHeight = ItemNameHeight(first.Label, nameWidth);
            if (hasSecond)
                rowHeight = Mathf.Max(rowHeight, ItemNameHeight(second.Label, nameWidth));

            Rect row = ui.TakeRow(rowHeight + ItemPadding * 2f);
            string firstControl = editWeights ? first.ControlName : null;
            string secondControl = editWeights && hasSecond ? second.ControlName : null;
            if (!IsRowVisible(ui, row, firstControl, secondControl))
                continue;

            Rect cell = new(row.x, row.y, columnWidth, row.height);
            DrawGridItem(cell, first, rowIndex, editable, editWeights, nameWidth, controlWidth, settings);
            if (hasSecond)
            {
                cell.x += columnWidth + ItemColumnGap;
                DrawGridItem(cell, second, rowIndex, editable, editWeights, nameWidth, controlWidth, settings);
            }
        }
    }

    private void DrawGridItem(Rect rect, ItemGridEntry entry, int rowIndex, bool editable, bool editWeights,
        float nameWidth, float controlWidth, HostileRefitSettings settings)
    {
        string controlName = editWeights ? entry.ControlName : null;
        DrawItemBackground(rect, rowIndex, controlName, interactive: editable);
        Rect content = rect.ContractedBy(ItemPadding);
        Rect name = new(content.x, content.y, nameWidth, content.height);
        DrawItemName(name, entry.Label, entry.Definition as ThingDef);
        DrawItemDescription(name, entry.Definition);
        if (!editable)
            return;

        if (editWeights)
        {
            Rect input = new(content.xMax - controlWidth, content.center.y - ItemControlHeight / 2f,
                controlWidth, ItemControlHeight);
            DrawItemWeight(input, settings, entry.Id, controlName, special: false);
        }
        else
        {
            bool previouslyEnabled = settings.GetItemWeight(entry.Id) > 0;
            bool enabled = previouslyEnabled;
            Widgets.CheckboxLabeled(content, string.Empty, ref enabled);
            if (enabled != previouslyEnabled)
                settings.SetItemEnabled(entry.Id, enabled, special: false);
        }
    }

    private static float ItemIconSpace(float width) => Mathf.Min(ItemIconSize + ItemGap, width * 0.4f);

    private static float ItemNameHeight(string label, float width) =>
        Mathf.Max(ItemControlHeight, Mathf.Ceil(Text.CalcHeight(label, width - ItemIconSpace(width))) + 2f);

    private static void DrawItemName(Rect name, string label, ThingDef item)
    {
        float iconSpace = ItemIconSpace(name.width);
        if (item != null)
        {
            float iconSize = Mathf.Min(ItemIconSize, iconSpace * 0.8f);
            Widgets.ThingIcon(new Rect(name.x, name.center.y - iconSize / 2f, iconSize, iconSize), item);
        }
        name.xMin += iconSpace;
        TextAnchor previous = Text.Anchor;
        Text.Anchor = TextAnchor.MiddleLeft;
        Widgets.Label(name, label);
        Text.Anchor = previous;
    }

    private static void DrawItemDescription(Rect rect, Def definition)
    {
        if (Mouse.IsOver(rect) && !definition.description.NullOrEmpty())
            TooltipHandler.TipRegion(rect, definition.description);
    }

    private static void DrawItemBackground(Rect row, int rowIndex, string controlName, bool interactive = true)
    {
        if (controlName != null && GUI.GetNameOfFocusedControl() == controlName)
            Widgets.DrawHighlightSelected(row);
        else if (rowIndex % 2 != 0)
            Widgets.DrawAltRect(row);
        if (interactive)
            Widgets.DrawHighlightIfMouseover(row);
    }

    private readonly record struct SpecialItemEntry(HostileMechRefitPool.Refit Refit, string ControlName);
    private readonly record struct ItemGridEntry(string Label, Def Definition, string Id = null, string ControlName = null);
}
