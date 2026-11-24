using System.Collections.Generic;
using UnityEngine;
using Verse;
using static xyzf.GD5ME.LastStand.LastStandObserverSnapshot;

namespace xyzf.GD5ME.LastStand;

internal sealed class LastStandObserverWindow : Window
{
    private const float RowHeight = 22f;
    private const float MapTop = 134f;
    private const float FooterHeight = 72f;
    private const float PickRadius = 7f;

    private static readonly Color ScytherColor = new(0.32f, 0.87f, 1f);
    private static readonly Color LancerColor = new(0.44f, 0.99f, 0.57f);
    private static readonly Color EnemyColor = new(1f, 0.40f, 0.32f);
    private static readonly Color BossColor = new(0.93f, 0.55f, 1f);
    private static readonly Color NeutralColor = new(0.78f, 0.78f, 0.78f);
    private static readonly Color CorpseColor = new(0.74f, 0.72f, 0.62f);
    private static readonly Color TargetColor = new(1f, 0.88f, 0.43f);

    private static readonly string[] LegendLabels = ["墙", "岩", "飞螳", "静螳", "敌军", "首领", "尸体"];
    private static float[] cachedLegendWidths;

    private readonly LastStandObserverSnapshot snapshot = new();
    private int selectedMapId = -1;
    private int? selectedId;

    public LastStandObserverWindow()
    {
        layer = WindowLayer.GameUI;
        doCloseX = true;
        draggable = true;
        closeOnAccept = false;
        preventCameraMotion = false;
        onlyDrawInDevMode = true;
    }

    public override Vector2 InitialSize => new(Mathf.Min(660f, UI.screenWidth - 20f),
        Mathf.Min(720f, UI.screenHeight - 20f));

    public override bool IsDebug => true;

    public override void WindowUpdate()
    {
        base.WindowUpdate();
        snapshot.Refresh();
    }

    public override void DoWindowContents(Rect inRect)
    {
        using (new TextBlock(GameFont.Medium))
            Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width - 32f, 30f), "背水一战 · 后台战场");

        using var text = new TextBlock(GameFont.Small, TextAnchor.UpperLeft, newWordWrap: false);
        DrawRow(inRect, inRect.y + 35f, snapshot.Status);
        DrawRow(inRect, inRect.y + 57f, snapshot.Timing);
        DrawRow(inRect, inRect.y + 79f, snapshot.Withdrawal);
        if (snapshot.WithdrawalTicks >= 0)
            DrawRetreatProgress(inRect);

        if (snapshot.Ground != null)
            DrawBattlefield(inRect);
    }

    public override void PostClose()
    {
        snapshot.Dispose();
        base.PostClose();
    }

    private static void DrawRow(Rect area, float y, string label)
    {
        if (!label.NullOrEmpty())
            Widgets.Label(new Rect(area.x, y, area.width, RowHeight), label);
    }

    private void DrawRetreatProgress(Rect area)
    {
        Rect bar = new(area.x, area.y + 107f, area.width - 160f, 12f);
        Widgets.FillableBar(bar, snapshot.WithdrawalTicks / (float)LastStandQuestPart.RetreatLimit);
        Widgets.Label(new Rect(bar.xMax + 12f, area.y + 102f, 148f, RowHeight),
            snapshot.WithdrawalProgressText ?? string.Empty);
    }

    private void DrawBattlefield(Rect area)
    {
        if (selectedMapId != snapshot.MapId)
        {
            selectedMapId = snapshot.MapId;
            selectedId = null;
        }

        Rect available = new(area.x, area.y + MapTop, area.width, area.height - MapTop - FooterHeight);
        IntVec3 size = snapshot.MapSize;
        float scale = Mathf.Min(available.width / size.x, available.height / size.z);
        Rect mapRect = new(available.center.x - size.x * scale / 2f, available.center.y - size.z * scale / 2f,
            size.x * scale, size.z * scale);
        Marker? focus = FindFocus(mapRect, scale);
        FocusDetails? focusDetails = snapshot.ResolveFocus(focus);
        float footerY = available.yMax + 6f;
        if (Event.current.type == EventType.Repaint)
        {
            GUI.DrawTexture(mapRect, snapshot.Ground);
            if (focusDetails is { Target.IsValid: true } active)
            {
                Vector2 start = MarkerCenter(mapRect, scale, active.Position);
                Vector2 end = MarkerCenter(mapRect, scale, active.Target);
                Widgets.DrawLine(start, end, TargetColor, 1.3f);
                Widgets.DrawBoxSolid(Centered(end, 4f), TargetColor);
            }

            List<Marker> markers = snapshot.Markers;
            for (int i = 0; i < markers.Count; i++)
            {
                Marker marker = markers[i];
                DrawMarker(marker.Kind, MarkerCenter(mapRect, scale, marker.Position), marker.Downed);
            }
            if (focus is { } selected)
                Widgets.DrawBox(Centered(MarkerCenter(mapRect, scale, selected.Position), 13f));
            DrawLegend(area.x, footerY);
        }

        if (focusDetails is { } markerInfo)
        {
            DrawRow(area, footerY + RowHeight, markerInfo.SummaryLine);
            if (markerInfo.TargetLine != null)
                DrawRow(area, footerY + RowHeight * 2, markerInfo.TargetLine);
        }
        else
            DrawRow(area, footerY + RowHeight, "悬停或单击标记查看行为和目标。");
    }

    private static void DrawLegend(float x, float y)
    {
        using var text = new TextBlock(GameFont.Small, TextAnchor.MiddleLeft, newWordWrap: false);
        if (cachedLegendWidths == null)
        {
            cachedLegendWidths = new float[LegendLabels.Length];
            for (int i = 0; i < LegendLabels.Length; i++)
                cachedLegendWidths[i] = Mathf.Ceil(Text.CalcSize(LegendLabels[i]).x);
        }

        Widgets.DrawBoxSolid(Centered(DrawLabel(0), 10f), WallColor);
        Widgets.DrawBoxSolid(Centered(DrawLabel(1), 10f), RockColor);
        DrawMarker(MarkerKind.Scyther, DrawLabel(2));
        DrawMarker(MarkerKind.Lancer, DrawLabel(3));
        DrawMarker(MarkerKind.Enemy, DrawLabel(4));
        DrawMarker(MarkerKind.Boss, DrawLabel(5));
        DrawMarker(MarkerKind.Corpse, DrawLabel(6));

        Vector2 DrawLabel(int index)
        {
            Vector2 symbolCenter = new(x + 6f, y + RowHeight / 2f);
            Rect labelRect = new(x + 16f, y, cachedLegendWidths[index], RowHeight);
            Widgets.Label(labelRect, LegendLabels[index]);
            x = labelRect.xMax + 12f;
            return symbolCenter;
        }
    }

    private Marker? FindFocus(Rect mapRect, float scale)
    {
        bool overMap = Mouse.IsOver(mapRect);
        if (!overMap && selectedId == null)
            return null;

        Marker? hovered = null;
        Marker? selected = null;
        float nearest = PickRadius * PickRadius;
        Vector2 mousePosition = Event.current.mousePosition;
        List<Marker> markers = snapshot.Markers;
        for (int i = 0; i < markers.Count; i++)
        {
            Marker marker = markers[i];
            if (marker.Id == selectedId)
                selected = marker;
            if (!overMap)
                continue;

            float distance = (MarkerCenter(mapRect, scale, marker.Position) - mousePosition).sqrMagnitude;
            if (distance <= nearest)
            {
                nearest = distance;
                hovered = marker;
            }
        }

        if (overMap && Event.current.type == EventType.MouseDown && Event.current.button == 0)
        {
            selectedId = hovered?.Id;
            selected = hovered;
            Event.current.Use();
        }
        return hovered ?? selected;
    }

    private static Vector2 MarkerCenter(Rect mapRect, float scale, IntVec3 cell) =>
        new(mapRect.x + (cell.x + 0.5f) * scale, mapRect.yMax - (cell.z + 0.5f) * scale);

    private static Rect Centered(Vector2 point, float size) =>
        new(point.x - size / 2f, point.y - size / 2f, size, size);

    private static void DrawMarker(MarkerKind kind, Vector2 point, bool downed = false)
    {
        Color color = kind switch
        {
            MarkerKind.Scyther => ScytherColor,
            MarkerKind.Lancer => LancerColor,
            MarkerKind.Enemy => EnemyColor,
            MarkerKind.Boss => BossColor,
            MarkerKind.Corpse => CorpseColor,
            _ => NeutralColor
        };
        if (downed)
            color.a = 0.5f;

        switch (kind)
        {
            case MarkerKind.Scyther:
                using (new TextBlock(color))
                    Widgets.DrawBox(Centered(point, 8f));
                break;
            case MarkerKind.Lancer:
                Widgets.DrawBoxSolid(Centered(point, 7f), color);
                break;
            case MarkerKind.Boss:
                Vector2 top = point + new Vector2(0f, -5f);
                Vector2 bottom = point + new Vector2(0f, 5f);
                Vector2 left = point + new Vector2(-5f, 0f);
                Vector2 right = point + new Vector2(5f, 0f);
                Widgets.DrawLine(top, right, color, 1.2f);
                Widgets.DrawLine(right, bottom, color, 1.2f);
                Widgets.DrawLine(bottom, left, color, 1.2f);
                Widgets.DrawLine(left, top, color, 1.2f);
                break;
            case MarkerKind.Corpse:
                Widgets.DrawLine(point + new Vector2(-2.5f, -2.5f), point + new Vector2(2.5f, 2.5f), color, 0.8f);
                Widgets.DrawLine(point + new Vector2(-2.5f, 2.5f), point + new Vector2(2.5f, -2.5f), color, 0.8f);
                break;
            default:
                Widgets.DrawBoxSolid(new Rect(point.x - 2.5f, point.y - 1.5f, 5f, 3f), color);
                Widgets.DrawBoxSolid(new Rect(point.x - 1.5f, point.y - 2.5f, 3f, 5f), color);
                break;
        }
    }
}
