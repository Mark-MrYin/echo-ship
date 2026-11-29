using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class EchoPrototype
{
    private readonly Dictionary<string, Mesh> artwork = new Dictionary<string, Mesh>();
    private readonly List<(Vector2 point, float yaw)> crewBenchPlacements = new List<(Vector2, float)>();
    private readonly List<Rect> crewLockerPlacements = new List<Rect>();
    private readonly List<Rect> securityLockerPlacements = new List<Rect>();
    private static readonly Vector3 CargoRackDimensions = new Vector3(4f, 1.95f, 1.15f);
    private static readonly Vector3 ModuleCabinetDimensions = new Vector3(1.76f, 1.36f, .90f);
    private const float CargoRailBaseHeight = .59f, CargoModuleHeight = .668f, CargoRailTravel = .55f;
    private const float CargoModuleLateralTravel = .022f, PowerModuleDockHeight = .74f, InstalledModuleHeight = .90f;
    private static readonly Vector3 PowerModuleDimensions = new Vector3(.42f, .182f, .28f);
    private static readonly Vector2 PowerModuleSocket = new Vector2(48.47f, 6.52f);
    private const float SampleStandHeight = .95f, SampleIsolationAimHeight = 1.18f;
    private static readonly Vector3 SampleIsolationDimensions = new Vector3(.86f, .42f, .68f);
    private static readonly Vector2 LogisticsSparePod = new Vector2(44.8f, 32.3f);
    private static readonly Vector3 ClonePodDimensions = new Vector3(1.48f, .98f, 3.05f);
    private const float ClonePodInteractHeight = .84f;
    private Transform deckProps;
    public Material crewBenchMaterial;
    public Material powerCabinetMaterial;
    public Material captainPanelMaterial;
    public Material escapeSeatMaterial;
    public Material crewLockerMaterial;
    public Material moduleCabinetMaterial;
    public Material escapeConsoleMaterial;
    public Material stunChargerMaterial;
    public Material powerModuleMaterial;
    public Material sampleIsolationMaterial;
    public GameObject sampleIsolationStandModel;
    public GameObject moduleRailFixedModel, moduleRailCarriageModel, moduleDockModel, captainStandModel, readerStandModel;
    private Transform moduleRailCarriage;
    public Material clonePodMaterial;

    private void LoadArtwork()
    {
        foreach (TextAsset asset in artworkModels)
            artwork.Add(asset.name, ReadArtworkMesh(asset));
        BindSuitVertices(artwork["CrewSuit"]);
        deckProps = new GameObject("舱室设备 / FBX 替换件").transform;
        deckProps.SetParent(transform, false);

        foreach (float x in new[] { 6.2f, 9.2f, 12.2f })
        {
            AddProp("BridgeDesk", "舰桥控制台", x, 4.35f, 0, 180, new Vector3(2.21f, 1.49f, .89f));
            AddProp("Seat", "舰桥座椅", x, 5.56f, 0, 0, new Vector3(.70f, 1.16f, .72f));
            solid.Add(new Rect(x - .28f, 5.24f, .56f, .59f));
        }

        AddProp("AccessTerminal", "货舱接线台", 20.15f, 16.25f, 0, 154, new Vector3(.81f, 1.27f, .58f));
        AddCargoRack("货舱北侧货柜", new Vector2(25f, 14.65f), 180);
        AddCargoRack("货舱南侧货柜", new Vector2(25.5f, 20.2f), 0);
        AddProp("AccessTerminal", "货舱收容终端", 32, 20.5f, 0, 180, new Vector3(.83f, 1.26f, .59f));
        AddProp("PowerTerminal", "动力区配电终端", 47.8f, 6.5f, 0, 0, new Vector3(.85f, 1.41f, .65f));
        AddProp("CaptainPanel", "舰长授权终端", 63.1f, 15.4f, .65f, -90, new Vector3(.81f, .60f, .63f), captainPanelMaterial);
        AddCaptainPanelStand();
        AddSampleIsolationStation();
        AddContainmentPod("ContainmentPodA", "实验区收容舱 A", new Vector2(55.4f, 15.65f), containmentPodAMaterial);
        AddContainmentPod("ContainmentPodB", "实验区收容舱 B", new Vector2(55.4f, 20.35f), containmentPodBMaterial);
        AddProp("EscapeConsole", "逃生舱发射台", 8, 32.3f, 0, 0, new Vector3(.82f, 1.29f, .66f), escapeConsoleMaterial);
        foreach (float x in new[] { 6.1f, 9.85f })
            AddProp("EscapeSeat", "逃生舱约束座椅", x, 31.95f, 0, 0, new Vector3(1.04f, 1.55f, 1.20f), escapeSeatMaterial);
        foreach (var (seat, yaw) in crewBenchPlacements)
            AddProp("CrewBench", "乘员休息长椅", seat.x, seat.y, 0, yaw, new Vector3(2.55f, 1.24f, .66f), crewBenchMaterial);
        foreach (Rect locker in crewLockerPlacements)
            AddProp("CrewLocker", "乘员储物柜", locker.center.x, locker.center.y, 0, 180,
                new Vector3(locker.width, 2.10f, locker.height), crewLockerMaterial);
        foreach (Rect locker in securityLockerPlacements)
            AddProp("CrewLocker", "货舱安保柜", locker.center.x, locker.center.y, 0, 0,
                new Vector3(locker.width, 2.10f, locker.height), crewLockerMaterial);
        Vector2 moduleCabinet = Equipment[2] - Vector2.up * .18f;
        AddProp("ModuleCabinet", "动力模块取件柜", moduleCabinet.x, moduleCabinet.y, 0, 180,
            ModuleCabinetDimensions, moduleCabinetMaterial);
        var footprint = new Vector2(ModuleCabinetDimensions.x, ModuleCabinetDimensions.z);
        solid.Add(new Rect(moduleCabinet - footprint / 2, footprint));
        AddProp("StunCharger", "电击枪充电台", LogisticsCharger.x, 33.85f, 0, 0,
            new Vector3(1.12f, 1.38f, .72f), stunChargerMaterial);
        AddClonePod("外勤复活克隆舱", LogisticsClonePod);
        AddClonePod("备用克隆舱", LogisticsSparePod);
        AddProp("PowerCabinet", "舱壁配电柜", 44f, 2.307f, .27f, 180,
            new Vector3(1.82f, 1.28f, .44f), powerCabinetMaterial);

        for (int feed = 1; feed < feeds.Length; feed++)
        {
            if (feed == PulseMonitor) continue;
            var view = feeds[feed];
            Vector3 direction = Vector3.ProjectOnPlane(view.Aim - view.Lens, Vector3.up).normalized;
            Vector3 housing = view.Lens - direction * .25f;
            float yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            AddProp("Camera", "监控 / " + view.Name, housing.x, -housing.z, housing.y - .18f, yaw, new Vector3(.62f, .36f, .46f));
        }
        Debug.Log($"Imported artwork: {artwork.Count} meshes and {deckProps.childCount} equipment placements.");
    }

    private void AddClonePod(string label, Vector2 point)
    {
        AddProp("ClonePod", label, point.x, point.y, 0, 90, ClonePodDimensions, clonePodMaterial);
        var footprint = new Vector2(ClonePodDimensions.z, ClonePodDimensions.x);
        solid.Add(new Rect(point - footprint / 2, footprint));
    }

    private void AddCaptainPanelStand()
    {
        MountEquipmentModel(captainStandModel, "舰长授权面板底座", deckProps, Equipment[4], 0, -90);
    }

    private Transform MountEquipmentModel(GameObject model, string label, Transform parent, Vector2 point, float height, float yaw = 0)
    {
        Transform instance = Instantiate(model, parent, false).transform;
        instance.name = label;
        instance.SetLocalPositionAndRotation(World(point, height), Quaternion.Euler(0, yaw, 0) * instance.localRotation);
        return instance;
    }

    private void BuildModuleHardware()
    {
        MountEquipmentModel(moduleRailFixedModel, "货柜固定导轨", transform, Equipment[2], CargoRailBaseHeight);
        moduleRailCarriage = MountEquipmentModel(moduleRailCarriageModel, "货柜伸缩内轨", transform, Equipment[2], CargoRailBaseHeight);
        storedModule = AddProp("PowerModule", "货舱动力模块", Equipment[2].x, Equipment[2].y, CargoModuleHeight,
            180, PowerModuleDimensions, powerModuleMaterial, transform);
        MountEquipmentModel(moduleDockModel, "配电终端模块槽", transform, PowerModuleSocket, PowerModuleDockHeight);
        mountedModule = AddProp("PowerModule", "已安装动力模块", PowerModuleSocket.x, PowerModuleSocket.y,
            InstalledModuleHeight, 0, PowerModuleDimensions, powerModuleMaterial, transform);
    }

    private void AddSampleIsolationStation()
    {
        var stand = new GameObject("实验区隔离台").transform;
        stand.SetParent(deckProps, false);
        stand.SetLocalPositionAndRotation(World(Equipment[5]), Quaternion.Euler(0, -90, 0));
        Instantiate(sampleIsolationStandModel, stand, false).name = "Blender落地底座";
        AddProp("SampleIsolation", "六槽操作面", 0, 0, SampleStandHeight, 0, SampleIsolationDimensions, sampleIsolationMaterial, stand);
    }

    private void AddCargoRack(string label, Vector2 position, float yaw)
    {
        AddProp("CargoRack", label, position.x, position.y, 0, yaw, CargoRackDimensions, cargoRackMaterial);
        var footprint = new Vector2(CargoRackDimensions.x, CargoRackDimensions.z);
        solid.Add(new Rect(position - footprint / 2, footprint));
    }

    private void AddContainmentPod(string model, string label, Vector2 position, Material material)
    {
        Vector3 size = artwork[model].bounds.size;
        Vector3 dimensions = size * (4f / size.x);
        AddProp(model, label, position.x, position.y, 0, 90, dimensions, material);
        var footprint = new Vector2(dimensions.z, dimensions.x);
        solid.Add(new Rect(position - footprint / 2, footprint));
    }

    private GameObject AddProp(string model, string label, float x, float z, float height, float yaw, Vector3 dimensions,
        Material material = null, Transform parent = null)
    {
        Mesh mesh = artwork[model];
        var go = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent == null ? deckProps : parent, false);
        go.transform.SetLocalPositionAndRotation(World(new Vector2(x, z), height), Quaternion.Euler(0, yaw, 0));
        Vector3 size = mesh.bounds.size;
        go.transform.localScale = new Vector3(dimensions.x / size.x, dimensions.y / size.y, dimensions.z / size.z);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        go.GetComponent<MeshRenderer>().sharedMaterial = material != null ? material : deckArtMaterial;
        return go;
    }

    private static Mesh ReadArtworkMesh(TextAsset asset)
    {
        using var reader = new BinaryReader(new MemoryStream(asset.bytes));
        return ReadArtworkMesh(reader, asset.name, (int)reader.BaseStream.Length);
    }

    private static Mesh ReadArtworkMesh(BinaryReader reader, string name, int byteCount)
    {
        int count = reader.ReadInt32(), triangleIndices = reader.ReadInt32();
        if (count < 3 || triangleIndices < 3 || triangleIndices % 3 != 0 || 8L + count * 32L + triangleIndices * 4L != byteCount)
            throw new InvalidDataException("Invalid artwork mesh " + name);
        var vertices = new Vector3[count];
        var normals = new Vector3[count];
        var uvs = new Vector2[count];
        for (int i = 0; i < count; i++)
        {
            vertices[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            normals[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            uvs[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
        }
        var indices = new int[triangleIndices];
        for (int i = 0; i < indices.Length; i++) indices[i] = reader.ReadInt32();
        var mesh = new Mesh { name = name, indexFormat = count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        mesh.vertices = vertices;
        mesh.normals = normals;
        mesh.uv = uvs;
        mesh.triangles = indices;
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        return mesh;
    }

    // Bind points are in the normalized suit's rest pose, measured in metres from the feet.
    private static readonly Vector3[] BindPoints = {
        new Vector3(0, .99f, .018f),
        new Vector3(-.147f, .943f, .022f), new Vector3(.147f, .943f, .022f),
        new Vector3(-.163f, .53f, .038f), new Vector3(.163f, .53f, .038f),
        new Vector3(-.227f, 1.465f, .029f), new Vector3(.227f, 1.465f, .029f),
        new Vector3(-.346f, 1.20f, .036f), new Vector3(.346f, 1.20f, .036f),
        new Vector3(-.192f, .149f, .017f), new Vector3(.192f, .149f, .017f), new Vector3(0, 1.54f, .037f)
    };
    private static readonly string[] JointNames = { "躯干", "左大腿", "右大腿", "左小腿", "右小腿", "左上臂", "右上臂", "左前臂", "右前臂", "左脚", "右脚", "头" };
    private static readonly int[] JointParents = { -1, 0, 0, 1, 2, 0, 0, 5, 6, 3, 4, 0 };

    private static void BindSuitVertices(Mesh mesh)
    {
        Vector3[] verts = mesh.vertices;
        var weights = new BoneWeight[verts.Length];
        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 p = verts[i];
            if (p.y > 1.49f)
            {
                float head = Blend(1.49f, 1.61f, p.y);
                weights[i] = OrderedWeights(11, head, 0, 1 - head, 0, 0);
                continue;
            }
            int side = p.x < 0 ? 0 : 1;
            float x = Mathf.Abs(p.x);
            float armEdge = Mathf.Lerp(.221f, .296f, Mathf.Clamp01((1.46f - p.y) / .42f));
            // Below the belt the source has a clear horizontal gap between gloves and trousers.
            float arm = Blend(armEdge - .035f, armEdge + .035f, x) * Blend(.72f, .75f, p.y) * (1 - Blend(1.47f, 1.57f, p.y));
            float leg = (1 - arm) * (1 - Blend(.855f, 1.03f, p.y));
            if (p.y >= .83f) leg *= Blend(.012f, .071f, x);
            float torso = 1 - arm - leg;
            if (arm >= leg)
            {
                float forearm = 1 - Blend(1.155f, 1.255f, p.y);
                weights[i] = OrderedWeights(0, torso, 5 + side, arm * (1 - forearm), 7 + side, arm * forearm);
            }
            else
            {
                float shin = 1 - Blend(.465f, .59f, p.y);
                float foot = 1 - Blend(.12f, .218f, p.y);
                weights[i] = OrderedWeights(0, torso, 1 + side, leg * (1 - shin), 3 + side, leg * shin * (1 - foot), 9 + side, leg * shin * foot);
            }
        }
        mesh.boneWeights = weights;
        var bindPoses = new Matrix4x4[BindPoints.Length];
        for (int i = 0; i < bindPoses.Length; i++) bindPoses[i] = Matrix4x4.Translate(-BindPoints[i]);
        mesh.bindposes = bindPoses;
    }

    private static float Blend(float start, float end, float value) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, end, value));

    private static BoneWeight OrderedWeights(int a, float wa, int b, float wb, int c, float wc, int d = 0, float wd = 0)
    {
        if (wa < wb) { (a, b) = (b, a); (wa, wb) = (wb, wa); }
        if (wb < wc) { (b, c) = (c, b); (wb, wc) = (wc, wb); }
        if (wa < wb) { (a, b) = (b, a); (wa, wb) = (wb, wa); }
        if (wc < wd) { (c, d) = (d, c); (wc, wd) = (wd, wc); }
        if (wb < wc) { (b, c) = (c, b); (wb, wc) = (wc, wb); }
        if (wa < wb) { (a, b) = (b, a); (wa, wb) = (wb, wa); }
        float total = wa + wb + wc + wd;
        return new BoneWeight { boneIndex0 = a, boneIndex1 = b, boneIndex2 = c, boneIndex3 = d,
            weight0 = wa / total, weight1 = wb / total, weight2 = wc / total, weight3 = wd / total };
    }

    private Actor BuildCrewRig(Transform root)
    {
        var bones = new Transform[BindPoints.Length];
        for (int i = 0; i < bones.Length; i++)
        {
            int parent = JointParents[i];
            bones[i] = new GameObject(JointNames[i]).transform;
            bones[i].SetParent(parent < 0 ? root : bones[parent], false);
            bones[i].localPosition = BindPoints[i] - (parent < 0 ? Vector3.zero : BindPoints[parent]);
        }
        var suit = new GameObject("航域玩家 / 贴图与骨骼", typeof(SkinnedMeshRenderer));
        suit.transform.SetParent(root, false);
        var renderer = suit.GetComponent<SkinnedMeshRenderer>();
        renderer.sharedMesh = artwork["CrewSuit"];
        renderer.sharedMaterial = suitArtMaterial;
        renderer.bones = bones;
        renderer.rootBone = root;
        renderer.quality = SkinQuality.Bone4;
        renderer.localBounds = new Bounds(new Vector3(0, .91f, 0), new Vector3(1.3f, 2.2f, 1.3f));
        return new Actor { Root = root, Joints = bones };
    }
}
