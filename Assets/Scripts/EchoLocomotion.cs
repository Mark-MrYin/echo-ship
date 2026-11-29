using System.IO;
using UnityEngine;

public sealed partial class EchoPrototype
{
    private const float WalkSpeed = 1.55f;
    private const float RunSpeed = 5f;
    private const float SprintRampUp = .30f, SprintRampDown = .38f;
    private const float StartingGaitPhase = .25f;
    private const float CrewIdlePeriod = 4.2f;
    private const float OperatorIdlePhaseOffset = .47f;

    private sealed class CrewClip
    {
        public float Period;
        public float FirstContact, SecondContact;
        public Vector2[] BodyOffsets;
        public Vector3[,] Directions;

        public void Sample(float phase, out int current, out int next, out float fraction)
        {
            // Both clips use the same logical landing phases even though their recorded contacts differ.
            float sourcePhase = phase < .5f
                ? Mathf.Lerp(FirstContact, SecondContact, phase * 2)
                : Mathf.Lerp(SecondContact, FirstContact + 1, phase * 2 - 1);
            float frame = Mathf.Repeat(sourcePhase, 1) * BodyOffsets.Length;
            current = Mathf.Min((int)frame, BodyOffsets.Length - 1);
            next = (current + 1) % BodyOffsets.Length;
            fraction = frame - current;
        }
    }

    private CrewClip walkClip, runClip;
    private Vector3[] restDirections;
    private readonly Quaternion[] idlePose = new Quaternion[12];
    private readonly Quaternion[] walkPose = new Quaternion[12];
    private readonly Quaternion[] runPose = new Quaternion[12];

    private void LoadCrewMotion()
    {
        using var reader = new BinaryReader(new MemoryStream(crewMotionData.bytes));
        if (reader.ReadUInt32() != 0x4e544f4d || reader.ReadInt32() != 1 || reader.ReadInt32() != BindPoints.Length)
            throw new InvalidDataException("Invalid crew locomotion file.");
        walkClip = ReadCrewClip(reader);
        runClip = ReadCrewClip(reader);
        System.Array.Fill(idlePose, Quaternion.identity);
        // Contact frames in the baked clips. The second contact falls after the source loop wraps.
        walkClip.FirstContact = 48f / 58;
        walkClip.SecondContact = 1 + 20f / 58;
        runClip.FirstContact = 29f / 38;
        runClip.SecondContact = 1 + 9f / 38;
        restDirections = new[] {
            Vector3.up,
            BindPoints[3] - BindPoints[1], BindPoints[4] - BindPoints[2],
            BindPoints[9] - BindPoints[3], BindPoints[10] - BindPoints[4],
            BindPoints[7] - BindPoints[5], BindPoints[8] - BindPoints[6],
            new Vector3(-.12f, -.28f, .02f), new Vector3(.12f, -.28f, .02f),
            new Vector3(0, -.102f, .135f), new Vector3(0, -.102f, .135f), Vector3.up
        };
        Debug.Log($"Mixamo locomotion: walk {walkClip.Period:F3}s, run {runClip.Period:F3}s.");
    }

    private static CrewClip ReadCrewClip(BinaryReader reader)
    {
        int count = reader.ReadInt32();
        float length = reader.ReadSingle();
        if (count < 2 || count > 300 || length < .1f) throw new InvalidDataException("Invalid crew clip.");
        var clip = new CrewClip { Period = length, BodyOffsets = new Vector2[count], Directions = new Vector3[count, BindPoints.Length] };
        for (int i = 0; i < count; i++)
        {
            clip.BodyOffsets[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            for (int joint = 0; joint < BindPoints.Length; joint++)
                clip.Directions[i, joint] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        }
        return clip;
    }

    private Vector2 SampleCrewPose(CrewClip clip, float phase, Quaternion[] pose)
    {
        clip.Sample(phase, out int first, out int next, out float weight);
        for (int i = 0; i < pose.Length; i++)
        {
            Vector3 direction = Vector3.Lerp(clip.Directions[first, i], clip.Directions[next, i], weight);
            pose[i] = Quaternion.FromToRotation(restDirections[i], direction);
        }
        return Vector2.Lerp(clip.BodyOffsets[first], clip.BodyOffsets[next], weight);
    }

    private void AdvanceCrewGait(Actor actor, float travelTime, float previousRunBlend, float runBlend)
    {
        float cadence = Mathf.Lerp(.88f / walkClip.Period, .90f / runClip.Period, (previousRunBlend + runBlend) * .5f);
        float advance = travelTime * cadence;
        float previousPhase = actor.MotionPhase;
        float nextPhase = previousPhase + advance;
        float contact = previousPhase < .5f ? .5f : 1f;
        if (nextPhase >= contact)
        {
            float contactBlend = Mathf.Lerp(previousRunBlend, runBlend, (contact - previousPhase) / advance);
            actor.FootstepNumber = unchecked((byte)(actor.FootstepNumber + 1));
            actor.FootstepRunWeight = (byte)Mathf.RoundToInt(contactBlend * byte.MaxValue);
        }
        actor.MotionPhase = Mathf.Repeat(nextPhase, 1);
    }

    private void AnimateCrew(Actor actor, Vector2 input, float dt, float runBlend)
    {
        bool moving = input.sqrMagnitude > .00001f;
        actor.MotionBlend = dt > 0 ? Mathf.MoveTowards(actor.MotionBlend, moving ? 1 : 0, dt * 8) : moving ? 1 : 0;
        // Blend to idle from the last moving pose if the player releases movement.
        if (moving || dt <= 0) actor.RunBlend = runBlend;
        float facing = moving ? Mathf.Atan2(input.x, -input.y) * Mathf.Rad2Deg : actor.Yaw;
        actor.BodyYaw = dt <= 0 ? facing : Mathf.MoveTowardsAngle(actor.BodyYaw, facing, dt * 800);
        if (dt <= 0 || actor.MotionBlend > 0) ApplyCrewPose(actor);
    }

    private void ApplyCrewPose(Actor actor, float? idlePhase = null)
    {
        actor.Root.rotation = Quaternion.Euler(0, actor.BodyYaw, 0);
        float motion = actor.MotionBlend;
        if (motion < 1)
        {
            float phase = idlePhase ?? clock / CrewIdlePeriod + (actor == control ? OperatorIdlePhaseOffset : 0f);
            SampleCrewIdle(Mathf.Repeat(phase, 1f));
        }

        Vector2 offset = Vector2.zero;
        if (motion > 0)
        {
            Vector2 walkOffset = SampleCrewPose(walkClip, actor.MotionPhase, walkPose);
            Vector2 runOffset = SampleCrewPose(runClip, actor.MotionPhase, runPose);
            offset = Vector2.Lerp(walkOffset, runOffset, actor.RunBlend) * motion;
        }
        actor.Joints[0].localPosition = BindPoints[0] + Vector3.right * (offset.x * .86f);
        for (int i = 0; i < actor.Joints.Length; i++)
        {
            Quaternion pose = idlePose[i];
            if (motion > 0)
                pose = Quaternion.Slerp(pose, Quaternion.Slerp(walkPose[i], runPose[i], actor.RunBlend), motion);
            actor.Joints[i].rotation = actor.Root.rotation * pose;
        }
        // Keep the hips in the rest position as the idle torso moves. Fade back to the gait as we step.
        Quaternion inverseTorso = Quaternion.Inverse(actor.Joints[0].localRotation);
        for (int i = 1; i <= 2; i++)
        {
            Vector3 hipOffset = BindPoints[i] - BindPoints[0];
            actor.Joints[i].localPosition = Vector3.Lerp(inverseTorso * hipOffset, hipOffset, motion);
        }
        if (motion == 0) return;
        float lowestSole = Mathf.Min(LowestSole(actor.Joints[9]), LowestSole(actor.Joints[10]));
        float lift = Mathf.Clamp(actor.Root.position.y + offset.y + .008f - lowestSole, -.18f, .19f);
        actor.Joints[0].localPosition += Vector3.up * lift;
    }

    private void SampleCrewIdle(float phase)
    {
        float breath = Mathf.Sin(phase * 4f * Mathf.PI);
        float glanceLeft = Blend(.12f, .31f, phase) * (1f - Blend(.39f, .57f, phase));
        float glanceRight = Blend(.48f, .68f, phase) * (1f - Blend(.75f, .94f, phase));
        float glance = -27f * glanceLeft + 22f * glanceRight;
        idlePose[0] = Quaternion.Euler(1.3f * breath, glance * .22f, glance * .05f);
        idlePose[5] = idlePose[0] * Quaternion.Euler(0, 0, 9) * Quaternion.Euler(-2f + 1.4f * breath, 0, 1.9f * breath);
        idlePose[6] = idlePose[0] * Quaternion.Euler(0, 0, -9) * Quaternion.Euler(-3f + 1.1f * breath, 0, -1.7f * breath);
        idlePose[7] = idlePose[5] * Quaternion.Euler(12f + 2f * breath, 0, 0);
        idlePose[8] = idlePose[6] * Quaternion.Euler(14f + 2f * breath, 0, 0);
        idlePose[11] = idlePose[0] * Quaternion.Euler(-4f * glanceLeft + 2f * glanceRight, glance, -glance * .07f);
    }

    private static float LowestSole(Transform foot) => Mathf.Min(
        foot.TransformPoint(new Vector3(0, -.147f, -.045f)).y,
        foot.TransformPoint(new Vector3(0, -.139f, .166f)).y);
}
