using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class EchoPrototype : MonoBehaviour
{
    public TextAsset shipGeometry;
    public TextAsset[] artworkModels;
    public Material containmentPodAMaterial, containmentPodBMaterial;
    public Material cargoRackMaterial;
    public TextAsset crewMotionData;
    public TextAsset hunterRigData;
    public TextAsset gearMotionData;
    public TextAsset pulseTurretAnchors;
    public Material deckArtMaterial, suitArtMaterial, hunterArtMaterial, broadcastArtMaterial;
    public Material quadrupedArtMaterial;
    public Material equipmentArtMaterial, stunArcMaterial;
    public Material pulseTurretArtMaterial;
    public Shader surfaceShader;
    public Shader overlayShader;

    private readonly Dictionary<string, Transform> groups = new Dictionary<string, Transform>();
    private readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
    private readonly Dictionary<string, Door> doors = new Dictionary<string, Door>();
    private readonly List<Rect> floors = new List<Rect>();
    private readonly List<Rect> solid = new List<Rect>();
    private readonly List<Marker> markers = new List<Marker>();
    private readonly List<Light> emergencyLights = new List<Light>();
    private readonly Color amber = new Color(1f, .67f, .28f);
    private readonly Color cyan = new Color(.26f, .91f, .87f);
    private readonly Color red = new Color(1f, .31f, .22f);
    private readonly string[] symbols = { "◆ 菱形", "● 圆形", "▲ 三角", "■ 方形" };
    private readonly Vector2 bridge = new Vector2(9.2f, 6.9f);
    private const float PlayerRadius = .32f;
    private const string BridgeGate = "A-B";
    private static readonly Vector2 BridgeHatch = new Vector2(9, 13);

    private enum Step { Boot, Wiring, Cargo, Power, Authorization, Isolation, Evacuation, Launch, Escaped }

    private sealed class Door
    {
        public Transform Left, Right, VisualLeft, VisualRight;
        public AudioSource Speaker;
        public Vector2 Center, Travel;
        public float Progress, ClosedOffset;
        public bool Open, LastSoundOpen;
        public MeshRenderer[] StatusLights;
        public int LightState = -1;
        public Rect Opening => new Rect(Center - new Vector2(Travel.x > 0 ? 1 : .24f,
            Travel.y > 0 ? 1 : .24f), new Vector2(Travel.x > 0 ? 2 : .48f, Travel.y > 0 ? 2 : .48f));
    }

    private sealed class Actor
    {
        public Transform Root;
        public Transform[] Joints;
        public Renderer[] Body;
        public AudioSource Speaker;
        public Vector2 Position;
        public Light ShoulderLamp;
        public float MotionPhase, MotionBlend, RunBlend, BodyYaw, Yaw, Pitch;
        public float HearingStepDistance, FootstepRange, SprintBlend;
        public byte FootstepNumber, PlayedFootstep, FootstepRunWeight;
        public readonly FootstepOrder WalkFootsteps = new FootstepOrder(), RunFootsteps = new FootstepOrder();
        public readonly GearPresentation Gear = new GearPresentation();
    }

    private sealed class Marker
    {
        public Vector2 Position;
        public Step Step;
        public GameObject Ring;
        public string Label;
    }

    private Actor field, control;
    private const int ModuleStopCount = 2;
    private const float ModuleSlideLegTime = 4.5f;
    private const float ModuleSlideTime = ModuleSlideLegTime * (ModuleStopCount + 1);
    private const float ModuleRailJamLimit = .66f;
    private const float ModuleRailCentered = .22f;
    private const float ModuleRailTap = .12f;
    private const float ModuleRailRepeat = .10f;
    private const float MinModuleRailDrift = .20f, MaxModuleRailDrift = .24f;
    private float modulePickupProgress, moduleRailOffset, moduleNextAdjustment;
    private float moduleRailDrift;
    private bool moduleRailJammed;
    private int ModuleStopsPassed => Mathf.Min(ModuleStopCount, Mathf.FloorToInt(modulePickupProgress / ModuleSlideLegTime));
    private bool FieldAtModule => Near(field.Position, markers[2].Position);
    private bool moduleInstalled;
    private GameObject storedModule, mountedModule;
    private Hunter cargoHunter;
    private Camera camera3D;
    private Light deckLight;
    private bool measuringFrames;
    private Step step;
    private int role, energy, health, charges, monitor;
    private float toneTime, generatorStart, countdown;
    private bool panel, wiring, paused, mapOpen, failed;
    private string tone = "";
    private int patrol;
    private Vector2[] activePatrol;
    private float patrolClosest, patrolStall;
    private static readonly Vector2 HunterSpawn = new Vector2(64.5f, 18.5f);
    private readonly Vector2[] openingPatrol = { new Vector2(61.5f, 20.5f), new Vector2(60, 16), HunterSpawn };
    private readonly Vector2[] patrolPoints = { new Vector2(27, 13), new Vector2(27, 23), staging, new Vector2(16, 18.1f) };
    private const float CargoDividerX = 30f;
    private static readonly Vector2[] latePatrol = {
        new Vector2(34.5f, 17), new Vector2(39, 14), new Vector2(39, 9), new Vector2(43, 5),
        new Vector2(51.5f, 6), new Vector2(60, 6), new Vector2(60, 11), new Vector2(60, 14.5f), new Vector2(60, 18.5f),
        new Vector2(60, 14.5f), new Vector2(60, 11), new Vector2(60, 6), new Vector2(51.5f, 6),
        new Vector2(43, 5), new Vector2(39, 9), new Vector2(39, 14), new Vector2(39, 22.5f), new Vector2(39, 26.5f),
        new Vector2(42.5f, 30), new Vector2(39, 26.5f), new Vector2(39, 22.5f), new Vector2(34.5f, 17),
        new Vector2(32, 17), new Vector2(28.75f, 17), staging, new Vector2(16, 18.1f), new Vector2(9, 18.1f),
        new Vector2(16, 18.1f), staging, new Vector2(28.75f, 17), new Vector2(32, 17)
    };
    private static readonly Vector2[] rearCargoPatrol = Array.FindAll(latePatrol, point => point.x > CargoDividerX);

    private Actor Selected => role == 0 ? field : control;
    private bool AtBridge => Near(control.Position, bridge, 2.1f);
    private bool Playing => !paused && !failed && step != Step.Escaped;
    private bool Tactical => role == 1 && panel && AtBridge;

    private void Start()
    {
        string[] args = Environment.GetCommandLineArgs();
        measuringFrames = Array.IndexOf(args, "-check-echo-frames") >= 0;
        var startup = measuringFrames ? System.Diagnostics.Stopwatch.StartNew() : null;
        Application.targetFrameRate = 60;
        QualitySettings.vSyncCount = 0;
        QualitySettings.shadowDistance = 32;
        QualitySettings.shadowCascades = 1;
        QualitySettings.shadowResolution = ShadowResolution.Medium;
        QualitySettings.antiAliasing = 2;
        mouseSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(MouseSensitivityKey, DefaultMouseSensitivity), MinMouseSensitivity, MaxMouseSensitivity);
        playerFieldOfView = Mathf.Clamp(PlayerPrefs.GetFloat(FieldOfViewKey, DefaultFieldOfView), MinFieldOfView, MaxFieldOfView);
        BuildShip();
        double shipTime = startup?.Elapsed.TotalMilliseconds ?? 0;
        LoadArtwork();
        LoadCommonKit();
        LoadCrewMotion();
        BuildStage();
        double stageTime = startup?.Elapsed.TotalMilliseconds ?? 0;
        BakeWalkability();
        int preview = Array.IndexOf(args, "-echo-puzzle-preview");
        int menuPreview = Array.IndexOf(args, "-echo-main-menu-preview");
        int kitPreview = Array.IndexOf(args, "-echo-common-kit-preview");
        int gait = Array.IndexOf(args, "-echo-locomotion-frames");
        int idle = Array.IndexOf(args, "-echo-idle-preview");
        automatedReview = preview >= 0 || gait >= 0 || idle >= 0 || kitPreview >= 0 || Array.IndexOf(args, "-check-echo") >= 0;
        Restart();
        if (measuringFrames)
        {
            Debug.Log($"ECHO STARTUP ship={shipTime:F1} ms; artwork/stage={stageTime - shipTime:F1} ms; " +
                $"walkability/restart={startup.Elapsed.TotalMilliseconds - stageTime:F1} ms");
            StartCoroutine(VerifyFramePerformance());
        }
        else if (Array.IndexOf(args, "-check-echo-performance") >= 0)
            StartCoroutine(VerifyNavigationPerformance());
        else if (Array.IndexOf(args, "-check-lan-host") >= 0)
            StartCoroutine(VerifyRoomHost());
        else if (Array.IndexOf(args, "-check-lan-guest") >= 0)
            StartCoroutine(VerifyRoomGuest());
        else if (gait >= 0 && args.Length > gait + 1)
            StartCoroutine(PreviewLocomotionFrames(args[gait + 1]));
        else if (idle >= 0 && args.Length > idle + 1)
            StartCoroutine(PreviewLocomotionFrames(args[idle + 1], idleOnly: true));
        else if (menuPreview >= 0 && args.Length > menuPreview + 1)
            StartCoroutine(PreviewMainMenu(args[menuPreview + 1]));
        else if (kitPreview >= 0 && args.Length > kitPreview + 1)
            StartCoroutine(PreviewCommonKit(args[kitPreview + 1]));
        else if (preview >= 0 && args.Length > preview + 1)
            StartCoroutine(PreviewPuzzlePanels(args[preview + 1]));
        else if (Array.IndexOf(args, "-check-echo") >= 0)
            StartCoroutine(VerifyPrototype());
    }

    private void OnDestroy()
    {
        CloseRoom();
        if (menuPanel != null) Destroy(menuPanel);
        if (menuShade != null) Destroy(menuShade);
    }

    private static string ReadString(BinaryReader reader) => Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadInt32()));

    private void BuildShip()
    {
        using var reader = new BinaryReader(new MemoryStream(shipGeometry.bytes));
        int groupCount = reader.ReadInt32(), rectCount = reader.ReadInt32();
        for (int i = 0; i < groupCount; i++)
        {
            string group = ReadString(reader), name = ReadString(reader);
            Color color = new Color(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            int count = reader.ReadInt32();
            var positions = new Vector3[count];
            var normals = new Vector3[count];
            var indices = new int[count];
            for (int v = 0; v < count; v++)
            {
                positions[v] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                normals[v] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                indices[v] = v;
            }
            var mesh = new Mesh { name = name, indexFormat = count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.vertices = positions;
            mesh.normals = normals;
            mesh.triangles = indices;
            mesh.UploadMeshData(true);
            if (!groups.TryGetValue(group, out Transform parent))
            {
                parent = new GameObject(group).transform;
                parent.SetParent(transform, false);
                groups.Add(group, parent);
            }
            var part = new GameObject(name);
            part.transform.SetParent(parent, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = MaterialFor(name, color);
            if (name.Contains("Floor") || name.Contains("seam") || name.Contains("edge"))
                renderer.shadowCastingMode = ShadowCastingMode.Off;
        }
        for (int i = 0; i < rectCount; i++)
        {
            string name = ReadString(reader);
            bool floor = reader.ReadInt32() == 1;
            Vector2 center = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            Vector2 size = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            if (name == "Isolation terminal base") size = new Vector2(SampleIsolationDimensions.z, SampleIsolationDimensions.x);
            var bounds = new Rect(center - size / 2, size);
            (floor ? floors : solid).Add(bounds);
            if (name == "Crew storage locker") crewLockerPlacements.Add(bounds);
            if (name == "Security locker") securityLockerPlacements.Add(bounds);
            if (name == "Crew bench")
            {
                float yaw = size.x > size.y ? 180 : center.x < roomBounds[0].center.x ? 90 : -90;
                crewBenchPlacements.Add((center, yaw));
            }
        }
        ReadDeckBulkheadPlacements(reader);
        ReadDeckFixturePlacements(reader);
        AddDoor("A-F", 9, 27, true);
        AddDoor(BridgeGate, BridgeHatch.x, BridgeHatch.y, true);
        AddDoor("C-Main", 30, 17, false);
        AddDoor("C-Side", 30, 23, false);
        Debug.Log($"Echo geometry: {groupCount} mesh batches, {rectCount} footprints, {doors.Count} physical doors");
    }

    private Material MaterialFor(string name, Color color)
    {
        if (materials.TryGetValue(name, out Material material)) return material;
        material = new Material(surfaceShader) { name = name, color = color };
        material.SetFloat("_Glossiness", name.Contains("glass") ? .65f : .25f);
        if (name.Contains("fixture") || name.Contains("electronics") || name.Contains("fault"))
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * .65f);
        }
        materials.Add(name, material);
        return material;
    }

    private void AddDoor(string id, float x, float z, bool horizontal)
    {
        var root = new GameObject(id).transform;
        root.SetParent(transform, false);
        bool legacy = groups.TryGetValue("Door:" + id + ":L", out Transform left);
        if (!legacy) left = new GameObject("左门扇滑轨").transform;
        if (!groups.TryGetValue("Door:" + id + ":R", out Transform right))
            right = new GameObject("右门扇滑轨").transform;
        left.SetParent(root, false);
        right.SetParent(root, false);
        doors.Add(id, new Door { Center = new Vector2(x, z), Travel = horizontal ? Vector2.right : Vector2.up,
            Left = left, Right = right, ClosedOffset = legacy && id != "C-Side" ? .35f : 0 });
    }

    private static Vector3 World(Vector2 p, float y = 0) => new Vector3(p.x, y, -p.y);
    private static bool Near(Vector2 one, Vector2 two, float distance = 1.65f) => (one - two).sqrMagnitude < distance * distance;

    private void BuildStage()
    {
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(.25f, .29f, .34f);
        RenderSettings.ambientEquatorColor = new Color(.17f, .20f, .24f);
        RenderSettings.ambientGroundColor = new Color(.09f, .11f, .14f);
        deckLight = new GameObject("甲板主光").AddComponent<Light>();
        deckLight.type = LightType.Directional;
        deckLight.color = new Color(.82f, .91f, 1);
        deckLight.intensity = .46f;
        deckLight.transform.rotation = Quaternion.Euler(62, -42, 0);
        monitorFill = new GameObject("监控低照度补光").AddComponent<Light>();
        monitorFill.transform.SetParent(transform, false);
        monitorFill.type = LightType.Directional;
        monitorFill.color = new Color(.70f, .87f, 1);
        monitorFill.intensity = .62f;
        monitorFill.transform.rotation = Quaternion.Euler(83, 0, 0);
        monitorFill.enabled = false;
        foreach (var position in new[] { new Vector2(8, 17), new Vector2(9, 6), new Vector2(23, 15),
            new Vector2(35, 19), new Vector2(43, 5), new Vector2(60, 17), new Vector2(43, 31), new Vector2(8, 31) })
        {
            var pool = new GameObject("应急照明").AddComponent<Light>();
            pool.type = LightType.Point;
            pool.color = new Color(1, .62f, .31f);
            pool.range = 9;
            pool.intensity = .50f;
            pool.transform.position = World(position, 2.74f);
            emergencyLights.Add(pool);
        }
        camera3D = new GameObject("外勤 / 中控视角", typeof(Camera)).GetComponent<Camera>();
        camera3D.clearFlags = CameraClearFlags.SolidColor;
        camera3D.backgroundColor = new Color(.031f, .042f, .061f);
        camera3D.fieldOfView = playerFieldOfView;
        camera3D.nearClipPlane = .035f;
        camera3D.farClipPlane = 125;
        monitorBackdrop = new GameObject("监控遮幅", typeof(Camera)).GetComponent<Camera>();
        monitorBackdrop.transform.SetParent(transform, false);
        monitorBackdrop.depth = camera3D.depth - 1;
        monitorBackdrop.cullingMask = 0;
        monitorBackdrop.clearFlags = CameraClearFlags.SolidColor;
        monitorBackdrop.backgroundColor = new Color(.015f, .026f, .031f);
        monitorBackdrop.enabled = false;
        field = MakeActor("P1 外勤", amber);
        control = MakeActor("P2 中控", cyan);
        BuildFirstPersonCeiling();
        hunterRig = new HunterRig(hunterRigData, artwork[HunterModel]);
        cargoHunter = MakeHunter("巡猎实验体");
        BuildIntrusionAudio();
        BuildEquipment();
        BuildBroadcastTerminals();
        BuildCameraPulse();
        BuildDeckWallFixtures();

        AddMarker(bridge, Step.Boot, "主控台");
        AddMarker(new Vector2(20.7f, 17.35f), Step.Wiring, "货舱接线");
        AddMarker(Equipment[2] + Vector2.up * 1.10f, Step.Cargo, "动力模块");
        AddMarker(new Vector2(47.8f, 5.65f), Step.Power, "动力终端");
        AddMarker(new Vector2(62.2f, 15.4f), Step.Authorization, "舰长授权");
        AddMarker(new Vector2(62.2f, 20.8f), Step.Isolation, "隔离终端");
        AddMarker(bridge, Step.Evacuation, "撤离调度");
        AddMarker(new Vector2(8, 30.8f), Step.Launch, "发射控制");

        BuildModuleHardware();
        BuildGameAudio();
    }

    private GameObject Part(string name, Transform parent, PrimitiveType type, Vector3 position, Vector3 size, Material mat)
    {
        var obj = GameObject.CreatePrimitive(type);
        obj.name = name;
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = position;
        obj.transform.localScale = size;
        obj.GetComponent<MeshRenderer>().sharedMaterial = mat;
        if (obj.TryGetComponent(out Collider shape)) Destroy(shape);
        return obj;
    }

    private Actor MakeActor(string name, Color color)
    {
        var root = new GameObject(name).transform;
        var accent = MaterialFor(name + " electronics", color * .66f);
        var actor = BuildCrewRig(root);
        Part("岗位识别环", root, PrimitiveType.Cylinder, new Vector3(0, .014f, 0), new Vector3(.75f, .006f, .75f), accent)
            .GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        actor.ShoulderLamp = MakeShoulderLamp(root.name);
        actor.Body = root.GetComponentsInChildren<Renderer>()
            .Concat(actor.ShoulderLamp.GetComponentsInChildren<Renderer>()).ToArray();
        return actor;
    }

    private void AddMarker(Vector2 position, Step stage, string label)
    {
        var ring = new GameObject(label).AddComponent<LineRenderer>();
        ring.material = new Material(overlayShader) { color = stage == Step.Boot || stage == Step.Evacuation ? cyan : amber };
        ring.useWorldSpace = true;
        ring.loop = true;
        ring.positionCount = 24;
        ring.widthMultiplier = .046f;
        for (int i = 0; i < ring.positionCount; i++)
        {
            float angle = i * Mathf.PI * 2 / ring.positionCount;
            ring.SetPosition(i, World(position + new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * .62f, .055f));
        }
        markers.Add(new Marker { Position = position, Step = stage, Label = label, Ring = ring.gameObject });
    }
}
