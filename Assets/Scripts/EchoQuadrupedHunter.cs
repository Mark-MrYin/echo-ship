using UnityEngine;

public sealed partial class EchoPrototype
{
    private const string QuadrupedModel = "Hunter";
    private static readonly Vector3[] QuadrupedBind = {
        new Vector3(0, .58f, -.28f), new Vector3(0, .65f, .12f), new Vector3(0, .633f, .39f),
        new Vector3(-.24f, .625f, .155f), new Vector3(-.312f, .363f, .235f), new Vector3(-.326f, .060f, .408f),
        new Vector3( .24f, .625f, .155f), new Vector3( .312f, .363f, .235f), new Vector3( .326f, .060f, .408f),
        new Vector3(-.218f, .535f, -.554f), new Vector3(-.286f, .257f, -.704f), new Vector3(-.325f, .059f, -.634f),
        new Vector3( .218f, .535f, -.554f), new Vector3( .286f, .257f, -.704f), new Vector3( .325f, .059f, -.634f)
    };
    private static readonly int[] QuadrupedParents = { -1, 0, 1, 1, 3, 4, 1, 6, 7, 0, 9, 10, 0, 12, 13 };
    private static readonly string[] QuadrupedBoneNames = { "骨盆", "胸腔", "头颈",
        "左前肩", "左前腕", "左前爪", "右前肩", "右前腕", "右前爪",
        "左后胯", "左后跗", "左后爪", "右后胯", "右后跗", "右后爪" };
    private static readonly float[] QuadrupedWalk = { 0, .5f, .74f, .24f };
    private static readonly float[] QuadrupedRun = { 0, .5f, .5f, 0 };

    private static void BindQuadrupedVertices(Mesh mesh)
    {
        Vector3[] vertices = mesh.vertices;
        var weights = new BoneWeight[vertices.Length];
        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 point = vertices[i];
            bool front = point.z > -.13f;
            int leg = (front ? 3 : 9) + (point.x < 0 ? 0 : 3);
            float limb = Blend(.16f, .27f, Mathf.Abs(point.x)) * (1 - Blend(front ? .49f : .42f, front ? .70f : .61f, point.y));
            float lower = 1 - Blend(QuadrupedBind[leg + 1].y - .09f, QuadrupedBind[leg + 1].y + .08f, point.y);
            float paw = 1 - Blend(.075f, .172f, point.y);
            float head = Blend(.36f, .55f, point.z) * Blend(.37f, .48f, point.y);
            if (head > .001f)
                weights[i] = OrderedWeights(2, head, 1, (1 - head) * (1 - limb), leg, (1 - head) * limb);
            else if (limb < .001f)
            {
                float chest = Blend(-.36f, .02f, point.z);
                weights[i] = OrderedWeights(0, 1 - chest, 1, chest, 0, 0);
            }
            else
                weights[i] = OrderedWeights(front ? 1 : 0, 1 - limb, leg, limb * (1 - lower),
                    leg + 1, limb * lower * (1 - paw), leg + 2, limb * lower * paw);
        }
        var bind = new Matrix4x4[QuadrupedBind.Length];
        for (int i = 0; i < bind.Length; i++) bind[i] = Matrix4x4.Translate(-QuadrupedBind[i]);
        mesh.boneWeights = weights;
        mesh.bindposes = bind;
    }

    private HunterVisual MakeQuadrupedHunter(Transform parent)
    {
        Mesh mesh = artwork[QuadrupedModel];
        BindQuadrupedVertices(mesh);
        var skin = new GameObject("四足实验体", typeof(SkinnedMeshRenderer)).GetComponent<SkinnedMeshRenderer>();
        Transform root = skin.transform;
        root.SetParent(parent, false);
        root.localScale = new Vector3(1.42f, 1.92f, 1.60f);
        var bones = new Transform[QuadrupedBind.Length];
        for (int i = 0; i < bones.Length; i++)
        {
            int parentIndex = QuadrupedParents[i];
            bones[i] = new GameObject(QuadrupedBoneNames[i]).transform;
            bones[i].SetParent(parentIndex < 0 ? root : bones[parentIndex], false);
            bones[i].localPosition = QuadrupedBind[i] - (parentIndex < 0 ? Vector3.zero : QuadrupedBind[parentIndex]);
        }
        skin.sharedMesh = mesh;
        skin.sharedMaterial = quadrupedArtMaterial;
        skin.bones = bones;
        skin.rootBone = root;
        skin.quality = SkinQuality.Bone4;
        skin.localBounds = new Bounds(new Vector3(0, .55f, .12f), new Vector3(2, 1.8f, 2.9f));
        return new HunterVisual { Skin = skin, Bones = bones, Head = bones[2] };
    }

    private void PoseQuadrupedHunter(Hunter hunter, float dt)
    {
        float run = Blend(2f, 3.9f, hunter.Speed);
        float frequency = Mathf.Lerp(1.62f, 3.05f, run);
        hunter.Motion = Mathf.MoveTowards(hunter.Motion, Mathf.Clamp01(hunter.Speed / 1.55f), dt * 9);
        float gaitAdvance = dt * frequency * hunter.Motion * (hunter.BackingUp ? -1 : 1);
        PlayHunterFootstep(hunter, hunter.Gait, gaitAdvance, run);
        hunter.Gait = Mathf.Repeat(hunter.Gait + gaitAdvance, 1);
        float cycle = hunter.Gait * Mathf.PI * 2;
        float age = hunter.AttackAge;
        float recover = 1 - Blend(ClawFollowThrough, AttackDuration, age);
        float attack = Blend(0, .10f, age) * recover;
        float windup = Blend(0, ClawRelease, age) * (1 - Blend(ClawRelease, AttackContact, age));
        float swing = Blend(ClawRelease, AttackContact, age);
        float follow = Blend(AttackContact, ClawFollowThrough, age);
        float lunge = LimitHunterLunge(hunter, swing * (1 - .68f * follow) * recover);
        float twist = 26 * swing * recover - 17 * windup;
        float recoil = Blend(0, .35f, hunter.Stun);
        float pulse = CameraPulseStunRemaining;
        float collapse = Blend(0, .24f, PulseStun - pulse) * Blend(0, .28f, pulse);
        float twitch = Mathf.Sin(clock * 42) * collapse * 3;
        float move = hunter.Motion * (1 - recoil);
        float breath = Mathf.Sin(clock * 4.1f) * .013f;
        Transform root = hunter.Visual.Skin.transform;
        Transform[] bones = hunter.Bones;
        bones[0].localPosition = QuadrupedBind[0] + new Vector3(0, breath + Mathf.Cos(cycle * 2) * .023f * move
            - .12f * windup - .065f * lunge - .19f * collapse, .16f * lunge - .10f * windup - .045f * recoil);
        bones[0].localRotation = Quaternion.Euler(Mathf.Sin(cycle * 2) * move * 3 - 5 * windup + 4 * lunge,
            twist * .23f, Mathf.Sin(cycle) * move * 4 + twitch - 6 * windup + 4 * lunge);
        bones[1].localRotation = Quaternion.Euler(9 * windup + 5 * lunge - 9 * recoil + 24 * collapse,
            Mathf.Cos(cycle) * move * 4 + twist * .77f, twitch - 9 * windup + 10 * swing * recover);
        bones[2].localRotation = Quaternion.Euler(-14 * windup - 11 * lunge - 13 * recoil,
            Mathf.Sin(clock * 2.2f) * 6 * (1 - move) * (1 - attack) - twist * .8f, 0);

        float stance = Mathf.Lerp(.66f, .51f, run);
        float stride = Mathf.Min(.50f, hunter.Speed * stance / (frequency * root.localScale.z));
        for (int leg = 0; leg < 4; leg++)
        {
            int upper = 3 + leg * 3;
            float phase = Mathf.Repeat(hunter.Gait + Mathf.Lerp(QuadrupedWalk[leg], QuadrupedRun[leg], run), 1);
            float stepSwing = Mathf.InverseLerp(stance, 1, phase);
            float travel = phase < stance ? .5f - phase / stance : Mathf.SmoothStep(-.5f, .5f, stepSwing);
            float lift = Mathf.Sin(stepSwing * Mathf.PI) * Mathf.Lerp(.105f, .185f, run) * move;
            Vector3 walk = new Vector3(0, lift, travel * stride * move);
            float pitch = -lift * 110;
            if (leg == 0 && attack > 0)
            {
                // Only the striking paw leaves its gait; the other three continue to support motion.
                walk *= 1 - attack;
                walk += new Vector3(-.13f * windup + (.37f + .10f * follow) * swing * recover,
                    .39f * windup + (.38f - .23f * follow) * swing * recover, -.17f * windup + .42f * lunge);
                pitch = pitch * (1 - attack) + 26 * windup - 38 * swing * recover;
            }
            PoseQuadrupedLeg(root, bones, upper, QuadrupedBind[upper + 2] + walk, pitch);
        }
    }

    private static void PoseQuadrupedLeg(Transform root, Transform[] bones, int index, Vector3 paw, float pitch)
    {
        Transform upper = bones[index], lower = bones[index + 1], foot = bones[index + 2];
        Vector3 upperRest = lower.localPosition, lowerRest = foot.localPosition;
        Vector3 start = root.InverseTransformPoint(upper.position);
        Vector3 axis = (paw - start).normalized;
        float a = upperRest.magnitude, b = lowerRest.magnitude;
        float reach = Mathf.Clamp(Vector3.Distance(paw, start), Mathf.Abs(a - b) + .001f, a + b - .001f);
        float along = (a * a - b * b + reach * reach) / (2 * reach);
        Vector3 bend = Vector3.ProjectOnPlane(upperRest, axis).normalized;
        Vector3 knee = start + axis * along + bend * Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
        Vector3 end = start + axis * reach;
        upper.localRotation = Quaternion.FromToRotation(upperRest,
            upper.parent.InverseTransformPoint(root.TransformPoint(knee)) - upper.localPosition);
        lower.localRotation = Quaternion.FromToRotation(lowerRest,
            upper.InverseTransformPoint(root.TransformPoint(end)) - lower.localPosition);
        foot.localRotation = Quaternion.Inverse(lower.rotation) * root.rotation * Quaternion.Euler(pitch, 0, 0);
    }
}

