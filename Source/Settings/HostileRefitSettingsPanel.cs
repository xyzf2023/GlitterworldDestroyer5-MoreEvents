using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using Verse;
using xyzf.GD5ME.HostileMechRefits;

namespace xyzf.GD5ME.Settings;

internal sealed partial class HostileRefitSettingsPanel
{
    private const string ControlPrefix = "GD5ME.HostileRefitSettings.";
    private static readonly Color ProbabilityTrack = new(1f, 1f, 1f, 0.10f);
    private static readonly Color ProbabilityFill = new(0.50f, 0.67f, 0.73f, 0.88f);
    private readonly Dictionary<int, string> countControlNames = new();
    private WeightEdit pendingWeight;

    internal void Draw(EventSettingsListing ui, HostileRefitSettings settings)
    {
        HandleWeightFocus();
        ui.Section("GD5ME_HostileRefitRules".Translate());

        int max = HostileMechRefitPool.OptionalCount(settings);
        IntRange previous = settings.CountRangeFor(max);
        IntRange range = previous;
        ui.RangeSlider("GD5ME_HostileRefitCountRange".Translate(), ref range, 0, max, minWidth: 0, valueLabelKey: null);
        if (!range.Equals(previous))
            settings.SetCountRange(range);

        bool customCountWeights = settings.customCountWeights;
        ui.Check("GD5ME_HostileRefitCustomizeCountWeights".Translate(), ref customCountWeights,
            "GD5ME_HostileRefitCustomizeCountWeightsTip".Translate());
        if (customCountWeights != settings.customCountWeights)
        {
            CommitPending();
            settings.SetCustomCountWeights(customCountWeights);
        }
        if (settings.customCountWeights)
            DrawCountWeights(ui, settings, range);

        ui.Gap();
        DrawItems(ui, settings);
    }

    private string GetCountControlName(int tier)
    {
        if (!countControlNames.TryGetValue(tier, out string name))
        {
            name = ControlPrefix + "count." + tier;
            countControlNames[tier] = name;
        }
        return name;
    }

    private void DrawCountWeights(EventSettingsListing ui, HostileRefitSettings settings, IntRange range)
    {
        long total = settings.TotalCountWeight(range);
        if (total == 0)
            ui.Label("GD5ME_HostileRefitCountWeightsFallback".Translate());

        TextAnchor originalAnchor = Text.Anchor;
        Color originalColor = GUI.color;
        Text.Anchor = TextAnchor.MiddleLeft;
        var header = CountColumns(ui.TakeRow(26f));
        GUI.color = ColoredText.SubtleGrayColor;
        Widgets.Label(header.count, "GD5ME_HostileRefitCountColumn".Translate());
        Widgets.Label(header.chance, "GD5ME_HostileRefitChanceColumn".Translate());
        Widgets.Label(header.weight, "GD5ME_HostileRefitWeightColumn".Translate());
        GUI.color = originalColor;

        float numberWidth = Text.CalcSize("100.00%").x + 10f;
        for (int count = range.min; count <= range.max; count++)
        {
            Rect row = ui.TakeRow(32f);
            string controlName = GetCountControlName(count);
            if (!IsRowVisible(ui, row, controlName))
                continue;

            if ((count - range.min) % 2 == 0)
                Widgets.DrawLightHighlight(row);
            var cells = CountColumns(row);
            string label = "GD5ME_HostileRefitCountValue".Translate(count);
            Widgets.Label(cells.count, label);
            double probability = settings.CountProbability(count, range, total);
            string percentage = probability.ToString("0.##%", CultureInfo.CurrentCulture);
            Widgets.Label(cells.chance, percentage);

            // 窄窗口优先保留完整百分比，剩余空间足够时再绘制概率条。
            float barWidth = Mathf.Min(160f, cells.chance.width - numberWidth);
            if (barWidth >= 32f)
            {
                Rect track = new(cells.chance.x + numberWidth, row.center.y - 2f, barWidth, 4f);
                Widgets.DrawBoxSolid(track, ProbabilityTrack);
                track.width *= (float)probability;
                Widgets.DrawBoxSolid(track, ProbabilityFill);
            }

            DrawCountWeight(cells.weight, controlName, settings, count, settings.GetCountWeight(count));
        }
        Text.Anchor = originalAnchor;
    }

    private static (Rect count, Rect chance, Rect weight) CountColumns(Rect row)
    {
        row.xMin += 8f;
        row.xMax -= 8f;
        float weightWidth = Mathf.Min(100f, row.width * 0.30f);
        float countWidth = Mathf.Min(120f, row.width * 0.25f);
        Rect count = new(row.x, row.y, countWidth, row.height);
        Rect weight = new(row.xMax - weightWidth, row.y + 2f, weightWidth, row.height - 4f);
        Rect chance = new(count.xMax + 6f, row.y, Mathf.Max(1f, weight.x - count.xMax - 12f), row.height);
        return (count, chance, weight);
    }

    private void DrawCountWeight(Rect input, string name, HostileRefitSettings settings, int tier, int value)
    {
        if (DrawWeightField(input, name, value, out string text))
        {
            if (pendingWeight?.Name != name)
            {
                CommitPending();
                pendingWeight = WeightEdit.ForCount(name, settings, tier, value);
            }
            pendingWeight.Buffer = text;
            UpdatePendingScreenRect(input);
        }
    }

    private void DrawItemWeight(Rect input, HostileRefitSettings settings, string id, string controlName, bool special)
    {
        int value = settings.GetItemWeight(id);
        if (DrawWeightField(input, controlName, value, out string text))
        {
            if (pendingWeight?.Name != controlName)
            {
                CommitPending();
                pendingWeight = WeightEdit.ForItem(controlName, settings, id, special, value);
            }
            pendingWeight.Buffer = text;
            UpdatePendingScreenRect(input);
        }
    }

    private bool DrawWeightField(Rect input, string name, int value, out string changedText)
    {
        bool editing = pendingWeight?.Name == name;
        string buffer = editing ? pendingWeight.Buffer : value.ToString(CultureInfo.InvariantCulture);
        GUI.SetNextControlName(name);
        string text = Widgets.TextField(input, buffer);

        if (text != buffer && (text.Length == 0 || TryGetWeight(text, out _)))
        {
            changedText = text;
            return true;
        }

        if (editing)
            UpdatePendingScreenRect(input);

        changedText = null;
        return false;
    }

    private void UpdatePendingScreenRect(Rect input)
    {
        Vector2 min = GUIUtility.GUIToScreenPoint(input.min);
        Vector2 max = GUIUtility.GUIToScreenPoint(input.max);
        pendingWeight.ScreenRect = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }

    private bool IsRowVisible(EventSettingsListing ui, Rect row, string activeControlA = null, string activeControlB = null)
    {
        if (row.yMax >= ui.ViewportTop - 64f && row.y <= ui.ViewportBottom + 64f)
            return true;

        // 若该行包含正在编辑的权重输入框，滚出视口时仍保留控件以正确处理焦点提交。
        if (pendingWeight != null && (pendingWeight.Name == activeControlA || pendingWeight.Name == activeControlB))
            return true;

        return false;
    }

    private void HandleWeightFocus()
    {
        if (pendingWeight == null)
            return;

        Event current = Event.current;
        bool focused = GUI.GetNameOfFocusedControl() == pendingWeight.Name;
        bool enter = current.type == EventType.KeyDown && current.keyCode is KeyCode.Return or KeyCode.KeypadEnter;
        // 其他控件可能先消费点击。用上次绘制的输入框位置判定点击是否在外部。
        bool clickedOutside = current.rawType == EventType.MouseDown
            && !pendingWeight.ScreenRect.Contains(GUIUtility.GUIToScreenPoint(current.mousePosition));
        if (focused && !enter && !clickedOutside)
            return;

        if (focused)
        {
            GUI.FocusControl(null);
            if (enter)
                current.Use();
        }
        CommitPending();
    }

    private static bool TryGetWeight(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);

    internal void CommitPending()
    {
        WeightEdit edit = pendingWeight;
        pendingWeight = null;
        // 失焦仅写入内存设置，关闭设置窗口时由 MoreEventsMod.WriteSettings 统一落盘。
        edit?.Apply();
    }

    internal void Clear()
    {
        pendingWeight = null;
        countControlNames.Clear();
        ResetItemSections();
    }

    private sealed class WeightEdit
    {
        private readonly HostileRefitSettings settings;
        private readonly bool isCount;
        private readonly int tier;
        private readonly string itemId;
        private readonly bool isSpecial;
        private readonly int original;

        internal string Name { get; }
        internal string Buffer { get; set; }
        internal Rect ScreenRect { get; set; }

        private WeightEdit(string name, HostileRefitSettings settings, bool isCount, int tier,
            string itemId, bool isSpecial, int original)
        {
            Name = name;
            this.settings = settings;
            this.isCount = isCount;
            this.tier = tier;
            this.itemId = itemId;
            this.isSpecial = isSpecial;
            this.original = original;
        }

        internal static WeightEdit ForCount(string name, HostileRefitSettings settings, int tier, int original) =>
            new(name, settings, isCount: true, tier, null, false, original);

        internal static WeightEdit ForItem(string name, HostileRefitSettings settings, string itemId, bool special, int original) =>
            new(name, settings, isCount: false, 0, itemId, special, original);

        internal void Apply()
        {
            if (!TryGetWeight(Buffer, out int value) || value == original)
                return;

            if (isCount)
                settings.SetCountWeight(tier, value);
            else
                settings.SetItemWeight(itemId, value, isSpecial);
        }
    }
}
