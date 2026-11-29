using System.IO;
using UnityEngine;

public sealed partial class EchoPrototype
{
    private const int PulseMonitor = 2, PulseEnergy = 2;
    private const float PulseCooldown = 6f, PulseStun = 3.5f, PulseFlashTime = .36f, PulseAimHeight = .72f;
    private const float PulseHitRadius = .44f, PulseHitFront = .55f, PulseHitRear = .31f, PulseReportTime = 1.4f;
    private const float QuadrupedPulseRadius = .82f, QuadrupedPulseFront = 1.8f, QuadrupedPulseRear = 1.05f;
    private const int PulseRingSegments = 40;
    private static readonly Vector2 PulseOrigin = new Vector2(34.6f, 11.84f);
    private static readonly Rect PulseArea = Rect.MinMaxRect(30.4f, 11.3f, 40.7f, 24.7f);
    private bool cameraPulseAiming, cameraPulseHit;
    private float cameraPulseReadyAt, cameraPulseFlashUntil;
    private Vector2 cameraPulseTarget;
    private byte cameraPulseNumber, playedCameraPulse;
    private Transform cameraPulseHead, cameraPulseMuzzle;
    private LineRenderer cameraPulseBeam, cameraPulseShock;
    private AudioSource cameraPulseSpeaker;
    private float CameraPulseRemaining => Mathf.Max(0, cameraPulseReadyAt - (Guest ? roomSnapshotClock : clock));
    private float CameraPulseStunRemaining => cameraPulseHit
        ? Mathf.Clamp(cameraPulseReadyAt - PulseCooldown + PulseStun - clock, 0, cargoHunter.Stun) : 0;

    private void BuildCameraPulse()
    {
        using var reader = new BinaryReader(new MemoryStream(pulseTurretAnchors.bytes));
        if (reader.BaseStream.Length != 28 || reader.ReadUInt32() != 0x54534c50)
            throw new InvalidDataException("Invalid pulse turret attachments.");

        var mount = BuildTurretPart("监控 02 / 壁挂脉冲炮塔", "PulseTurretMount", deckProps);
        mount.SetPositionAndRotation(World(new Vector2(PulseOrigin.x, 11.10f), 2.32f), Quaternion.Euler(0, 180, 0));
        cameraPulseHead = BuildTurretPart("可转向炮塔主体", "PulseTurretHead", mount);
        cameraPulseHead.localPosition = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        cameraPulseMuzzle = new GameObject("枪口发射点").transform;
        cameraPulseMuzzle.SetParent(cameraPulseHead, false);
        cameraPulseMuzzle.localPosition = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        cameraPulseBeam = MakeSignalLine("监控电击脉冲", transform, new Material(overlayShader) { color = DischargeColor }, 5, .085f, false);
        cameraPulseBeam.useWorldSpace = true;
        cameraPulseBeam.enabled = false;
        cameraPulseShock = MakeSignalLine("实验体眩晕电环", transform, cameraPulseBeam.sharedMaterial, PulseRingSegments, .055f, true);
        cameraPulseShock.enabled = false;
        for (int i = 0; i < PulseRingSegments; i++)
        {
            float angle = i * Mathf.PI * 2 / PulseRingSegments;
            cameraPulseShock.SetPosition(i, new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)));
        }
        cameraPulseSpeaker = MakeSoundSource(cameraPulseMuzzle.gameObject, 22);
    }

    private Transform BuildTurretPart(string label, string model, Transform parent)
    {
        var part = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
        part.transform.SetParent(parent, false);
        part.GetComponent<MeshFilter>().sharedMesh = artwork[model];
        part.GetComponent<MeshRenderer>().sharedMaterial = pulseTurretArtMaterial;
        return part.transform;
    }

    private void ResetCameraPulse()
    {
        cameraPulseAiming = false;
        cameraPulseHit = false;
        cameraPulseReadyAt = cameraPulseFlashUntil = 0;
        cameraPulseNumber = playedCameraPulse = 0;
        cameraPulseTarget = PulseOrigin + Vector2.up * 5;
        cameraPulseSpeaker.Stop();
    }

    private void ToggleCameraPulseAim()
    {
        if (step < Step.Cargo) { Tell("完成货舱接线后启用脉冲摄像头。"); return; }
        bool open = !cameraPulseAiming;
        SelectMonitor(PulseMonitor);
        cameraPulseAiming = open;
        FrameCamera();
    }

    private bool CameraPulseHasLine(Vector2 point) => PulseArea.Contains(point)
        && Near(PulseOrigin, point, 13.5f) && CanStand(point, .025f) && ClearRay(PulseOrigin, point);

    private bool TryCameraPulseHit(Vector2 point, out Vector2 impact)
    {
        // Match the projected length of the active creature.
        Vector2 origin = cargoHunter.Position;
        Vector2 facing = cargoHunter.Facing;
        bool quadruped = cargoHunter.Form == HunterForm.Quadruped;
        float rear = quadruped ? QuadrupedPulseRear : PulseHitRear;
        float front = quadruped ? QuadrupedPulseFront : PulseHitFront;
        float along = Mathf.Clamp(Vector2.Dot(point - origin, facing), -rear, front);
        Vector2 body = origin + facing * along;
        impact = point;
        if (!PulseArea.Contains(origin) || !Near(point, body, quadruped ? QuadrupedPulseRadius : PulseHitRadius)) return false;
        impact = CameraPulseHasLine(body) ? body : point;
        return true;
    }

    private void FireCameraPulse(Vector2 point)
    {
        if (!Tactical || step < Step.Cargo) return;
        if (Guest)
        {
            RouteGuest(ControlAction.CameraPulse, Mathf.RoundToInt(point.x * 5), Mathf.RoundToInt(point.y * 5));
            return;
        }
        if (CameraPulseRemaining > 0) { Tell("脉冲摄像头正在冷却。"); return; }
        if (energy < PulseEnergy) { Tell($"脉冲需要 {PulseEnergy} 格蓄电。按 5 手摇发电。"); return; }
        if (!CameraPulseHasLine(point)) { Tell("目标超出射界或被货舱设施遮挡。"); return; }

        energy -= PulseEnergy;
        cameraPulseReadyAt = clock + PulseCooldown;
        cameraPulseFlashUntil = clock + PulseFlashTime;
        cameraPulseNumber = unchecked((byte)(cameraPulseNumber + 1));
        cameraPulseHit = TryCameraPulseHit(point, out Vector2 impact);
        cameraPulseTarget = cameraPulseHit ? impact : point;
        if (cameraPulseHit) StunHunter(cargoHunter, Mathf.Max(cargoHunter.Stun, PulseStun));
        Tell(cameraPulseHit ? $"炮塔命中，实验体眩晕 {PulseStun:0.0} 秒。" : "炮塔脉冲已发射，未命中实验体。");
    }

    private void UpdateCameraPulse()
    {
        Vector3 target = World(cameraPulseTarget, PulseAimHeight);
        Vector3 direction = target - cameraPulseHead.position;
        Quaternion heading = Quaternion.LookRotation(direction);
        Vector3 muzzleOffset = cameraPulseMuzzle.localPosition;
        muzzleOffset.z = 0;
        cameraPulseHead.rotation = Quaternion.LookRotation(direction - heading * muzzleOffset);
        Vector3 origin = cameraPulseMuzzle.position;
        bool flashing = clock < cameraPulseFlashUntil;
        cameraPulseBeam.enabled = flashing;
        if (flashing)
        {
            cameraPulseBeam.SetPosition(0, origin);
            Vector3 side = Vector3.Cross(Vector3.up, direction).normalized;
            for (int i = 1; i < 4; i++)
                cameraPulseBeam.SetPosition(i, Vector3.Lerp(origin, target, i * .25f)
                    + side * (.14f * Mathf.Sin(clock * 73 + i * 3.4f)) + Vector3.up * .05f);
            cameraPulseBeam.SetPosition(4, target);
            cameraPulseBeam.widthMultiplier = Mathf.Lerp(.045f, .105f, (cameraPulseFlashUntil - clock) / PulseFlashTime);
        }
        cameraPulseShock.enabled = CameraPulseStunRemaining > 0;
        if (cameraPulseShock.enabled)
        {
            Vector2 facing = cargoHunter.Facing;
            cameraPulseShock.transform.SetPositionAndRotation(World(cargoHunter.Position + facing * .38f, .13f),
                Quaternion.LookRotation(World(facing)));
            float ripple = Mathf.Sin(clock * 25) * .08f;
            Vector3 footprint = cargoHunter.Form == HunterForm.Quadruped ? new Vector3(1.12f, 1, 2.17f) : new Vector3(.79f, 1, 1.04f);
            cameraPulseShock.transform.localScale = footprint + new Vector3(ripple, 0, ripple);
            cameraPulseShock.widthMultiplier = flashing ? .12f : .055f;
        }
        if (cameraPulseNumber == playedCameraPulse) return;
        playedCameraPulse = cameraPulseNumber;
        if (flashing) cameraPulseSpeaker.PlayOneShot(stunZap, .75f);
    }

    private bool TryCameraPulseAim(Vector2 cursor, float width, float height, out Vector2 point)
    {
        point = default;
        Rect frame = MonitorFrame(width, height);
        if (!frame.Contains(cursor)) return false;
        Ray ray = camera3D.ViewportPointToRay(new Vector3((cursor.x - frame.x) / frame.width, (frame.yMax - cursor.y) / frame.height));
        if (!new Plane(Vector3.up, new Vector3(0, PulseAimHeight, 0)).Raycast(ray, out float distance)) return false;
        Vector3 world = ray.GetPoint(distance);
        // Match the host's aiming resolution so the reticle and the actual shot agree.
        point = new Vector2(Mathf.Round(world.x * 5) / 5, Mathf.Round(-world.z * 5) / 5);
        return true;
    }

    private void DrawCameraPulseImpact(Rect view, Rect targetBounds)
    {
        float stun = CameraPulseStunRemaining;
        if (stun <= 0) return;

        float flash = Mathf.Clamp01((cameraPulseFlashUntil - clock) / PulseFlashTime);
        if (flash > 0)
        {
            Vector2 impact = MonitorScreenPoint(World(cameraPulseTarget, PulseAimHeight), view);
            float radius = Mathf.Lerp(31, 9, flash);
            var ring = new Rect(impact.x - radius, impact.y - radius, radius * 2, radius * 2);
            Color glow = Color.Lerp(DischargeColor, Color.white, flash);
            glow.a = flash;
            GUI.DrawTexture(ring, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, glow, 2.5f, radius);
        }

        const float gap = 6, tagHeight = 26;
        float tagWidth = Mathf.Min(132, view.width - gap * 2);
        if (tagWidth < 90) return;
        float y = targetBounds.yMin - tagHeight - gap;
        if (y < gap) y = targetBounds.yMax + gap;
        var tag = new Rect(Mathf.Clamp(targetBounds.center.x - tagWidth * .5f, gap, view.width - tagWidth - gap),
            Mathf.Clamp(y, gap, view.height - tagHeight - gap), tagWidth, tagHeight);
        InsetPanel(tag, cyan);
        Label(tag, $"眩晕 {stun:0.0} 秒", 14, white, true, TextAnchor.MiddleCenter);
    }

    private void DrawCameraPulseAim(float width, float height)
    {
        float remaining = CameraPulseRemaining;
        bool ready = remaining <= 0 && energy >= PulseEnergy;
        bool missed = !cameraPulseHit && cameraPulseReadyAt > 0 && clock < cameraPulseReadyAt - PulseCooldown + PulseReportTime;
        var input = Event.current;
        Vector2 cursor = input.mousePosition;
        bool aimingAtRoom = TryCameraPulseAim(cursor, width, height, out Vector2 point);
        bool canFire = aimingAtRoom && CameraPulseHasLine(point);
        Rect frame = MonitorFrame(width, height);
        float statusWidth = Mathf.Min(368, width - MonitorWorkspaceLeft(width, height) - MonitorRightGutter);
        var status = new Rect(frame.center.x - statusWidth * .5f, frame.yMax + 10, statusWidth, 34);
        float stun = CameraPulseStunRemaining;
        string caption = stun > 0 ? $"命中 · 炮塔冷却 {Mathf.CeilToInt(remaining)} 秒" : missed ? "未命中 · 炮塔冷却中"
            : remaining > 0 ? $"炮塔冷却 {Mathf.CeilToInt(remaining)} 秒 · 3 退出瞄准"
            : energy < PulseEnergy ? "蓄电不足 · 5 手摇发电 · 3 退出"
            : aimingAtRoom && !canFire ? "射界外或有遮挡 · 3 退出瞄准" : $"左键发射 · {PulseEnergy} 格蓄电 · 3 退出瞄准";
        Panel(status, ready || stun > 0 ? cyan : amber);
        Label(status, caption, 14, ready || stun > 0 ? white : amber, true, TextAnchor.MiddleCenter);
        if (!aimingAtRoom) return;
        Color accent = canFire ? ready ? cyan : amber : red;
        Fill(new Rect(cursor.x - 13, cursor.y - 1, 26, 2), accent);
        Fill(new Rect(cursor.x - 1, cursor.y - 13, 2, 26), accent);
        if (input.type == EventType.MouseDown && input.button == 0)
        {
            if (canFire) FireCameraPulse(point);
            else Tell("射界外或有遮挡，炮塔未发射。");
            input.Use();
        }
    }
}
