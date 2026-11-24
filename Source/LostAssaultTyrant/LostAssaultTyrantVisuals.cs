using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace xyzf.GD5ME.LostAssaultTyrant;

internal sealed class LostAssaultTyrantVisuals
{
    private const string EmoteFolder = "GD5ME/Events/LostAssaultTyrant/";
    private static string SelectedEmotePath => MoreEventsMod.UseCuteTyrantEmote
        ? EmoteFolder + "LostAssaultTyrantEmote" : EmoteFolder + "LostAssaultTyrantQuestionMark";
    private const string BurrowerKind = "Mech_tyrant";
    private const int AncientLifeStageIndex = 1;
    private const string BloodbathOverlayPath = "QCWF_BloodbathDiablos_south";
    private const string DebrisName = "ThrownDebris";
    private const string CrackName = "GroundCrack";
    private const int TravelDustInterval = 5;
    private const int TravelCrackInterval = 10;
    private const int DigDustInterval = 8;
    private const float BubbleScale = 3.35f;
    private const float EmoteScale = 1.28f;

    private static readonly Vector2[] BodyCornerUvs = [new(0f, 0f), new(0f, 1f), new(1f, 1f), new(1f, 0f)];
    private static readonly int[] BodyTriangles = [0, 1, 2, 0, 2, 3, 0, 3, 4];
    private static readonly Vector3[] BodyNormals = [Vector3.up, Vector3.up, Vector3.up, Vector3.up, Vector3.up];

    // 静态缓存资源完整性检查，避免叙事者每次预检反复查贴图与 DefDatabase。
    private static bool baseAssetsChecked;
    private static string cachedBaseMissingReason;
    private static string cachedEmotePathChecked;
    private static string cachedEmoteMissingReason;

    private readonly Material bodyMaterial;
    private readonly Material bloodbathMaterial;
    private readonly Material speechMaterial;
    private readonly Vector2 bodySize;
    private readonly Vector3[] bodyCorners;
    private readonly Vector2 speechSize;
    private readonly float emoteSide;
    private readonly FleckDef debrisDef;
    private readonly FleckDef crackDef;
    private readonly List<Vector3> bodyVertices = new(5);
    private readonly List<Vector2> bodyUvs = new(5);

    private Mesh bodyMesh;
    private int lastVertexCount;
    private string loadedEmotePath;
    private Material emoteMaterial;
    private Vector2 emoteSize;
    private float lastBodyTop;
    private float lastTiltDegrees;
    private Sustainer tunnelSound;

    internal LostAssaultTyrantVisuals()
    {
        GraphicData graphic = AncientBodyGraphicData();
        bodyMaterial = graphic.Graphic.MatSouth;
        bloodbathMaterial = MaterialPool.MatFrom(BloodbathOverlayPath, ShaderDatabase.Mote, Color.white);
        bodySize = graphic.drawSize;
        float halfWidth = bodySize.x * 0.5f;
        float halfHeight = bodySize.y * 0.5f;
        bodyCorners =
        [
            new(-halfWidth, 0f, -halfHeight),
            new(-halfWidth, 0f, halfHeight),
            new(halfWidth, 0f, halfHeight),
            new(halfWidth, 0f, -halfHeight)
        ];
        GraphicData speech = ThingDefOf.Mote_Speech.graphicData;
        speechMaterial = speech.Graphic.MatSingle;
        speechSize = speech.drawSize * BubbleScale;
        emoteSide = Mathf.Min(speech.drawSize.x, speech.drawSize.y) * EmoteScale;
        debrisDef = DefDatabase<FleckDef>.GetNamed(DebrisName);
        crackDef = DefDatabase<FleckDef>.GetNamed(CrackName);
    }

    internal static string MissingAssetReason()
    {
        if (!baseAssetsChecked)
        {
            baseAssetsChecked = true;
            cachedBaseMissingReason = CheckBaseAssets();
        }
        if (cachedBaseMissingReason != null)
            return cachedBaseMissingReason;

        string emotePath = SelectedEmotePath;
        if (emotePath != cachedEmotePathChecked)
        {
            cachedEmotePathChecked = emotePath;
            cachedEmoteMissingReason = ContentFinder<Texture2D>.Get(emotePath, reportFailure: false) == null
                ? $"缺少当前设置选用的气泡贴图：{emotePath}。"
                : null;
        }
        return cachedEmoteMissingReason;
    }

    private static string CheckBaseAssets()
    {
        GraphicData graphic = AncientBodyGraphicData();
        if (graphic is not { graphicClass: not null, drawSize: { x: > 0f, y: > 0f }, texPath.Length: > 0 })
            return "未找到闪拓老年强袭暴君的机体图形定义。";
        if (ContentFinder<Texture2D>.Get(graphic.texPath + "_south", reportFailure: false) == null)
            return $"缺少老年强袭暴君的南向贴图：{graphic.texPath}_south。";
        if (ContentFinder<Texture2D>.Get(BloodbathOverlayPath, reportFailure: false) == null)
            return $"缺少强袭暴君的鏖战状态贴图：{BloodbathOverlayPath}。";
        if (ThingDefOf.Mote_Speech?.graphicData is not { texPath.Length: > 0 } speech
            || ContentFinder<Texture2D>.Get(speech.texPath, reportFailure: false) == null)
            return "缺少对话气泡图形 Mote_Speech。";
        if (FleckDefOf.DustPuffThick == null)
            return "缺少钻地扬尘特效 DustPuffThick。";
        if (DefDatabase<FleckDef>.GetNamedSilentFail(DebrisName) == null)
            return $"缺少钻地碎屑特效 {DebrisName}。";
        if (DefDatabase<FleckDef>.GetNamedSilentFail(CrackName) == null)
            return $"缺少钻地裂纹特效 {CrackName}。";
        if (SoundDefOf.Tunnel is not { sustain: true })
            return "缺少可持续播放的钻地音效 Tunnel。";
        return null;
    }

    private static GraphicData AncientBodyGraphicData()
    {
        PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail(BurrowerKind);
        // 闪拓在第二个生命阶段（100 岁起）使用老年机体贴图。
        return kind?.lifeStages is { Count: > AncientLifeStageIndex } stages ? stages[AncientLifeStageIndex]?.bodyGraphicData : null;
    }

    internal void TickTravel(Thing actor, Vector3 ground, int ticks)
    {
        if (tunnelSound is { Ended: false })
            tunnelSound.Maintain();

        Map map = actor.Map;
        bool initial = ticks == 0;
        bool emitParticles = ticks % TravelDustInterval == 0 && ground.ShouldSpawnMotesAt(map, initial);
        bool startSound = tunnelSound == null || tunnelSound.Ended;
        if (!emitParticles && !startSound)
            return;

        // 独立的随机序列避免路径上的粒子和声音消耗玩法随机数。
        Rand.PushState(unchecked(actor.thingIDNumber * 397 ^ Find.TickManager.TicksGame * 31));
        try
        {
            if (startSound)
                tunnelSound = SoundDefOf.Tunnel.TrySpawnSustainer(SoundInfo.InMap(actor, MaintenanceType.PerTick));

            if (!emitParticles)
                return;

            ground.y = 0f;
            for (int i = 0; i < 2; i++)
            {
                MakeDust(map, ground + RandomOffset(0.9f), Rand.Range(1.5f, 2.6f), 0.25f, Color.white, initial);
                MakeDebris(map, ground + RandomOffset(0.8f), initial);
            }
            if (ticks % TravelCrackInterval == 0)
                MakeCrack(map, ground + RandomOffset(0.35f), initial);
        }
        finally
        {
            Rand.PopState();
        }
    }

    internal void TickDig(Map map, Vector3 ground, int ticks)
    {
        if (ticks % DigDustInterval != 0)
            return;

        Rand.PushState(unchecked(Find.TickManager.TicksGame * 397 + ground.ToIntVec3().GetHashCode()));
        try
        {
            // 轻尘沿身体裁切线轻轻散开，露出上方的机体轮廓。
            ground.y = 0f;
            Color lightDust = new(1f, 1f, 1f, 0.68f);
            for (int i = -1; i <= 1; i++)
            {
                Vector3 offset = new(i * bodySize.x * 0.23f + Rand.Range(-0.18f, 0.18f), 0f,
                    Rand.Range(-0.3f, 0.15f));
                MakeDust(map, ground + offset, Rand.Range(1.15f, 1.65f), 0.35f, lightDust);
            }
        }
        finally
        {
            Rand.PopState();
        }
    }

    internal void Draw(Vector3 ground, float visibleFraction, float tiltDegrees, bool showBubble)
    {
        if (visibleFraction <= 0f)
            return;

        float bodyTop = bodySize.y * Mathf.Clamp01(visibleFraction);
        UpdateBodyMesh(bodyTop, tiltDegrees);
        ground.y = AltitudeLayer.Pawn.AltitudeFor();
        GenDraw.DrawMeshNowOrLater(bodyMesh, ground, Quaternion.identity, bodyMaterial, false);
        // 鏖战南向贴图与机体同尺寸、无偏移，沿用闪拓的绘制高度并共享机体裁切后的 UV。
        Vector3 overlayPos = ground.WithY(AltitudeLayer.MetaOverlays.AltitudeFor() - 4f);
        GenDraw.DrawMeshNowOrLater(bodyMesh, overlayPos, Quaternion.identity, bloodbathMaterial, false);
        if (showBubble && !Find.UIRoot.HideMotes)
            DrawBubble(ground, bodyTop);
    }

    private void UpdateBodyMesh(float bodyTop, float tiltDegrees)
    {
        if (bodyMesh != null && lastBodyTop == bodyTop && lastTiltDegrees == tiltDegrees)
            return;

        if (bodyMesh == null)
        {
            bodyMesh = new Mesh { name = "GD5ME_LostAssaultTyrantBody" };
            bodyMesh.MarkDynamic();
            lastVertexCount = -1;
        }

        // 先竖直抬起，再绕出土点倾斜；始终沿固定的地面线裁切，交点沿原边插值 UV。
        Vector3 rise = new(0f, 0f, bodyTop - bodySize.y * 0.5f);
        Quaternion tilt = Quaternion.AngleAxis(tiltDegrees, Vector3.up);
        bodyVertices.Clear();
        bodyUvs.Clear();
        Vector3 previous = tilt * (bodyCorners[^1] + rise);
        Vector2 previousUv = BodyCornerUvs[^1];
        for (int i = 0; i < bodyCorners.Length; i++)
        {
            Vector3 current = tilt * (bodyCorners[i] + rise);
            Vector2 currentUv = BodyCornerUvs[i];
            if ((previous.z < 0f && current.z > 0f) || (previous.z > 0f && current.z < 0f))
            {
                float fraction = previous.z / (previous.z - current.z);
                bodyVertices.Add(new Vector3(Mathf.Lerp(previous.x, current.x, fraction), 0f, 0f));
                bodyUvs.Add(Vector2.Lerp(previousUv, currentUv, fraction));
            }
            if (current.z >= 0f)
            {
                bodyVertices.Add(current);
                bodyUvs.Add(currentUv);
            }
            previous = current;
            previousUv = currentUv;
        }

        int vertexCount = bodyVertices.Count;
        // 仅当顶点数变化时重建拓扑与法线，同顶点数帧直接覆写顶点与 UV 缓冲区。
        if (vertexCount != lastVertexCount)
        {
            bodyMesh.Clear(keepVertexLayout: true);
            bodyMesh.SetVertices(bodyVertices);
            bodyMesh.SetUVs(0, bodyUvs);
            bodyMesh.SetNormals(BodyNormals, 0, vertexCount);
            bodyMesh.SetTriangles(BodyTriangles, 0, Mathf.Max(0, vertexCount - 2) * 3, 0);
            lastVertexCount = vertexCount;
        }
        else
        {
            bodyMesh.SetVertices(bodyVertices);
            bodyMesh.SetUVs(0, bodyUvs);
            bodyMesh.RecalculateBounds();
        }
        lastBodyTop = bodyTop;
        lastTiltDegrees = tiltDegrees;
    }

    private void DrawBubble(Vector3 ground, float bodyTop)
    {
        // 根据机体的可见轮廓定位气泡，让尖角靠近右肩。
        Vector3 center = ground + new Vector3(bodySize.x * 0.5f, 0f, bodyTop - speechSize.y * 0.1f);
        center.y = ThingDefOf.Mote_Speech.Altitude;
        Matrix4x4 speechMatrix = Matrix4x4.TRS(center, Quaternion.identity, new Vector3(speechSize.x, 1f, speechSize.y));
        GenDraw.DrawMeshNowOrLater(MeshPool.plane10, speechMatrix, speechMaterial, false);

        string emotePath = SelectedEmotePath;
        if (emotePath != loadedEmotePath)
            LoadEmote(emotePath);
        if (emoteMaterial == null)
            return;

        // 白底中心略偏离网格中心，表情随白底居中并绘制在气泡上方。
        center.x += speechSize.x * 0.01f;
        center.y += 0.01f;
        center.z -= speechSize.y * 0.01f;
        Matrix4x4 iconMatrix = Matrix4x4.TRS(center, Quaternion.identity, new Vector3(emoteSize.x, 1f, emoteSize.y));
        GenDraw.DrawMeshNowOrLater(MeshPool.plane10, iconMatrix, emoteMaterial, false);
    }

    private void LoadEmote(string path)
    {
        loadedEmotePath = path;
        Texture2D texture = ContentFinder<Texture2D>.Get(path);
        if (texture == null)
        {
            emoteMaterial = null;
            return;
        }

        emoteMaterial = MaterialPool.MatFrom(texture, ShaderDatabase.TransparentPostLight, Color.white);
        // 两种图案共用最长边尺寸，按各自贴图的宽高比放入气泡。
        emoteSize = new Vector2(texture.width, texture.height) * (emoteSide / Mathf.Max(texture.width, texture.height));
    }

    internal void EndTravelSound()
    {
        if (tunnelSound is { Ended: false })
        {
            Rand.PushState();
            try
            {
                tunnelSound.End();
            }
            finally
            {
                Rand.PopState();
            }
        }
        tunnelSound = null;
    }

    internal void Cleanup()
    {
        EndTravelSound();
        Object.Destroy(bodyMesh);
        bodyMesh = null;
    }

    private static void MakeDust(Map map, Vector3 ground, float scale, float speed, Color color, bool initial = false)
    {
        if (!ground.ShouldSpawnMotesAt(map, initial))
            return;

        FleckCreationData data = FleckMaker.GetDataStatic(ground, map, FleckDefOf.DustPuffThick, scale);
        data.instanceColor = color;
        data.rotationRate = Rand.Range(-60f, 60f);
        data.velocityAngle = Rand.Range(0f, 360f);
        data.velocitySpeed = Rand.Range(speed * 0.5f, speed);
        CreateFleck(map, data, initial);
    }

    private void MakeDebris(Map map, Vector3 ground, bool initial)
    {
        if (!ground.ShouldSpawnMotesAt(map, initial))
            return;

        FleckCreationData data = FleckMaker.GetDataStatic(ground, map, debrisDef, Rand.Range(0.5f, 1f));
        data.rotation = Rand.Range(0f, 360f);
        data.rotationRate = Rand.Range(100f, 200f);
        data.velocityAngle = Rand.Range(0f, 360f);
        data.velocitySpeed = Rand.Range(1f, 3f);
        CreateFleck(map, data, initial);
    }

    private void MakeCrack(Map map, Vector3 ground, bool initial)
    {
        if (!ground.ShouldSpawnMotesAt(map, initial))
            return;

        FleckCreationData data = FleckMaker.GetDataStatic(ground, map, crackDef, Rand.Range(2.6f, 3.6f));
        data.rotation = Rand.Range(0f, 360f);
        data.instanceColor = new Color(1f, 1f, 1f, 0.9f);
        data.solidTimeOverride = 1.1f;
        CreateFleck(map, data, initial);
    }

    private static void CreateFleck(Map map, FleckCreationData data, bool initial)
    {
        if (initial)
        {
            // 开场红信可能已暂停游戏，起点粒子跳过淡入以便跳转后立刻可见。
            int spawnTick = Find.TickManager.TicksGame - Mathf.CeilToInt(data.def.fadeInTime * 60f);
            data.ageTicksOverride = spawnTick == -1 ? -2 : spawnTick;
        }
        map.flecks.CreateFleck(data);
    }

    private static Vector3 RandomOffset(float radius) => new(Rand.Range(-radius, radius), 0f, Rand.Range(-radius, radius));
}
