using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.Sound;

namespace xyzf.GD5ME.MechPit;

public sealed partial class Building_MechPit : Crater, IThingHolder
{
    private static readonly IntRange CollapseDelay = new(3 * GenDate.TicksPerDay, 5 * GenDate.TicksPerDay);

    private ThingOwner<Pawn> pendingMechanoids;
    private Faction raidFaction;
    private Pawn raidLeader;
    private int collapseTick;

    public Building_MechPit()
    {
        pendingMechanoids = new ThingOwner<Pawn>(this, false, LookMode.Deep);
    }

    internal bool PrepareRaid(Faction faction, Pawn leader, List<Pawn> followers)
    {
        if (Spawned || pendingMechanoids.Any || faction == null || followers == null || leader == null || leader.Destroyed
            || leader.Spawned || !pendingMechanoids.TryAddOrTransfer(leader, false))
            return false;

        for (int i = 0; i < followers.Count; i++)
        {
            Pawn follower = followers[i];
            if (follower == null || follower.Destroyed || follower.Spawned
                || !pendingMechanoids.TryAddOrTransfer(follower, false))
                return false;
        }

        raidFaction = faction;
        raidLeader = leader;
        return true;
    }

    public override void SpawnSetup(Map map, bool respawningAfterLoad)
    {
        base.SpawnSetup(map, respawningAfterLoad);
        if (respawningAfterLoad || !Spawned)
            return;

        collapseTick = Find.TickManager.TicksGame + CollapseDelay.RandomInRange;
        EffecterDefOf.ImpactDustCloud.Spawn(Position, map).Cleanup();
        if (Find.CurrentMap == map)
            Find.CameraDriver.shaker.DoShake(0.1f, 120);
        MechPitDefOf.PitGateOpen?.PlayOneShot(SoundInfo.InMap(this));

        if (raidFaction == null || raidLeader == null || raidLeader.Destroyed)
            return;

        List<Pawn> followers = new(pendingMechanoids.Count);
        for (int i = 0; i < pendingMechanoids.Count; i++)
        {
            Pawn pawn = pendingMechanoids[i];
            if (pawn != raidLeader)
                followers.Add(pawn);
        }

        // 队列接管待出单位。坑建成后，手工填埋或自然坍塌都由地图继续处理出怪。
        MechPitRaidController controller = map.GetComponent<MechPitRaidController>();
        if (controller?.StartRaid(Position, this.OccupiedRect(), raidFaction, raidLeader, followers) != true)
            Log.Warning("[GD5ME]巨型机械族地下通道已打开，但未能将待出机械族交给地图队列。");
        raidFaction = null;
        raidLeader = null;
        pendingMechanoids.ClearAndDestroyContents();
    }

    public override void TickRare()
    {
        base.TickRare();
        if (!Spawned)
            return;

        if (Find.TickManager.TicksGame >= collapseTick)
        {
            Collapse();
            return;
        }
        if (HasDisposalOrders)
            TickDisposalOrders();
    }

    private void Collapse()
    {
        if (!Spawned)
            return;

        Messages.Message("GD5ME_MechPitCollapsed".Translate(), new TargetInfo(Position, Map),
            MessageTypeDefOf.NeutralEvent, historical: false);
        FillIn();
    }

    public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
    {
        base.Destroy(mode);
        if (Destroyed)
        {
            pendingMechanoids.ClearAndDestroyContents();
            ClearDisposalOrders();
        }
    }

    public override IEnumerable<Gizmo> GetGizmos()
    {
        foreach (Gizmo gizmo in base.GetGizmos())
        {
            if (gizmo is Command_Action command && command.defaultLabel == "DEV: Fill in")
                command.defaultLabel = "DEV：立即填埋";
            yield return gizmo;
        }
        if (Spawned)
        {
            if (DebugSettings.ShowDevGizmos)
            {
                yield return new Command_Action
                {
                    defaultLabel = "DEV：立刻自然坍塌",
                    action = Collapse
                };
            }

            yield return new Command_Action
            {
                defaultLabel = "GD5ME_MechPitDisposal".Translate(),
                defaultDesc = "GD5ME_MechPitDisposalDesc".Translate(),
                icon = DisposalIcon,
                action = () => Find.WindowStack.Add(new Dialog_MechPitDisposal(this))
            };
            if (HasDisposalOrders)
            {
                yield return new Command_Action
                {
                    defaultLabel = "GD5ME_MechPitCancelDisposal".Translate(),
                    icon = CancelDisposalIcon,
                    action = CancelDisposalOrders
                };
            }
        }
    }

    public ThingOwner GetDirectlyHeldThings() => pendingMechanoids;

    public void GetChildHolders(List<IThingHolder> outChildren)
    {
        ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, pendingMechanoids);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Deep.Look(ref pendingMechanoids, "pendingMechanoids", this);
        Scribe_References.Look(ref raidFaction, "raidFaction");
        Scribe_References.Look(ref raidLeader, "raidLeader");
        Scribe_Values.Look(ref collapseTick, "collapseTick");
        ExposeDisposalOrders();
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
            pendingMechanoids ??= new ThingOwner<Pawn>(this, false, LookMode.Deep);
    }
}
