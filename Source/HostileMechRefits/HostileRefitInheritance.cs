using System;
using System.Collections;
using System.Reflection;
using System.Xml;
using Verse;

namespace xyzf.GD5ME.HostileMechRefits;

public sealed class HostileRefitPart : DefModExtension
{
}

internal static class HostileRefitInheritance
{
    private const string BaseName = "QCWF_MechBodyPartBionicBase";
    private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
    private static readonly string MarkerClass = typeof(HostileRefitPart).FullName;
    private static readonly Type InheritanceNode = typeof(XmlInheritance).GetNestedType("XmlInheritanceNode", BindingFlags.NonPublic);
    private static readonly FieldInfo NamedNodes = typeof(XmlInheritance).GetField("nodesByName", PrivateStatic);
    private static readonly FieldInfo SourceMod = InheritanceNode?.GetField("mod");
    private static readonly FieldInfo OriginalXml = InheritanceNode?.GetField("xmlNode");
    private static readonly FieldInfo ResolvedXml = InheritanceNode?.GetField("resolvedXmlNode");
    private static readonly FieldInfo Children = InheritanceNode?.GetField("children");

    internal static void Register()
    {
        // 直接挂在实际解析方法上，外层 Resolve 被内联时仍可执行回调。
        MethodInfo resolve = typeof(XmlInheritance).GetMethod("ResolveXmlNodes", PrivateStatic);
        if (resolve == null || NamedNodes == null || SourceMod == null || OriginalXml == null || ResolvedXml == null || Children == null)
        {
            Log.Error("[GD5 More Events] 无法读取 RimWorld 的 XML 继承节点，敌方机械族改件无法识别闪拓父定义。");
            return;
        }

        HostileRefitPatches.RegisterPostfix(resolve, typeof(HostileRefitInheritance).GetMethod(nameof(MarkResolvedParts), PrivateStatic));
    }

    private static void MarkResolvedParts()
    {
        HostileMechRefitPool.InvalidateCatalog();
        var namedNodes = (IDictionary)NamedNodes.GetValue(null);
        if (namedNodes[BaseName] is not IEnumerable roots)
            return;

        // 原版已按 Def 补丁和载入顺序建立实际继承关系，沿闪拓自己的根节点收集后代。
        foreach (object root in roots)
        {
            if (SourceMod.GetValue(root) is not ModContentPack pack
                || !string.Equals(pack.PackageIdPlayerFacing, HostileMechRefitPool.ExpansionPackageId, StringComparison.OrdinalIgnoreCase)
                || OriginalXml.GetValue(root) is not XmlElement { Name: nameof(ThingDef) })
                continue;

            foreach (object child in (IEnumerable)Children.GetValue(root))
                MarkPartAndDescendants(child);
        }
    }

    private static void MarkPartAndDescendants(object node)
    {
        if (ResolvedXml.GetValue(node) is not XmlElement resolved)
            return;

        var original = (XmlElement)OriginalXml.GetValue(node);
        if (!string.Equals(original.GetAttribute("Abstract"), "true", StringComparison.OrdinalIgnoreCase)
            && (original.Name == nameof(ThingDef) || typeof(ThingDef).IsAssignableFrom(GenTypes.GetTypeInAnyAssembly(original.Name))))
            AddMarker(resolved);

        foreach (object child in (IEnumerable)Children.GetValue(node))
            MarkPartAndDescendants(child);
    }

    private static void AddMarker(XmlElement resolved)
    {
        // 解析完成后标记具体物品，子 Def 可以照常覆盖从父类继承的扩展列表。
        XmlElement extensions = resolved["modExtensions"];
        if (extensions == null)
        {
            extensions = resolved.OwnerDocument.CreateElement("modExtensions");
            resolved.AppendChild(extensions);
        }
        else if (string.Equals(extensions.GetAttribute("IsNull"), "true", StringComparison.OrdinalIgnoreCase))
        {
            extensions.RemoveAll();
        }
        else if (extensions.SelectSingleNode($"li[@Class='{MarkerClass}']") != null)
        {
            return;
        }

        XmlElement marker = resolved.OwnerDocument.CreateElement("li");
        marker.SetAttribute("Class", MarkerClass);
        extensions.AppendChild(marker);
    }
}
