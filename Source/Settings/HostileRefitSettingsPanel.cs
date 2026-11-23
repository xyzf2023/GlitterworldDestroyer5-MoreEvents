using System;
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

            int tier = count;
            DrawWeight(cells.weight, ControlPrefix + "count." + tier, settings.GetCountWeight(tier),
                value => settings.SetCountWeight(tier, value));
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

    private void DrawWeight(Rect input, string name, int value, Action<int> apply)
    {
        bool editing = pendingWeight?.Name == name;
        string buffer = editing ? pendingWeight.Buffer : value.ToString(CultureInfo.InvariantCulture);
        GUI.SetNextControlName(name);
        string text = Widgets.TextField(input, buffer);

        if (text != buffer && (text.Length == 0 || TryGetWeight(text, out _)))
        {
            if (!editing)
            {
                CommitPending();
                pendingWeight = new WeightEdit(name, value, apply);
                editing = true;
            }
            pendingWeight.Buffer = text;
        }

        if (editing)
        {
            Vector2 min = GUIUtility.GUIToScreenPoint(input.min);
            Vector2 max = GUIUtility.GUIToScreenPoint(input.max);
            pendingWeight.ScreenRect = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }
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

    internal void CommitPending(bool save = true)
    {
        WeightEdit edit = pendingWeight;
        pendingWeight = null;
        if (edit?.Apply() == true && save)
            MoreEventsMod.SaveRefitWeights();
    }

    internal void Clear()
    {
        pendingWeight = null;
        ResetItemSections();
    }

    private sealed class WeightEdit(string name, int original, Action<int> apply)
    {
        internal string Name { get; } = name;
        internal string Buffer { get; set; }
        internal Rect ScreenRect { get; set; }

        internal bool Apply()
        {
            if (!TryGetWeight(Buffer, out int value) || value == original)
                return false;

            apply(value);
            return true;
        }
    }
}
