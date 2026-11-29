using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class EchoPrototype
{
    private enum GearMove : byte { None, Fire, Scan }
    private const float DrawTime = .15f, ArcTime = .20f, FireTime = .63f;
    private const float ScanTime = .82f, ScanContactTime = .39f, ReaderHeight = 1.32f;
    private static readonly Vector2 ReaderPosition = new Vector2(8.73f, 6.43f);
    private static readonly Vector3 LeftGrip = new Vector3(-.106f, -.299f, .025f);
    private static readonly Vector3 RightGrip = new Vector3(.106f, -.299f, .025f);
    private static readonly int ArcFrame = Shader.PropertyToID("_Frame");
    private static readonly int ArcTint = Shader.PropertyToID("_Tint");
    private static readonly Color DischargeColor = new Color(.32f, .82f, 1);
    private Transform cardReader, accessBadge;
    private Light readerPulse;
    private AudioSource readerSpeaker;
    private AudioClip stunZap;
    private Vector3[,] shootPose, scanPose;

    private sealed class GearPresentation
    {
        public GearMove Move;
        public byte Number;
        public float Started, ReaderFlashUntil;
        public bool Played;
        public Transform Device;
        public MeshRenderer Arc;
        public Light Flash;
        public SkinnedMeshRenderer FirstPersonArms;
        public MeshRenderer[] FirstPersonSleeves;
        public readonly MaterialPropertyBlock ArcProperties = new MaterialPropertyBlock();
    }

    private void BuildEquipment()
    {
        using var input = new BinaryReader(new MemoryStream(gearMotionData.bytes));
        if (input.ReadUInt32() != 0x52414547) throw new InvalidDataException("Invalid equipment motion header.");
        shootPose = ReadGearPose(input);
        scanPose = ReadGearPose(input);
        if (input.BaseStream.Position != input.BaseStream.Length) throw new InvalidDataException("Invalid equipment motion length.");

        MountEquipmentModel(readerStandModel, "刷卡器落地支架", deckProps, ReaderPosition, 0, 180);
        solid.Add(new Rect(ReaderPosition.x - .135f, ReaderPosition.y - .11f, .27f, .22f));
        cardReader = MakeGearMesh("舰桥刷卡器", artwork["CardReader"], deckProps);
        cardReader.SetPositionAndRotation(World(ReaderPosition + Vector2.up * .055f, ReaderHeight), Quaternion.Euler(0, 180, 0));
        readerSpeaker = MakeSoundSource(cardReader.gameObject, 6);
        readerPulse = MakeGearLight(cardReader, "读卡状态灯", cyan, .65f);
        readerPulse.transform.localPosition = new Vector3(0, .04f, .15f);

        var badgeFace = MaterialFor("Access badge", new Color(.66f, .74f, .76f));
        accessBadge = new GameObject("中控授权卡").transform;
        accessBadge.SetParent(transform, false);
        Part("卡片", accessBadge, PrimitiveType.Cube, Vector3.zero, new Vector3(.086f, .054f, .005f), badgeFace);
        Part("权限色条", accessBadge, PrimitiveType.Cube, new Vector3(0, .015f, .003f), new Vector3(.073f, .009f, .001f),
            MaterialFor("Badge electronics", cyan));
        accessBadge.gameObject.SetActive(false);

        stunZap = Sound("StunZap");
        Mesh gloves = ExtractGearGloves(artwork["CrewSuit"]);
        Mesh sleeve = MakeSleeveMesh();
        Material sleeveMaterial = MaterialFor("Suit sleeve", new Color(.22f, .29f, .32f));
        BuildActorEquipment(field, gloves, sleeve, sleeveMaterial);
        BuildActorEquipment(control, gloves, sleeve, sleeveMaterial);
    }

    private static Vector3[,] ReadGearPose(BinaryReader input)
    {
        int count = input.ReadInt32();
        if (count < 2 || count > 180) throw new InvalidDataException("Invalid equipment pose count.");
        var poses = new Vector3[count, 4];
        for (int frame = 0; frame < count; frame++)
            for (int joint = 0; joint < 4; joint++)
                poses[frame, joint] = new Vector3(input.ReadSingle(), input.ReadSingle(), input.ReadSingle());
        return poses;
    }

    private Transform MakeGearMesh(string name, Mesh mesh, Transform parent)
    {
        var item = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        item.transform.SetParent(parent, false);
        item.GetComponent<MeshFilter>().sharedMesh = mesh;
        item.GetComponent<MeshRenderer>().sharedMaterial = equipmentArtMaterial;
        return item.transform;
    }

    private static Light MakeGearLight(Transform parent, string name, Color color, float range)
    {
        var light = new GameObject(name, typeof(Light)).GetComponent<Light>();
        light.transform.SetParent(parent, false);
        light.type = LightType.Point;
        light.color = color;
        light.range = range;
        light.enabled = false;
        return light;
    }

    private static Mesh ExtractGearGloves(Mesh suit)
    {
        var positions = suit.vertices;
        var bones = suit.boneWeights;
        var visible = new bool[positions.Length];
        for (int i = 0; i < bones.Length; i++)
        {
            int joint = bones[i].boneIndex0;
            visible[i] = (joint == 7 || joint == 8) && positions[i].y < 1.035f;
            if (!visible[i]) continue;
            bones[i] = new BoneWeight { boneIndex0 = joint, weight0 = 1 };
        }
        var source = suit.triangles;
        var triangles = new System.Collections.Generic.List<int>();
        for (int i = 0; i < source.Length; i += 3)
        {
            if (!visible[source[i]] || !visible[source[i + 1]] || !visible[source[i + 2]]) continue;
            triangles.Add(source[i]);
            triangles.Add(source[i + 1]);
            triangles.Add(source[i + 2]);
        }
        Mesh mesh = Instantiate(suit);
        mesh.name = "First-person suit gloves";
        mesh.boneWeights = bones;
        mesh.SetTriangles(triangles, 0, false);
        return mesh;
    }

    private static Mesh MakeSleeveMesh()
    {
        const int sides = 12;
        float[] heights = { 0, .07f, .81f, .92f, 1 };
        float[] radii = { .87f, 1, .81f, .78f, .71f };
        var vertices = new Vector3[heights.Length * sides + 2];
        var triangles = new System.Collections.Generic.List<int>();
        for (int ring = 0; ring < heights.Length; ring++)
        {
            for (int side = 0; side < sides; side++)
            {
                float angle = side * Mathf.PI * 2 / sides;
                int current = ring * sides + side;
                vertices[current] = new Vector3(Mathf.Cos(angle) * radii[ring], heights[ring], Mathf.Sin(angle) * radii[ring]);
                int next = ring * sides + (side + 1) % sides;
                if (ring < heights.Length - 1)
                {
                    triangles.Add(current); triangles.Add(current + sides); triangles.Add(next);
                    triangles.Add(next); triangles.Add(current + sides); triangles.Add(next + sides);
                }
                if (ring == 0)
                {
                    triangles.Add(vertices.Length - 2); triangles.Add(current); triangles.Add(next);
                }
                if (ring == heights.Length - 1)
                {
                    triangles.Add(vertices.Length - 1); triangles.Add(next); triangles.Add(current);
                }
            }
        }
        vertices[vertices.Length - 2] = Vector3.zero;
        vertices[vertices.Length - 1] = Vector3.up;
        var mesh = new Mesh { name = "First-person padded sleeve", vertices = vertices, triangles = triangles.ToArray() };
        mesh.RecalculateNormals();
        return mesh;
    }

    private static MeshRenderer AddSleeve(Transform bone, Vector3 start, Vector3 end, float radius, Mesh mesh, Material material)
    {
        var part = new GameObject("第一人称袖套", typeof(MeshFilter), typeof(MeshRenderer));
        part.transform.SetParent(bone, false);
        part.transform.SetLocalPositionAndRotation(start, Quaternion.FromToRotation(Vector3.up, end - start));
        part.transform.localScale = new Vector3(radius, (end - start).magnitude, radius);
        part.GetComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = part.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.enabled = false;
        return renderer;
    }

    private void BuildActorEquipment(Actor actor, Mesh gloves, Mesh sleeve, Material sleeveMaterial)
    {
        var state = actor.Gear;
        state.Device = MakeGearMesh("手持电击枪", artwork["StunDevice"], actor.Root);
        state.Device.gameObject.SetActive(false);
        state.Arc = Part("短脉冲电弧", transform, PrimitiveType.Quad, Vector3.zero, Vector3.one, stunArcMaterial)
            .GetComponent<MeshRenderer>();
        state.Arc.shadowCastingMode = ShadowCastingMode.Off;
        state.Arc.receiveShadows = false;
        state.Arc.enabled = false;
        state.Flash = MakeGearLight(state.Device, "电击枪放电", DischargeColor, 2.5f);

        var sleeveObject = new GameObject("第一人称 / 手套", typeof(SkinnedMeshRenderer));
        sleeveObject.transform.SetParent(actor.Root, false);
        var sleeves = sleeveObject.GetComponent<SkinnedMeshRenderer>();
        sleeves.sharedMesh = gloves;
        sleeves.sharedMaterial = suitArtMaterial;
        sleeves.bones = actor.Joints;
        sleeves.rootBone = actor.Root;
        sleeves.localBounds = new Bounds(new Vector3(0, 1.20f, 0), new Vector3(2f, 1.5f, 2f));
        sleeves.shadowCastingMode = ShadowCastingMode.Off;
        sleeves.enabled = false;
        state.FirstPersonArms = sleeves;
        state.FirstPersonSleeves = new[]
        {
            AddSleeve(actor.Joints[5], -restDirections[5] * .08f, restDirections[5] * 1.15f, .094f, sleeve, sleeveMaterial),
            AddSleeve(actor.Joints[6], -restDirections[6] * .08f, restDirections[6] * 1.15f, .094f, sleeve, sleeveMaterial),
            AddSleeve(actor.Joints[7], -LeftGrip * .13f, new Vector3(-.081f, -.247f, .062f), .082f, sleeve, sleeveMaterial),
            AddSleeve(actor.Joints[8], -RightGrip * .13f, new Vector3(.081f, -.247f, .062f), .082f, sleeve, sleeveMaterial)
        };
    }

    private void BeginGearMove(Actor actor, GearMove move)
    {
        var state = actor.Gear;
        state.Number = unchecked((byte)(state.Number + 1));
        StartGearMove(actor, move);
    }

    private void StartGearMove(Actor actor, GearMove move)
    {
        ResetEquipment(actor);
        var state = actor.Gear;
        state.Move = move;
        state.Started = Time.unscaledTime;
        state.Played = false;
    }

    private void ResetEquipment(Actor actor)
    {
        var state = actor.Gear;
        state.Move = GearMove.None;
        state.Device.gameObject.SetActive(false);
        state.Arc.enabled = state.Flash.enabled = state.FirstPersonArms.enabled = false;
        foreach (var sleeve in state.FirstPersonSleeves) sleeve.enabled = false;
        if (actor != control) return;
        state.ReaderFlashUntil = 0;
        readerPulse.enabled = false;
        accessBadge.gameObject.SetActive(false);
    }

    private void UpdateEquipment(Actor actor)
    {
        var state = actor.Gear;
        float age = Time.unscaledTime - state.Started;
        if (actor == control) readerPulse.enabled = Time.unscaledTime < state.ReaderFlashUntil;
        if (actor.MotionBlend == 0 || state.Move != GearMove.None) ApplyCrewPose(actor);
        if (state.Move == GearMove.None) return;
        bool firing = state.Move == GearMove.Fire;
        if (NeedsLobby || age >= (firing ? FireTime : ScanTime))
        {
            if (firing && !state.Played && !NeedsLobby && !Guest) FinishRepel(actor);
            ResetEquipment(actor);
            return;
        }

        bool ownView = actor == Selected && !MonitorView;
        state.FirstPersonArms.enabled = ownView;
        foreach (var sleeve in state.FirstPersonSleeves) sleeve.enabled = ownView;
        if (firing) PoseStunDevice(actor, age);
        else PoseAccessBadge(actor, age);
    }

    private void PoseStunDevice(Actor actor, float age)
    {
        var state = actor.Gear;
        var target = World(cargoHunter.Position + cargoHunter.Facing * .36f, 1.02f);
        Vector3 toward = target - (actor.Root.position + Vector3.up * 1.39f);
        Quaternion bearing = toward.sqrMagnitude > .001f
            ? Quaternion.LookRotation(toward, Vector3.up) : actor.Root.rotation;
        float draw = Mathf.SmoothStep(0, 1, age / DrawTime) *
            (1 - Mathf.SmoothStep(0, 1, (age - DrawTime - ArcTime) / (FireTime - DrawTime - ArcTime)));
        float sample = Mathf.Clamp01((age - DrawTime) / .37f);
        PoseGearArm(actor, 5, 7, shootPose, 0, sample, bearing, draw);
        PoseGearArm(actor, 6, 8, shootPose, 2, sample, bearing, draw);
        Vector3 grip = actor.Joints[8].TransformPoint(RightGrip);
        Vector3 aim = target - grip - Vector3.up * .08f;
        Quaternion ready = actor.Root.rotation * Quaternion.Euler(55, 0, 0);
        Quaternion aimed = aim.sqrMagnitude > .001f ? Quaternion.LookRotation(aim, Vector3.up) : bearing;
        float kick = Vector3.Angle(SampleGear(shootPose, 2, 0), SampleGear(shootPose, 2, sample)) * .52f;
        state.Device.SetPositionAndRotation(grip, Quaternion.Slerp(ready, aimed * Quaternion.Euler(-kick, 0, 0), draw));
        state.Device.gameObject.SetActive(true);

        float pulse = (age - DrawTime) / ArcTime;
        if (!state.Played && pulse >= 0)
        {
            state.Played = true;
            actor.Speaker.PlayOneShot(stunZap, .70f);
            if (!Guest) FinishRepel(actor);
        }
        bool discharging = pulse >= 0 && pulse < 1;
        state.Flash.enabled = discharging;
        Vector3 muzzle = state.Device.TransformPoint(new Vector3(0, .084f, .19f));
        state.Flash.transform.position = muzzle;
        state.Flash.intensity = Mathf.Lerp(2.7f, 0, Mathf.Clamp01(pulse));
        state.Arc.enabled = discharging && ClearRay(actor.Position, cargoHunter.Position);
        if (state.Arc.enabled) DrawDischarge(state, muzzle, target, pulse);
    }

    private void DrawDischarge(GearPresentation state, Vector3 start, Vector3 end, float pulse)
    {
        Vector3 axis = end - start;
        if (axis.sqrMagnitude < .0025f) { state.Arc.enabled = false; return; }
        Vector3 center = (start + end) * .5f;
        Vector3 right = axis.normalized;
        Vector3 up = Vector3.Cross(camera3D.transform.position - center, right);
        if (up.sqrMagnitude < .001f) up = Vector3.ProjectOnPlane(Vector3.up, right);
        state.Arc.transform.SetPositionAndRotation(center, Quaternion.LookRotation(Vector3.Cross(right, up), up));
        state.Arc.transform.localScale = new Vector3(axis.magnitude, .43f, 1);
        int frame = Mathf.Min(10, (int)(pulse * 11));
        state.ArcProperties.SetVector(ArcFrame, new Vector4(.25f, .25f, .25f * (frame % 4), .75f - .25f * (frame / 4)));
        state.ArcProperties.SetColor(ArcTint, Color.Lerp(Color.white, Color.black, Mathf.SmoothStep(0, 1, pulse * 1.18f - .18f)));
        state.Arc.SetPropertyBlock(state.ArcProperties);
    }

    private void PoseAccessBadge(Actor actor, float age)
    {
        var state = actor.Gear;
        float time = age / ScanTime;
        Quaternion heading = Quaternion.Euler(0, actor.Yaw, 0);
        PoseGearArm(actor, 5, 7, scanPose, 0, time, heading, Mathf.Sin(time * Mathf.PI));

        float touch = Mathf.SmoothStep(0, 1, (age - .13f) / .23f) *
            (1 - Mathf.SmoothStep(0, 1, (age - .49f) / .25f));
        Vector3 face = cardReader.TransformPoint(new Vector3(Mathf.Lerp(-.036f, .036f, Mathf.InverseLerp(.32f, .49f, age)), -.018f, .044f));
        Vector3 pinch = cardReader.right * .028f;
        Vector3 held = actor.Joints[7].TransformPoint(LeftGrip);
        if (touch > 0) ReachWithBadge(actor, Vector3.Lerp(held, face + pinch, touch));
        Vector3 hand = actor.Joints[7].TransformPoint(LeftGrip);
        Quaternion shown = heading * Quaternion.Euler(-18, 0, -12);
        Quaternion badgeRotation = Quaternion.Slerp(shown, cardReader.rotation, touch);
        accessBadge.SetPositionAndRotation(hand - badgeRotation * (Vector3.right * .028f), badgeRotation);
        accessBadge.gameObject.SetActive(age > .08f && age < .75f);
        if (state.Played || age < ScanContactTime) return;
        state.Played = true;
        state.ReaderFlashUntil = Time.unscaledTime + .31f;
        readerPulse.enabled = true;
        readerPulse.intensity = 1.75f;
        readerSpeaker.PlayOneShot(puzzlePassSound, .37f);
    }

    private void ReachWithBadge(Actor actor, Vector3 target)
    {
        var upper = actor.Joints[5];
        var forearm = actor.Joints[7];
        float upperLength = restDirections[5].magnitude;
        float foreLength = LeftGrip.magnitude;
        Vector3 reach = target - upper.position;
        if (reach.sqrMagnitude < .001f) return;
        Vector3 forward = reach.normalized;
        float distance = Mathf.Clamp(reach.magnitude, .09f, upperLength + foreLength - .003f);
        float along = (distance * distance + upperLength * upperLength - foreLength * foreLength) / (2 * distance);
        Vector3 pole = Vector3.ProjectOnPlane(forearm.position - upper.position, forward);
        if (pole.sqrMagnitude < .0001f) pole = Vector3.ProjectOnPlane(-actor.Root.right - Vector3.up, forward);
        pole.Normalize();
        Vector3 elbow = forward * along + pole * Mathf.Sqrt(Mathf.Max(0, upperLength * upperLength - along * along));
        upper.rotation = Quaternion.FromToRotation(upper.rotation * restDirections[5], elbow) * upper.rotation;
        forearm.rotation = Quaternion.FromToRotation(forearm.rotation * LeftGrip, forward * distance - elbow) * forearm.rotation;
    }

    private void PoseGearArm(Actor actor, int upper, int forearm, Vector3[,] poses, int column, float time, Quaternion heading, float weight)
    {
        Quaternion beforeUpper = actor.Joints[upper].rotation, beforeForearm = actor.Joints[forearm].rotation;
        actor.Joints[upper].rotation = Quaternion.Slerp(beforeUpper,
            heading * Quaternion.FromToRotation(restDirections[upper], SampleGear(poses, column, time)), weight);
        actor.Joints[forearm].rotation = Quaternion.Slerp(beforeForearm,
            heading * Quaternion.FromToRotation(restDirections[forearm], SampleGear(poses, column + 1, time)), weight);
    }

    private static Vector3 SampleGear(Vector3[,] poses, int column, float time)
    {
        int last = poses.GetLength(0) - 1;
        float position = Mathf.Clamp01(time) * last;
        int first = Mathf.Min((int)position, last - 1);
        return Vector3.Lerp(poses[first, column], poses[first + 1, column], position - first);
    }
}
