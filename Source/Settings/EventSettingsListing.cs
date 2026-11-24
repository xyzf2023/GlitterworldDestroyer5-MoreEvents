using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace xyzf.GD5ME.Settings;

internal sealed class EventSettingsListing
{
    private static readonly Color DividerColor = new(0.62f, 0.70f, 0.75f, 0.38f);
    private readonly Listing_Standard listing = new() { maxOneColumn = true };
    private readonly HashSet<string> expanded = new();
    private readonly Dictionary<string, Dictionary<string, string>> buffers = new();
    private float outerWidth;
    private float detailsIndent;
    private string currentEvent;

    internal float Height => listing.CurHeight;
    internal float ContentWidth => listing.ColumnWidth;
    internal float ViewportTop { get; private set; }
    internal float ViewportBottom { get; private set; }
    internal Rect TakeRow(float height) => listing.GetRect(height);

    internal void Begin(Rect rect, float viewportTop = 0f, float viewportHeight = float.MaxValue)
    {
        ViewportTop = viewportTop;
        ViewportBottom = viewportHeight >= float.MaxValue * 0.5f ? float.MaxValue : viewportTop + viewportHeight;
        listing.ColumnWidth = rect.width;
        listing.Begin(rect);
    }

    internal void End() => listing.End();
    internal void Gap() => listing.Gap(6f);

    internal void Clear()
    {
        expanded.Clear();
        buffers.Clear();
    }

    private static void Tip(Rect rect, string label, string description = null)
    {
        if (Mouse.IsOver(rect))
            TooltipHandler.TipRegion(rect, description ?? label + "\nTODO");
    }

    internal bool Header(string id, string label, string description, ref bool enabled, bool locked = false)
    {
        currentEvent = id;
        bool open = expanded.Contains(id);
        float checkSize = Mathf.Min(24f, ContentWidth / 3f);
        float checkInset = Mathf.Min(8f, ContentWidth * 0.1f);
        float foldWidth = ContentWidth - checkSize - 2f * checkInset;
        Rect row = TakeFoldoutRow(label, foldWidth, 34f, out Rect labelRect);
        Rect fold = new(row.x, row.y, foldWidth, row.height);
        Vector2 check = new(row.xMax - checkInset - checkSize, row.center.y - checkSize / 2f);
        if (open)
            Widgets.DrawHighlight(row);
        else
            Widgets.DrawLightHighlight(row);
        Widgets.DrawHighlightIfMouseover(fold);
        DrawFoldoutLabel(row, labelRect, label, open);
        Tip(row, label, description);
        Widgets.Checkbox(check, ref enabled, size: checkSize, disabled: locked);
        if (Widgets.ButtonInvisible(fold))
        {
            GUI.FocusControl(null);
            open = !open;
            if (open)
                expanded.Add(id);
            else
                expanded.Remove(id);
        }
        return open;
    }

    internal void BeginDetails()
    {
        listing.Gap(8f);
        outerWidth = ContentWidth;
        detailsIndent = Mathf.Min(28f, outerWidth * 0.2f);
        float rightInset = Mathf.Min(8f, outerWidth * 0.1f);
        listing.Indent(detailsIndent);
        listing.ColumnWidth = outerWidth - detailsIndent - rightInset;
    }

    internal void EndDetails()
    {
        listing.ColumnWidth = outerWidth;
        listing.Outdent(detailsIndent);
    }

    internal bool GroupTitle(string label, string actionLabel = null)
    {
        listing.Gap(8f);
        float inset = Mathf.Min(8f, ContentWidth / 8f);
        float labelWidth = ContentWidth - 2f * inset;
        Vector2 actionSize = actionLabel == null ? Vector2.zero : ButtonSize(actionLabel, labelWidth);
        GameFont previousFont = Text.Font;
        TextAnchor previousAnchor = Text.Anchor;
        Text.Font = GameFont.Medium;
        Text.Anchor = TextAnchor.MiddleLeft;
        const float actionGap = 12f;
        bool inlineAction = actionLabel != null && Text.CalcSize(label).x + actionSize.x + actionGap <= labelWidth;
        if (inlineAction)
            labelWidth -= actionSize.x + actionGap;
        float labelHeight = Text.CalcHeight(label, labelWidth) + 6f;
        Rect row = TakeRow(inlineAction ? Mathf.Max(labelHeight, actionSize.y) : labelHeight);
        Widgets.Label(new Rect(row.x + inset, row.y, labelWidth, row.height), label);
        Text.Font = previousFont;
        Text.Anchor = previousAnchor;

        bool clicked = false;
        if (actionLabel != null)
        {
            if (!inlineAction)
            {
                listing.Gap(4f);
                row = TakeRow(actionSize.y);
            }
            Rect action = new(row.xMax - inset - actionSize.x, row.center.y - actionSize.y / 2f,
                actionSize.x, actionSize.y);
            if (Mouse.IsOver(action))
                TooltipHandler.TipRegion(action, "GD5ME_SettingsConfirmResetAll".Translate());
            clicked = Widgets.ButtonText(action, actionLabel);
        }
        listing.Gap(4f);
        Rect divider = TakeRow(1f);
        Widgets.DrawLineHorizontal(divider.x, divider.y, divider.width, DividerColor);
        listing.Gap(5f);
        return clicked;
    }

    internal void Section(string label, string description = null)
    {
        listing.GapLine();
        Rect row = listing.Label(label);
        if (description != null)
            Tip(row, label, description);
    }

    internal void Label(string label) => listing.Label(label);

    internal void Foldout(string label, ref bool open, string description = null)
    {
        Rect row = TakeFoldoutRow(label, ContentWidth, 30f, out Rect labelRect);
        Widgets.DrawHighlightIfMouseover(row);
        DrawFoldoutLabel(row, labelRect, label, open);
        if (description != null)
            Tip(row, label, description);
        Widgets.DrawLineHorizontal(labelRect.x, row.yMax - 1f, Mathf.Min(36f, labelRect.width), DividerColor);
        if (Widgets.ButtonInvisible(row))
            open = !open;
    }

    private Rect TakeFoldoutRow(string label, float foldWidth, float minimumHeight, out Rect labelRect)
    {
        float inset = Mathf.Min(8f, foldWidth / 8f);
        float markerWidth = Mathf.Min(20f, foldWidth / 3f);
        float labelWidth = foldWidth - 2f * inset - markerWidth;
        Rect row = TakeRow(Mathf.Max(minimumHeight, Text.CalcHeight(label, labelWidth) + 8f));
        labelRect = new Rect(row.x + inset + markerWidth, row.y, labelWidth, row.height);
        return row;
    }

    private static void DrawFoldoutLabel(Rect row, Rect labelRect, string label, bool open)
    {
        TextAnchor previous = Text.Anchor;
        Text.Anchor = TextAnchor.MiddleCenter;
        Widgets.Label(new Rect(row.x, row.y, labelRect.x - row.x, row.height), open ? "▼" : "▶");
        Text.Anchor = TextAnchor.MiddleLeft;
        Widgets.Label(labelRect, label);
        Text.Anchor = previous;
    }

    internal bool Button(string label)
    {
        Vector2 size = ButtonSize(label, ContentWidth);
        Rect row = TakeRow(size.y);
        Rect button = new(row.xMax - size.x, row.y, size.x, size.y);
        bool clicked = Widgets.ButtonText(button, label);
        listing.Gap(3f);
        return clicked;
    }

    private static Vector2 ButtonSize(string label, float availableWidth)
    {
        float width = Mathf.Min(availableWidth, Mathf.Max(96f, Text.CalcSize(label).x + 24f));
        return new Vector2(width, Mathf.Max(28f, Text.CalcHeight(label, width) + 8f));
    }

    internal void Check(string label, ref bool value, string description = null)
    {
        Rect row = listing.GetRect(Mathf.Max(28f, Text.CalcHeight(label, listing.ColumnWidth - 32f)));
        Tip(row, label, description);
        Widgets.CheckboxLabeled(row, label, ref value);
    }

    internal void Slider(string label, ref int value, int min, int max, string valueLabel)
    {
        Rect slider = GetSliderRect(label);
        // 原版带标签的滑块会下移点击区域。
        slider.y += 6f;
        slider.height = 20f;
        value = (int)Widgets.HorizontalSlider(slider, value, min, max, label: valueLabel, roundTo: 1f);
    }

    internal void RangeSlider(string label, ref IntRange value, int min, int max, int minWidth, string valueLabelKey)
    {
        Rect slider = GetSliderRect(label);
        // 没有可选改件时区间固定，原版控件用区间跨度计算滑块位置。
        if (min == max)
        {
            string range = $"{min} - {max}";
            if (valueLabelKey != null)
                range = valueLabelKey.Translate(range);
            TextAnchor previous = Text.Anchor;
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(slider, range);
            Text.Anchor = previous;
            return;
        }

        // 原版用 0 表示当前没有拖动中的区间。
        int id = HashCode.Combine(currentEvent, label) | 1;
        Widgets.IntRange(slider, id, ref value, min, max, valueLabelKey, minWidth);
    }

    private Rect GetSliderRect(string label)
    {
        float labelWidth = Mathf.Max(1f, Mathf.Min(listing.ColumnWidth * 0.45f, Text.CalcSize(label).x + 8f));
        Rect row = listing.GetRect(Mathf.Max(36f, Text.CalcHeight(label, labelWidth)));
        Widgets.Label(new Rect(row.x, row.y + 2f, labelWidth, row.height), label);
        listing.Gap(3f);

        float x = row.x + labelWidth + 8f;
        return new Rect(x, row.y, Mathf.Max(1f, row.xMax - x - 8f), row.height);
    }

    internal void TriggerNumbers(ref int day, ref float wealth)
    {
        string dayLabel = "GD5ME_SettingsEarliestDay".Translate();
        string dayTip = "GD5ME_SettingsEarliestDayTip".Translate();
        string wealthLabel = "GD5ME_SettingsTriggerWealth".Translate();
        string wealthTip = "GD5ME_SettingsTriggerWealthTip".Translate();
        const float columnGap = 20f;
        float columnWidth = (ContentWidth - columnGap) / 2f;
        float inputWidth = Mathf.Max(96f, NumberWidth(columnWidth));
        float labelWidth = columnWidth - inputWidth - 8f;
        if (labelWidth < Mathf.Max(Text.CalcSize(dayLabel).x, Text.CalcSize(wealthLabel).x))
        {
            Rect narrowDayInput = NumberRow(dayLabel, dayTip);
            NumberField(narrowDayInput, dayLabel, ref day, 0, MoreEventsSettings.MaximumDays);
            Rect narrowWealthInput = NumberRow(wealthLabel, wealthTip);
            NumberField(narrowWealthInput, wealthLabel, ref wealth, 0f, EventWealthThresholds.Maximum);
            return;
        }

        float labelHeight = Mathf.Max(Text.CalcHeight(dayLabel, labelWidth), Text.CalcHeight(wealthLabel, labelWidth));
        Rect row = TakeRow(Mathf.Max(30f, labelHeight + 2f));
        row.width = columnWidth;
        Rect dayInput = DrawNumberRow(row, dayLabel, dayTip, inputWidth);
        NumberField(dayInput, dayLabel, ref day, 0, MoreEventsSettings.MaximumDays);
        row.x += columnWidth + columnGap;
        Rect wealthInput = DrawNumberRow(row, wealthLabel, wealthTip, inputWidth);
        NumberField(wealthInput, wealthLabel, ref wealth, 0f, EventWealthThresholds.Maximum);
        listing.Gap(3f);
    }

    internal void Number(string label, ref int value, int min, int max, string description = null) =>
        DrawNumber(label, ref value, min, max, description);

    internal void Number(string label, ref float value, float min, float max, string description = null) =>
        DrawNumber(label, ref value, min, max, description);

    private void DrawNumber<T>(string label, ref T value, float min, float max, string description = null) where T : struct
    {
        Rect input = NumberRow(label, description);
        NumberField(input, label, ref value, min, max);
    }

    internal Rect NumberRow(string label, string description = null)
    {
        float width = NumberWidth(ContentWidth);
        float labelWidth = Mathf.Max(1f, ContentWidth - width - 8f);
        Rect row = TakeRow(Mathf.Max(30f, Text.CalcHeight(label, labelWidth) + 2f));
        Rect input = DrawNumberRow(row, label, description, width);
        listing.Gap(3f);
        return input;
    }

    private static float NumberWidth(float width) => Mathf.Min(125f, width * 0.35f);

    private static Rect DrawNumberRow(Rect row, string label, string description, float inputWidth)
    {
        float labelWidth = Mathf.Max(1f, row.width - inputWidth - 8f);
        Rect nameRect = new(row.x, row.y + 2f, labelWidth, row.height - 2f);
        Rect input = new(row.xMax - inputWidth, row.y, inputWidth, 28f);
        Widgets.Label(nameRect, label);
        Tip(row, label, description);
        return input;
    }

    private void NumberField<T>(Rect rect, string name, ref T value, float min, float max) where T : struct
    {
        string eventKey = currentEvent ?? string.Empty;
        // 多个事件可同时展开，相同设置名的数字输入各自保留编辑状态。
        if (!buffers.TryGetValue(eventKey, out var fields))
            buffers[eventKey] = fields = new();
        fields.TryGetValue(name, out string buffer);
        Widgets.TextFieldNumeric(rect, ref value, ref buffer, min, max);
        fields[name] = buffer;
    }

    internal void ClearNumberBuffers() => buffers.Clear();
    internal void ClearNumberBuffers(string id) => buffers.Remove(id);
}
