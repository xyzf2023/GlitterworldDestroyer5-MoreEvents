using System.Collections.Generic;
using Verse;
using Verse.AI.Group;

namespace xyzf.GD5ME.HostileMechRefits;

public sealed class HostileMechRefitGroups : MapComponent
{
    private readonly Queue<CompHostileMechRefit> arrivals = new();
    private readonly HashSet<int> checkedGroups = new();
    private HashSet<int> groupsWithArray = new();

    public HostileMechRefitGroups(Map map) : base(map)
    {
    }

    public override void FinalizeInit()
    {
        if (MoreEventsMod.HostileMechRefitsAvailable)
            map.events.LordRemoved += ForgetGroup;
    }

    private void ForgetGroup(Lord lord)
    {
        int id = lord.loadID;
        groupsWithArray.Remove(id);
        checkedGroups.Remove(id);
    }

    internal void Enqueue(CompHostileMechRefit comp) => arrivals.Enqueue(comp);

    public override void MapComponentTick()
    {
        // 步行袭击和延迟生成会在入图调用返回后编队；暂时进入飞行器的机体等落地再处理。
        for (int remaining = arrivals.Count; remaining > 0; remaining--)
            arrivals.Dequeue().FinishArrival(this);
    }

    internal void ApplyRefits(Pawn pawn)
    {
        Lord group = pawn.GetLord();
        bool allowArray = false;
        if (group != null)
        {
            int groupId = group.loadID;
            if (!groupsWithArray.Contains(groupId))
            {
                if (checkedGroups.Add(groupId) && GroupHasArray(group))
                    groupsWithArray.Add(groupId);
                else
                    allowArray = true;
            }
        }

        if (HostileMechRefitPool.Apply(pawn, allowArray) && group != null)
            groupsWithArray.Add(group.loadID);
    }

    private static bool GroupHasArray(Lord group)
    {
        List<Pawn> owned = group.ownedPawns;
        for (int i = 0; i < owned.Count; i++)
        {
            if (HostileMechRefitPool.HasArray(owned[i]))
                return true;
        }
        return false;
    }

    public override void ExposeData()
    {
        Scribe_Collections.Look(ref groupsWithArray, "groupsWithArray", LookMode.Value);
        groupsWithArray ??= new();
    }
}
