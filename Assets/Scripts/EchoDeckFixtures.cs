using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class EchoPrototype
{
    private readonly Dictionary<string, (Vector2 point, bool horizontal)> deckDoorways =
        new Dictionary<string, (Vector2, bool)>();
    private readonly List<(Vector2 point, bool horizontal)> wallFixtureAnchors = new List<(Vector2, bool)>();
    private readonly Dictionary<string, Transform> deckDoorFrames = new Dictionary<string, Transform>();
    private readonly List<Bounds> mountedWallFixtures = new List<Bounds>();
    private MaterialPropertyBlock doorLightBlock;

    private void ReadDeckFixturePlacements(BinaryReader reader)
    {
        if (reader.BaseStream.Position == reader.BaseStream.Length) return;
        if (reader.ReadUInt32() != 0x524F4F44) throw new InvalidDataException("Invalid deck doorway data.");
        int doorwayCount = reader.ReadInt32();
        for (int i = 0; i < doorwayCount; i++)
            deckDoorways.Add(ReadString(reader), (new Vector2(reader.ReadSingle(), reader.ReadSingle()), reader.ReadInt32() == 1));

        if (reader.ReadUInt32() != 0x504D414C) throw new InvalidDataException("Invalid wall fixture data.");
        int fixtureCount = reader.ReadInt32();
        if (fixtureCount < 0 || reader.BaseStream.Length - reader.BaseStream.Position != fixtureCount * 12L)
            throw new InvalidDataException("Invalid wall fixture count.");
        for (int i = 0; i < fixtureCount; i++)
            wallFixtureAnchors.Add((new Vector2(reader.ReadSingle(), reader.ReadSingle()), reader.ReadInt32() == 1));
    }

    private void BuildCommonKitDoorways()
    {
        var root = new GameObject("全舰 / 双叶隔离门").transform;
        root.SetParent(transform, false);
        doorLightBlock = new MaterialPropertyBlock();
        if (deckDoorways.Count == 0)
        {
            MountKitDoorway(BridgeGate, BridgeHatch, true, root);
            return;
        }
        foreach (var entry in deckDoorways)
        {
            var (point, horizontal) = entry.Value;
            MountKitDoorway(entry.Key, point, horizontal, root);
        }
        foreach (string id in doors.Keys)
            if (!deckDoorFrames.ContainsKey(id)) throw new InvalidDataException("Door has no art placement: " + id);
    }

    private void MountKitDoorway(string id, Vector2 point, bool horizontal, Transform root)
    {
        Vector3 center = World(point);
        float yaw = horizontal ? 0 : 90;
        Transform frame = KitPart("SlidingDoorFrame", root, center, yaw);
        frame.name = id + " / 隔离门框";
        deckDoorFrames.Add(id, frame);
        var lights = new[]
        {
            KitPart("DoorStatusLight_Front", frame, Vector3.zero).GetComponentInChildren<MeshRenderer>(),
            KitPart("DoorStatusLight_Back", frame, Vector3.zero).GetComponentInChildren<MeshRenderer>(),
        };
        if (!doors.TryGetValue(id, out Door door))
        {
            // Open passages keep their original clear opening and get the matching frame.
            SetDoorLightTint(lights, cyan);
            return;
        }
        if (door.Center != point || horizontal != (door.Travel.x > 0))
            throw new InvalidDataException("Door art and collision are misaligned: " + id);
        foreach (MeshRenderer renderer in door.Left.GetComponentsInChildren<MeshRenderer>()) renderer.enabled = false;
        foreach (MeshRenderer renderer in door.Right.GetComponentsInChildren<MeshRenderer>()) renderer.enabled = false;
        door.ClosedOffset = 0;
        door.VisualLeft = KitPart("SlidingDoorLeaf_L", door.Left, center, yaw);
        door.VisualRight = KitPart("SlidingDoorLeaf_R", door.Right, center, yaw);
        door.StatusLights = lights;
        if (id == BridgeGate || id == "C-Main" || id == "C-Side")
            AddDoorMarkings(frame, id);
    }

    private void AddDoorMarkings(Transform frame, string id)
    {
        Color tint = id == BridgeGate ? DefenseDoorAccent : id == "C-Side" ? SideDoorAccent : cyan;
        Material paint = MaterialFor(id + " fixture marking", tint);
        float[] levels = id == BridgeGate ? new[] { 1.08f, 1.30f, 1.52f }
            : id == "C-Side" ? new[] { .88f } : new[] { 1.30f };
        foreach (float face in new[] { -.20f, .20f })
        foreach (float jamb in new[] { -1.11f, 1.11f })
        foreach (float height in levels)
        {
            Vector3 size = id == "C-Side" ? new Vector3(.11f, .50f, .025f) : new Vector3(.20f, .10f, .025f);
            Part("门型识别标记", frame, PrimitiveType.Cube, new Vector3(jamb, height, face), size, paint);
        }
    }

    private void UpdateDoorStatusLights(Door door, bool broken)
    {
        if (door.StatusLights == null) return;
        int state = broken ? 2 : door.Open ? 1 : 0;
        if (state == door.LightState) return;
        door.LightState = state;
        SetDoorLightTint(door.StatusLights, state == 2 ? red : state == 1 ? cyan : amber);
    }

    private void SetDoorLightTint(MeshRenderer[] lights, Color tint)
    {
        doorLightBlock.SetColor("_Color", tint);
        doorLightBlock.SetColor("_EmissionColor", tint * .60f);
        foreach (MeshRenderer light in lights) light.SetPropertyBlock(doorLightBlock);
    }

    private void BuildDeckWallFixtures()
    {
        if (wallFixtureAnchors.Count == 0) return;
        var root = new GameObject("全舰 / 舱壁灯").transform;
        root.SetParent(transform, false);
        Material housing = MaterialFor("Wall light housing", new Color(.18f, .20f, .22f));
        Material lens = MaterialFor("Wall light diffuser", new Color(.95f, .63f, .29f));
        lens.EnableKeyword("_EMISSION");
        lens.SetColor("_EmissionColor", new Color(.51f, .21f, .058f));
        List<Bounds> obstacles = WallFixtureObstacles();

        const float housingDepth = .090f;
        const float housingWidth = .76f;
        const float wallFaceLimit = .115f;
        float[] shifts = { 0, -.28f, .28f, -.55f, .55f };
        float[] mountingFeet = { -.29f, .29f };
        foreach (var (source, horizontal) in wallFixtureAnchors)
        {
            foreach (var (corner, panel, yaw, halfSpan, depthScale) in deckBulkheads)
            {
                if (corner || halfSpan < .42f) continue;
                Quaternion rotation = Quaternion.Euler(0, yaw, 0);
                Vector3 forward = rotation * Vector3.forward;
                Vector3 right = rotation * Vector3.right;
                var normal = new Vector2(forward.x, -forward.z);
                var tangent = new Vector2(right.x, -right.z);
                if (horizontal != (Mathf.Abs(tangent.x) > .5f)) continue;
                Vector2 wallLine = panel - normal * wallFaceLimit * (1 - depthScale);
                Vector2 delta = source - wallLine;
                float along = Vector2.Dot(delta, tangent);
                if (Mathf.Abs(Vector2.Dot(delta, normal)) > .006f || Mathf.Abs(along) > halfSpan + .04f)
                    continue;
                foreach (float shift in shifts)
                {
                    float margin = halfSpan - .42f;
                    float distance = Mathf.Clamp(along + shift, -margin, margin);
                    Vector3 seat = World(wallLine + tangent * distance + normal * wallFaceLimit, 2.46f);
                    Vector3 size = horizontal ? new Vector3(housingWidth, .16f, .104f) : new Vector3(.104f, .16f, housingWidth);
                    var envelope = new Bounds(seat + forward * .052f, size);
                    var clearance = envelope;
                    clearance.Expand(.11f);
                    if (obstacles.Exists(clearance.Intersects)) continue;
                    var lamp = new GameObject("舱壁灯").transform;
                    lamp.SetParent(root, false);
                    lamp.SetLocalPositionAndRotation(seat, rotation);
                    Part("灯座", lamp, PrimitiveType.Cube, new Vector3(0, 0, housingDepth / 2), new Vector3(housingWidth, .16f, housingDepth), housing);
                    Part("透光条", lamp, PrimitiveType.Cube, new Vector3(0, 0, .092f), new Vector3(.60f, .065f, .020f), lens)
                        .GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                    foreach (float side in mountingFeet)
                        Part("贴墙支脚", lamp, PrimitiveType.Cube, new Vector3(side, 0, -.014f), new Vector3(.055f, .12f, .028f), housing);
                    obstacles.Add(envelope);
                    mountedWallFixtures.Add(envelope);
                    break;
                }
            }
        }
        Debug.Log($"Installed {mountedWallFixtures.Count} clear wall fixtures from {wallFixtureAnchors.Count} source locations.");
    }

    private List<Bounds> WallFixtureObstacles()
    {
        var obstacles = new List<Bounds>();
        foreach (Transform frame in deckDoorFrames.Values)
            foreach (Renderer renderer in frame.GetComponentsInChildren<Renderer>()) obstacles.Add(renderer.bounds);
        foreach (MeshRenderer broadcast in broadcastModels)
            if (broadcast != null) obstacles.Add(broadcast.bounds);
        foreach (Renderer renderer in deckProps.GetComponentsInChildren<Renderer>())
            if (renderer.enabled) obstacles.Add(renderer.bounds);
        return obstacles;
    }

    private void VerifyDeckFixtureClearance()
    {
        Require(deckDoorFrames.Count == deckDoorways.Count && deckDoorFrames.Count == 8,
            "all eight doorways use the new frame");
        List<Bounds> obstacles = WallFixtureObstacles();
        bool clear = mountedWallFixtures.Count > 0;
        foreach (Bounds lamp in mountedWallFixtures)
        {
            clear &= !obstacles.Exists(lamp.Intersects);
            obstacles.Add(lamp);
        }
        Require(clear, "wall lights clear the door frames, broadcasts, equipment and neighboring lights");

        int benches = 0;
        foreach (Transform prop in deckProps)
        {
            if (prop.name != "乘员休息长椅") continue;
            benches++;
            Bounds bounds = prop.GetComponent<Renderer>().bounds;
            var floorBounds = Rect.MinMaxRect(bounds.min.x, -bounds.max.z, bounds.max.x, -bounds.min.z);
            bool overlap = solid.Exists(other => other.Overlaps(floorBounds) &&
                (other.center - floorBounds.center).sqrMagnitude > .0001f);
            Require(!overlap, $"crew bench {benches} clears cabinets, bulkheads and other fixed equipment");
        }
        Require(benches == 2, "both rest-area benches are fitted at the side walls");
        Require(ClearRay(new Vector2(9, 14), new Vector2(9, 17), PlayerRadius)
            && ClearRay(new Vector2(9, 14), new Vector2(9, 17), HunterRadius),
            "the bridge approach is clear for both crew and the hunter");
    }

    private void CaptureDoorwayPreview(string folder, string id, Vector2 center, bool horizontal)
    {
        Vector2 side = id == BridgeGate ? Vector2.up : horizontal ? Vector2.down : Vector2.left;
        Vector2 eye = center + side * 3.1f;
        if (doors.TryGetValue(id, out Door door))
        {
            door.Open = false;
            UpdateWorld(.4f);
            Renderer left = door.VisualLeft.GetComponentInChildren<Renderer>();
            Renderer right = door.VisualRight.GetComponentInChildren<Renderer>();
            float gap = horizontal ? right.bounds.min.x - left.bounds.max.x : left.bounds.min.z - right.bounds.max.z;
            Require(!CanStand(center, PlayerRadius) && Mathf.Abs(gap) < .025f, id + " closes visually and blocks movement");
            CaptureCommonKitView(folder, id + "_关闭", eye, center, 1.52f);
            door.Open = true;
            UpdateWorld(.4f);
            gap = horizontal ? right.bounds.min.x - left.bounds.max.x : left.bounds.min.z - right.bounds.max.z;
            Require(gap >= 2f, id + " retracts both leaves beyond the full opening");
        }
        Require(ClearRay(center + side * .75f, center - side * .75f, PlayerRadius), id + " keeps its walkable opening");
        CaptureCommonKitView(folder, id + "_通行", eye, center, 1.52f);
        CaptureCommonKitView(folder, id + "_反向通行", center - side * 2.65f, center, 1.52f);
    }
}
