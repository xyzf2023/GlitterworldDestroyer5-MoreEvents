using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace xyzf.GD5ME.MechPit;

internal sealed class Dialog_MechPitDisposal : Window
{
    private const float TitleHeight = 35f;
    private const float ContentPadding = 17f;
    private const float ButtonWidth = 160f;
    private const float ButtonHeight = 40f;
    private const float FooterHeight = 55f;

    private readonly Building_MechPit pit;
    private List<TransferableOneWay> transferables;
    private TransferableOneWayWidget itemsTransfer;

    public override Vector2 InitialSize => new(1024f, UI.screenHeight);

    protected override float Margin => 0f;

    public Dialog_MechPitDisposal(Building_MechPit pit)
    {
        this.pit = pit;
        forcePause = true;
        absorbInputAroundWindow = true;
    }

    public override void PostOpen()
    {
        base.PostOpen();
        if (pit.Spawned)
            RecacheTransferables();
        else
            Close(doCloseSound: false);
    }

    public override void DoWindowContents(Rect inRect)
    {
        if (!pit.Spawned)
        {
            Close(doCloseSound: false);
            return;
        }

        Rect titleRect = new(inRect.x, inRect.y, inRect.width, TitleHeight);
        using (new TextBlock(GameFont.Medium, TextAnchor.MiddleCenter))
            Widgets.Label(titleRect, "GD5ME_MechPitDisposal".Translate());

        inRect.yMin = titleRect.yMax;
        Widgets.DrawMenuSection(inRect);
        Rect contentRect = inRect.ContractedBy(ContentPadding);
        Widgets.BeginGroup(contentRect);
        Rect itemsRect = contentRect.AtZero();
        DrawBottomButtons(itemsRect);
        itemsRect.yMax -= FooterHeight;
        itemsTransfer.OnGUI(itemsRect);
        Widgets.EndGroup();
    }

    public override void OnAcceptKeyPressed()
    {
        Event.current.Use();
        RequestConfirmation();
    }

    private void DrawBottomButtons(Rect rect)
    {
        float y = rect.yMax - FooterHeight + (FooterHeight - ButtonHeight) / 2f;
        if (Widgets.ButtonText(new Rect(rect.xMin, y, ButtonWidth, ButtonHeight), "CancelButton".Translate()))
            Close();
        if (Widgets.ButtonText(new Rect(rect.center.x - ButtonWidth / 2f, y, ButtonWidth, ButtonHeight), "ResetButton".Translate()))
        {
            SoundDefOf.Tick_Low.PlayOneShotOnCamera();
            RecacheTransferables();
        }

        if (Widgets.ButtonText(new Rect(rect.xMax - ButtonWidth, y, ButtonWidth, ButtonHeight), "AcceptButton".Translate()))
            RequestConfirmation();
    }

    private void RequestConfirmation()
    {
        if (!pit.Spawned || !HasSelectedItems())
        {
            Confirm();
            return;
        }

        Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
            "GD5ME_MechPitDisposalConfirm".Translate(), Confirm, destructive: true));
    }

    private bool HasSelectedItems()
    {
        for (int i = 0; i < transferables.Count; i++)
        {
            if (transferables[i].CountToTransfer > 0)
                return true;
        }
        return false;
    }

    private void Confirm()
    {
        if (!pit.Spawned)
        {
            Close(doCloseSound: false);
            return;
        }

        pit.SetDisposalTransferables(transferables);
        SoundDefOf.Tick_High.PlayOneShotOnCamera();
        Close(doCloseSound: false);
    }

    private void RecacheTransferables()
    {
        Map map = pit.Map;
        transferables = pit.GetDisposalTransferables();
        HashSet<Thing> seen = new();
        // GetDisposalTransferables 返回的物品均已通过 CanDispose 校验，此处只做去重。
        for (int i = transferables.Count - 1; i >= 0; i--)
        {
            TransferableOneWay transferable = transferables[i];
            List<Thing> things = transferable.things;
            for (int j = things.Count - 1; j >= 0; j--)
            {
                if (!seen.Add(things[j]))
                    things.RemoveAt(j);
            }
            if (!transferable.HasAnyThing)
                transferables.RemoveAt(i);
        }

        // 正在搬运的物品由巨坑提供，其余沿用原版传送门的物品范围和分组。
        bool isPocketMap = map.IsPocketMap;
        List<Thing> colonyItems = CaravanFormingUtility.AllReachableColonyItems(map, isPocketMap, isPocketMap);
        for (int i = 0; i < colonyItems.Count; i++)
        {
            Thing thing = colonyItems[i];
            if (!pit.CanCollectDisposalThing(thing) || !seen.Add(thing))
                continue;

            TransferableOneWay transferable = TransferableUtility.TransferableMatching(
                thing, transferables, TransferAsOneMode.PodsOrCaravanPacking);
            if (transferable == null)
            {
                transferable = new TransferableOneWay();
                transferables.Add(transferable);
            }

            transferable.things.Add(thing);
        }

        for (int i = 0; i < transferables.Count; i++)
        {
            TransferableOneWay transferable = transferables[i];
            transferable.ForceTo(transferable.ClampAmount(transferable.CountToTransfer));
        }

        itemsTransfer = new TransferableOneWayWidget(transferables, null, null,
            "TransferMapPortalColonyThingCountTip".Translate(), drawMass: true,
            ignorePawnInventoryMass: IgnorePawnsInventoryMode.IgnoreIfAssignedToUnload,
            includePawnsMassInMassUsage: true, tile: map.Tile);
    }
}
