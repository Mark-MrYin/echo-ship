using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class EchoPrototype
{
    public TextAsset commonKitGeometry;
    public Material[] commonKitMaterials;

    private readonly Dictionary<string, (Mesh mesh, Material material)[]> commonKit =
        new Dictionary<string, (Mesh mesh, Material material)[]>();
    private readonly List<(bool corner, Vector2 point, float yaw, float widthScale, float depthScale)> deckBulkheads =
        new List<(bool, Vector2, float, float, float)>();
    private bool commonRestShellActive;

    private void LoadCommonKit()
    {
        if (deckDoorways.Count == 0 && !groups.ContainsKey("Preview:RestShell")) return;
        if (commonKitGeometry == null)
        {
            if (deckDoorways.Count > 0) throw new InvalidDataException("The deck requires its door and wall art kit.");
            return;
        }
        Shader brushedSteel = Resources.Load<Shader>("EchoBrushedBulkhead");
        var textures = new Dictionary<string, Material>();
        foreach (Material material in commonKitMaterials)
            textures.Add(material.name, material);
        using var reader = new BinaryReader(new MemoryStream(commonKitGeometry.bytes));
        if (reader.ReadUInt32() != 0x54494B45) throw new InvalidDataException("Invalid room art kit.");
        int parts = reader.ReadInt32();
        for (int i = 0; i < parts; i++)
        {
            string name = ReadString(reader);
            int surfaceCount = reader.ReadInt32();
            var surfaces = new (Mesh mesh, Material material)[surfaceCount];
            for (int j = 0; j < surfaceCount; j++)
            {
                string finish = ReadString(reader);
                var color = new Color(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                float metallic = reader.ReadSingle(), roughness = reader.ReadSingle(), emission = reader.ReadSingle();
                int length = reader.ReadInt32();
                if (!textures.TryGetValue("Kit" + finish, out Material material))
                {
                    Color tint = color.gamma;
                    if (emission <= 0)
                    {
                        float attenuation = finish == "DoorPanel" ? .76f : 1;
                        tint = new Color(tint.r * .64f * attenuation, tint.g * .66f * attenuation,
                            tint.b * .68f * attenuation, tint.a);
                    }
                    material = MaterialFor("Kit " + finish, tint);
                    material.SetFloat("_Metallic", metallic);
                    material.SetFloat("_Glossiness", 1 - roughness);
                    ApplyBrushedSteel(material, brushedSteel, finish, tint);
                    if (emission > 0)
                    {
                        material.EnableKeyword("_EMISSION");
                        material.SetColor("_EmissionColor", color * emission);
                    }
                }
                surfaces[j] = (ReadArtworkMesh(reader, name, length), material);
            }
            commonKit.Add(name, surfaces);
        }
        if (reader.BaseStream.Position != reader.BaseStream.Length)
            throw new InvalidDataException("Trailing data in room art kit.");

        if (deckBulkheads.Count == 0)
            BuildRestKitWalls();
        else
            BuildDeckKitWalls();
        BuildCommonKitDoorways();
        if (groups.TryGetValue("Preview:RestShell", out Transform blockout)) blockout.gameObject.SetActive(false);
        commonRestShellActive = true;
    }

    private void ReadDeckBulkheadPlacements(BinaryReader reader)
    {
        if (reader.BaseStream.Position == reader.BaseStream.Length) return;
        if (reader.ReadUInt32() != 0x4C4C4157) throw new InvalidDataException("Invalid deck bulkhead placements.");
        int count = reader.ReadInt32();
        if (count <= 0 || reader.BaseStream.Length - reader.BaseStream.Position < count * 24L)
            throw new InvalidDataException("Invalid deck bulkhead placement count.");
        for (int i = 0; i < count; i++)
        {
            int part = reader.ReadInt32();
            var point = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            float yaw = reader.ReadSingle(), widthScale = reader.ReadSingle(), depthScale = reader.ReadSingle();
            if ((part != 0 && part != 1) || !(widthScale > 0) || !(depthScale > 0))
                throw new InvalidDataException("Invalid deck bulkhead placement.");
            deckBulkheads.Add((part == 1, point, yaw, widthScale, depthScale));
        }
    }

    private void BuildDeckKitWalls()
    {
        const float sectorSize = 7;
        var shell = new GameObject("全舰 / 拉丝钢舱壁").transform;
        shell.SetParent(transform, false);
        var batches = new Dictionary<(int x, int z, Material material), List<CombineInstance>>();
        foreach (var (corner, point, yaw, widthScale, depthScale) in deckBulkheads)
        {
            var placement = Matrix4x4.TRS(World(point), Quaternion.Euler(0, yaw, 0),
                new Vector3(widthScale, 1, depthScale));
            int x = Mathf.FloorToInt(point.x / sectorSize), z = Mathf.FloorToInt(point.y / sectorSize);
            foreach (var (mesh, material) in commonKit[corner ? "BulkheadInsideCorner" : "BulkheadPanel"])
            {
                var key = (x, z, material);
                if (!batches.TryGetValue(key, out var batch))
                {
                    batch = new List<CombineInstance>();
                    batches.Add(key, batch);
                }
                batch.Add(new CombineInstance { mesh = mesh, transform = placement });
            }
        }

        foreach (var entry in batches)
        {
            var (x, z, material) = entry.Key;
            int vertexCount = 0;
            foreach (CombineInstance item in entry.Value) vertexCount += item.mesh.vertexCount;
            var mesh = new Mesh
            {
                name = $"Bulkhead {x},{z} / {material.name}",
                indexFormat = vertexCount > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16
            };
            mesh.CombineMeshes(entry.Value.ToArray());
            mesh.UploadMeshData(true);
            var part = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
            part.transform.SetParent(shell, false);
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            part.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        Vector3 service = World(new Vector2(3, 18));
        KitPart("MaintenanceHatchBezel", shell, service, 90);
        KitPart("MaintenanceHatchFace", shell, service, 90);
        Debug.Log($"Installed {deckBulkheads.Count} deck bulkhead modules in {batches.Count} batches.");
    }

    private static void ApplyBrushedSteel(Material material, Shader shader, string finish, Color tint)
    {
        if (shader == null) return;
        (float metallic, float smoothness, float brightness) = finish switch
        {
            "WallPaint" => (.53f, .52f, .92f),
            "WallFrame" => (.66f, .46f, .93f),
            "WallTrim" => (.76f, .60f, 1.02f),
            "WallSkirt" => (.58f, .41f, .92f),
            "WallFastener" => (.82f, .56f, 1f),
            _ => (0f, 0f, 0f),
        };
        if (brightness == 0f) return;
        material.shader = shader;
        material.color = new Color(tint.r * brightness, tint.g * brightness, tint.b * brightness, tint.a);
        material.SetFloat("_Metallic", metallic);
        material.SetFloat("_Glossiness", smoothness);
    }

    private Transform KitPart(string name, Transform parent, Vector3 position, float yaw = 0, float widthScale = 1)
    {
        var root = new GameObject(name).transform;
        root.SetParent(parent, false);
        root.SetLocalPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
        root.localScale = new Vector3(widthScale, 1, 1);
        foreach (var (mesh, material) in commonKit[name])
        {
            var part = new GameObject(material.name, typeof(MeshFilter), typeof(MeshRenderer));
            part.transform.SetParent(root, false);
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            part.GetComponent<MeshRenderer>().sharedMaterial = material;
        }
        return root;
    }

    private void BuildRestKitWalls()
    {
        var shell = new GameObject("A 休息区 / 模块化舱壁试装").transform;
        shell.SetParent(transform, false);
        // The corner's fitted inner faces sit 12 mm from its pivot; the standard panel faces sit 87 mm from the wall line.
        Vector3 corner = World(new Vector2(3.075f, 22.925f));
        KitPart("BulkheadInsideCorner", shell, corner);
        Bounds bounds = commonKit["BulkheadInsideCorner"][0].mesh.bounds;
        float southStart = corner.x + bounds.max.x - .012f;
        float westEnd = -corner.z - bounds.max.z + .012f;
        KitPart("BulkheadPanel", shell, World(new Vector2((southStart + 5) / 2, 23)), 0, (5 - southStart) / 2);
        KitPart("BulkheadPanel", shell, World(new Vector2(6, 23)), 0, .993f);
        KitPart("BulkheadPanel", shell, World(new Vector2(3, (21 + westEnd) / 2)), 90, (westEnd - 21) / 2);
        KitPart("BulkheadPanel", shell, World(new Vector2(3, 20)), 90, .993f);
        Vector3 service = World(new Vector2(3, 18));
        KitPart("BulkheadPanel", shell, service, 90, .993f);
        KitPart("MaintenanceHatchBezel", shell, service, 90);
        KitPart("MaintenanceHatchFace", shell, service, 90);
    }

    private bool AddRestKitLamp(Vector2 point, bool alongX)
    {
        if (!commonRestShellActive) return false;
        float yaw = alongX ? 90 : 0;
        Vector3 mount = World(point, 3.0f);
        var housing = KitPart("CeilingLightHousing", deckCeiling.transform, mount, yaw);
        var lens = KitPart("CeilingLightDiffuser", housing, Vector3.zero);
        foreach (Renderer renderer in housing.GetComponentsInChildren<Renderer>())
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        var lamp = new GameObject("灯带补光").AddComponent<Light>();
        lamp.transform.SetParent(lens, false);
        lamp.transform.localPosition = Vector3.down * .23f;
        lamp.type = LightType.Point;
        lamp.range = 4.3f;
        lamp.intensity = .30f;
        lamp.color = new Color(.83f, .90f, 1);
        return true;
    }

    private IEnumerator PreviewCommonKit(string folder)
    {
        yield return null;
        try
        {
            Directory.CreateDirectory(folder);
            roomMode = RoomMode.Practice;
            Restart();
            control.Position = Vector2.zero;
            control.Yaw = 180;
            PlaceActor(control, Vector2.zero, 0);
            Require(commonRestShellActive && commonKit.Count == 11, "the rest-area art kit loaded its eleven parts");
            if (groups.TryGetValue("Preview:RestShell", out Transform oldShell))
                Require(!oldShell.gameObject.activeSelf, "the original shell in the sample area is hidden");
            CaptureCommonKitView(folder, "休息区_转角与墙板", new Vector2(7.65f, 19.6f), new Vector2(3.25f, 22.75f), 1.45f);
            CaptureCommonKitView(folder, "休息区_墙板侧光", new Vector2(7.4f, 21.85f), new Vector2(4.65f, 22.92f), 1.83f);
            CaptureCommonKitView(folder, "休息区_检修口", new Vector2(5.8f, 17.8f), new Vector2(3.13f, 18), 1.38f);
            CaptureCommonKitView(folder, "休息区_顶灯", new Vector2(6.8f, 20.65f), new Vector2(5.5f, 18), 2.8f);
            if (deckBulkheads.Count > 0)
            {
                CaptureCommonKitView(folder, "A休息区_西侧长椅", new Vector2(6.5f, 16.9f), crewBenchPlacements[0].point, .77f);
                CaptureCommonKitView(folder, "A休息区_东南长椅", new Vector2(9.9f, 20.75f), crewBenchPlacements[1].point, .77f);
                CaptureCommonKitView(folder, "A休息区_舰桥门前净空", new Vector2(9, 17.45f), BridgeHatch, 1.28f);
                CaptureCommonKitView(folder, "A休息区_广播器与壁灯", new Vector2(5.9f, 16.7f), new Vector2(6.2f, 13.15f), 2.10f);
                CaptureCommonKitView(folder, "A休息区_乘员储物柜", new Vector2(10.9f, 15.8f), crewLockerPlacements[1].center, 1.15f);
                CaptureCommonKitView(folder, "A休息区_原克隆舱位置", new Vector2(8.2f, 20.55f), new Vector2(5.7f, 20), .8f);
                CaptureCommonKitView(folder, "B舰桥_内转角", new Vector2(6.8f, 5.75f), new Vector2(3.1f, 2.12f), 1.36f);
                CaptureCommonKitView(folder, "B舰桥_刷卡器立座", new Vector2(8.05f, 7.8f), ReaderPosition, .82f);
                CaptureCommonKitView(folder, "C货舱_锁紧货架", new Vector2(27.8f, 17.15f), new Vector2(25, 14.65f), 1.05f);
                Vector2 cabinetEye = new Vector2(39, 22.7f);
                CaptureCommonKitView(folder, "C货舱_取件柜待取", cabinetEye, Equipment[2], .79f);
                modulePickupProgress = ModuleSlideTime * .91f;
                UpdateWorld(0);
                CaptureCommonKitView(folder, "C货舱_动力模块抽出", cabinetEye, Equipment[2], .79f);
                modulePickupProgress = 0;
                UpdateWorld(0);
                CaptureCommonKitView(folder, "D动力区_舱壁配电柜", new Vector2(43.2f, 5.3f), new Vector2(44, 2.31f), 1.16f);
                CaptureCommonKitView(folder, "D动力区_空托盘", new Vector2(49.16f, 5.27f), PowerModuleSocket, InstalledModuleHeight);
                CaptureCommonKitView(folder, "D动力区_空托盘侧移后", new Vector2(49.36f, 5.38f), PowerModuleSocket, InstalledModuleHeight);
                moduleInstalled = true;
                UpdateWorld(0);
                CaptureCommonKitView(folder, "D动力区_动力模块已安装", new Vector2(48.6f, 4.8f), PowerModuleSocket, .99f);
                moduleInstalled = false;
                UpdateWorld(0);
                CaptureCommonKitView(folder, "C货舱_南壁安保柜", new Vector2(23.32f, 21.65f),
                    (securityLockerPlacements[0].center + securityLockerPlacements[1].center) / 2, 1.12f);
                CaptureCommonKitView(folder, "D动力区_通道净空", new Vector2(39.4f, 5.68f), new Vector2(48f, 3.4f), 1.12f);
                CaptureCommonKitView(folder, "E后勤区_舱壁", new Vector2(41.6f, 31.8f), new Vector2(37.1f, 34.9f), 1.54f);
                CaptureCommonKitView(folder, "E后勤区_外勤复活克隆舱", new Vector2(42.6f, 30.4f), LogisticsClonePod, ClonePodInteractHeight);
                CaptureCommonKitView(folder, "E后勤区_备用克隆舱", new Vector2(43.05f, 29.87f), LogisticsSparePod, ClonePodInteractHeight);
                control.Position = LogisticsSparePod + new Vector2(-.8f, 1.28f);
                AimPreview(control, LogisticsSparePod, ClonePodInteractHeight);
                PlaceActor(control, Vector2.zero, 0);
                CaptureCommonKitView(folder, "E后勤区_克隆舱与船员", new Vector2(45.9f, 29.45f), LogisticsSparePod, .90f);
                control.Position = Vector2.zero;
                PlaceActor(control, Vector2.zero, 0);
                CaptureCommonKitView(folder, "E后勤区_电击枪充电台", new Vector2(47.18f, 31.48f), LogisticsCharger, .92f);
                CaptureCommonKitView(folder, "F逃生舱_约束座椅", new Vector2(11.45f, 29.75f), new Vector2(9.85f, 31.95f), .83f);
                CaptureCommonKitView(folder, "F逃生舱_发射控制台", new Vector2(8.94f, 29.85f), Equipment[7], .84f);
                CaptureCommonKitView(folder, "G实验区_舰长授权面板", new Vector2(61.25f, 16.9f), new Vector2(63.1f, 15.4f), 1.0f);
                CaptureCommonKitView(folder, "G实验区_加高样品隔离台", new Vector2(61.15f, 21.65f), Equipment[5], 1.02f);
                CaptureCommonKitView(folder, "A-C走廊_舱壁", new Vector2(17.6f, 18.0f), new Vector2(13.3f, 19.9f), 1.51f);
            }

            if (deckDoorways.Count > 0) VerifyDeckFixtureClearance();
            if (deckDoorways.Count == 0)
                CaptureDoorwayPreview(folder, BridgeGate, BridgeHatch, true);
            else
                foreach (var entry in deckDoorways)
                    CaptureDoorwayPreview(folder, entry.Key, entry.Value.point, entry.Value.horizontal);
            Debug.Log("ECHO COMMON KIT PREVIEW PASSED");
            Application.Quit();
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            Application.Quit(1);
        }
    }

    private void CaptureCommonKitView(string folder, string name, Vector2 eye, Vector2 focus, float focusHeight)
    {
        field.Position = eye;
        AimPreview(field, focus, focusHeight);
        PlaceActor(field, Vector2.zero, 0);
        FrameCamera();
        CaptureMapView(Path.Combine(folder, name + ".png"));
    }
}
