using System;
using Verse;

namespace xyzf.GD5ME.HostileMechRefits;

internal static class HostileRefitRandom
{
    internal static ulong Below(ulong exclusiveUpperBound)
    {
        if (exclusiveUpperBound == 0)
            throw new ArgumentOutOfRangeException(nameof(exclusiveUpperBound));

        // 舍弃不足整轮的区间，使取模结果均匀，并保留整数权重的全部精度。
        ulong rejectionLimit = (ulong.MaxValue % exclusiveUpperBound + 1) % exclusiveUpperBound;
        ulong sample;
        do
        {
            sample = ((ulong)unchecked((uint)Rand.Int) << 32) | unchecked((uint)Rand.Int);
        }
        while (sample < rejectionLimit);

        return sample % exclusiveUpperBound;
    }
}
