using System;
using System.IO;
using System.Text;
using UnityEngine;

public sealed partial class EchoPrototype
{
    private const float ClawRelease = .24f;
    private const float ClawFollowThrough = .51f;
    private const string HunterModel = "FacelessHunter";
    private HunterRig hunterRig;

    private readonly struct HunterPose
    {
        public readonly Vector3 Position;
        public readonly Quaternion Rotation;

        public HunterPose(Vector3 position, Quaternion rotation)
        {
            Position = position;
            Rotation = rotation;
        }

        public static HunterPose Read(BinaryReader reader) => new HunterPose(
            new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()),
            new Quaternion(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()));

        public static HunterPose Mix(HunterPose a, HunterPose b, float blend) =>
            new HunterPose(Vector3.Lerp(a.Position, b.Position, blend), Quaternion.Slerp(a.Rotation, b.Rotation, blend));
    }

    private sealed class HunterClip
    {
        public readonly HunterPose[,] Frames;
        public readonly float StrideLength;

        public HunterClip(BinaryReader reader, int bones)
        {
            int frames = reader.ReadInt32();
            StrideLength = reader.ReadSingle();
            if (frames < 2 || frames > 600) throw new InvalidDataException("Invalid hunter pose count.");
            Frames = new HunterPose[frames, bones];
            for (int frame = 0; frame < frames; frame++)
                for (int bone = 0; bone < bones; bone++)
                    Frames[frame, bone] = HunterPose.Read(reader);
        }

        public (int from, int to, float t) Locate(float time, bool loop)
        {
            int count = Frames.GetLength(0);
            float sample = loop ? Mathf.Repeat(time, 1) * count : Mathf.Clamp01(time) * (count - 1);
            int from = Mathf.Min(Mathf.FloorToInt(sample), count - 1);
            int to = loop ? (from + 1) % count : Mathf.Min(from + 1, count - 1);
            return (from, to, sample - from);
        }

        public HunterPose Sample(int bone, (int from, int to, float t) frame) =>
            HunterPose.Mix(Frames[frame.from, bone], Frames[frame.to, bone], frame.t);
    }

    private sealed class HunterRig
    {
        public readonly string[] Names;
        public readonly int[] Parents;
        public readonly bool[] AttackLayer;
        public readonly HunterPose[] Rest;
        public readonly HunterClip Walk, Chase, Attack, Stagger;
        public readonly int Head, Chest;

        public HunterRig(TextAsset data, Mesh mesh)
        {
            using var reader = new BinaryReader(new MemoryStream(data.bytes));
            if (reader.ReadUInt32() != 0x544e4846 || reader.ReadInt32() != 1)
                throw new InvalidDataException("Invalid faceless hunter rig.");
            int count = reader.ReadInt32(), vertices = reader.ReadInt32();
            if (count < 1 || count > 255 || vertices != mesh.vertexCount)
                throw new InvalidDataException("The hunter weights do not match the model.");
            Names = new string[count];
            Parents = new int[count];
            AttackLayer = new bool[count];
            Rest = new HunterPose[count];
            var world = new Matrix4x4[count];
            var bind = new Matrix4x4[count];
            for (int i = 0; i < count; i++)
            {
                int parent = Parents[i] = reader.ReadInt32();
                if (parent < -1 || parent >= i) throw new InvalidDataException("Invalid hunter bone parent.");
                Names[i] = Encoding.ASCII.GetString(reader.ReadBytes(reader.ReadByte()));
                AttackLayer[i] = Names[i] == "Spine" || parent >= 0 && AttackLayer[parent];
                Rest[i] = HunterPose.Read(reader);
                var local = Matrix4x4.TRS(Rest[i].Position, Rest[i].Rotation, Vector3.one);
                world[i] = parent < 0 ? local : world[parent] * local;
                bind[i] = world[i].inverse;
            }
            Head = Array.IndexOf(Names, "Head");
            Chest = Array.IndexOf(Names, "Chest");
            if (Head < 0 || Chest < 0) throw new InvalidDataException("Missing hunter pose bones.");
            var weights = new BoneWeight[vertices];
            for (int i = 0; i < vertices; i++)
            {
                int a = reader.ReadByte(), b = reader.ReadByte(), c = reader.ReadByte(), d = reader.ReadByte();
                int wa = reader.ReadByte(), wb = reader.ReadByte(), wc = reader.ReadByte(), wd = reader.ReadByte();
                if (a >= count || b >= count || c >= count || d >= count || wa + wb + wc + wd != 255)
                    throw new InvalidDataException("Invalid hunter vertex weights.");
                weights[i] = new BoneWeight
                {
                    boneIndex0 = a, boneIndex1 = b, boneIndex2 = c, boneIndex3 = d,
                    weight0 = wa / 255f, weight1 = wb / 255f, weight2 = wc / 255f, weight3 = wd / 255f
                };
            }
            mesh.boneWeights = weights;
            mesh.bindposes = bind;
            Walk = new HunterClip(reader, count);
            Chase = new HunterClip(reader, count);
            Attack = new HunterClip(reader, count);
            Stagger = new HunterClip(reader, count);
            if (Walk.StrideLength <= 0 || Chase.StrideLength <= 0 || reader.BaseStream.Position != reader.BaseStream.Length)
                throw new InvalidDataException("Invalid hunter motion data.");
        }
    }

    private Hunter MakeHunter(string label)
    {
        var root = new GameObject(label).transform;
        HunterVisual faceless = MakeFacelessHunter(root);
        HunterVisual quadruped = MakeQuadrupedHunter(root);
        quadruped.Skin.gameObject.SetActive(false);
        return new Hunter { Root = root, Faceless = faceless, Quadruped = quadruped };
    }

    private HunterVisual MakeFacelessHunter(Transform root)
    {
        var skin = new GameObject("无面实验体", typeof(SkinnedMeshRenderer)).GetComponent<SkinnedMeshRenderer>();
        skin.transform.SetParent(root, false);
        var bones = new Transform[hunterRig.Names.Length];
        for (int i = 0; i < bones.Length; i++)
        {
            int parent = hunterRig.Parents[i];
            bones[i] = new GameObject(hunterRig.Names[i]).transform;
            bones[i].SetParent(parent < 0 ? skin.transform : bones[parent], false);
            HunterPose rest = hunterRig.Rest[i];
            bones[i].SetLocalPositionAndRotation(rest.Position, rest.Rotation);
        }
        skin.sharedMesh = artwork[HunterModel];
        skin.sharedMaterial = hunterArtMaterial;
        skin.bones = bones;
        skin.rootBone = skin.transform;
        skin.quality = SkinQuality.Bone4;
        skin.localBounds = new Bounds(new Vector3(0, 1.31f, .14f), new Vector3(3.7f, 2.95f, 3.8f));
        return new HunterVisual { Skin = skin, Bones = bones, Head = bones[hunterRig.Head] };
    }

    private void UpdateHunterModel(Hunter hunter, bool active, float dt)
    {
        hunter.Root.gameObject.SetActive(active);
        if (!active) return;
        hunter.Root.position = World(hunter.Position);
        if (!Playing) return;

        if (hunter.Form == HunterForm.Quadruped) PoseQuadrupedHunter(hunter, dt);
        else PoseFacelessHunter(hunter, dt);
    }

    private void PoseFacelessHunter(Hunter hunter, float dt)
    {
        float run = Blend(2.45f, 4.3f, hunter.Speed);
        float stride = Mathf.Lerp(hunterRig.Walk.StrideLength, hunterRig.Chase.StrideLength, run);
        hunter.Motion = Mathf.MoveTowards(hunter.Motion, Mathf.Clamp01(hunter.Speed / 1.35f), dt * 9);
        float gaitAdvance = hunter.Speed * dt / stride * (hunter.BackingUp ? -1 : 1);
        PlayHunterFootstep(hunter, hunter.Gait, gaitAdvance, run);
        hunter.Gait = Mathf.Repeat(hunter.Gait + gaitAdvance, 1);
        float age = hunter.AttackAge;
        float attack = Blend(0, .095f, age) * (1 - Blend(.68f, AttackDuration, age));
        float pulse = CameraPulseStunRemaining;
        float collapse = Blend(0, .28f, PulseStun - pulse) * Blend(0, .34f, pulse);
        float stagger = Mathf.Max(collapse, .36f * Blend(0, .35f, hunter.Stun));
        float move = hunter.Motion * (1 - Blend(0, .25f, hunter.Stun));
        var walkFrame = hunterRig.Walk.Locate(hunter.Gait, true);
        var chaseFrame = hunterRig.Chase.Locate(hunter.Gait, true);
        var attackFrame = hunterRig.Attack.Locate(age / AttackDuration, false);
        var staggerFrame = hunterRig.Stagger.Locate(stagger, false);
        float breath = Mathf.Sin(clock * 3.4f) * 1.4f * (1 - move) * (1 - Mathf.Max(attack, stagger));

        for (int i = 0; i < hunter.Bones.Length; i++)
        {
            HunterPose rest = hunterRig.Rest[i];
            HunterPose pose = rest;
            if (move > 0)
            {
                HunterPose gait = hunterRig.Walk.Sample(i, walkFrame);
                if (run > 0) gait = HunterPose.Mix(gait, hunterRig.Chase.Sample(i, chaseFrame), run);
                pose = HunterPose.Mix(rest, gait, move);
            }
            // Keep the locomotion pose from the pelvis down, even at full attack weight.
            if (attack > 0 && hunterRig.AttackLayer[i]) pose = HunterPose.Mix(pose, hunterRig.Attack.Sample(i, attackFrame), attack);
            if (stagger > 0) pose = HunterPose.Mix(pose, hunterRig.Stagger.Sample(i, staggerFrame), Blend(0, .24f, stagger));

            Quaternion rotation = i == hunterRig.Chest ? pose.Rotation * Quaternion.Euler(breath, 0, 0) : pose.Rotation;
            hunter.Bones[i].SetLocalPositionAndRotation(pose.Position, rotation);
        }
    }
}

