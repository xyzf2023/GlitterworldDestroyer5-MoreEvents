using System.Collections.Generic;
using Verse;

namespace xyzf.GD5ME.ChameleonRaid;

public sealed class ChameleonDisguiseBlacklistDef : Def
{
    // 按名称匹配，以便同一份名单也能列出未启用模组的机型。
    public List<string> pawnKindDefNames = [];
}
