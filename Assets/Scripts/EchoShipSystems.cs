using UnityEngine;

public sealed partial class EchoPrototype
{
    private const float PowerDrainInterval = 18f;
    private const float BroadcastApproachTime = 32f;
    private const float BroadcastPaceTime = 5f;
    private const float BroadcastArrivalRadius = .65f, BroadcastPaceRadius = 1.8f;
    private const float BroadcastPaceSpeed = 2.2f, BroadcastPacePause = .18f;
    private const float BroadcastBlockedTime = 3f, BroadcastProgressDistance = .55f;
    private const int BroadcastCost = 2;
    private static readonly float[] BroadcastPaceStrides = { 1.3f, .75f, .45f };
    private static readonly Color MonitorHunterColor = new Color(1f, .27f, .31f);
    private static readonly Color MonitorCrewColor = new Color(.36f, 1f, .57f);
    private static readonly Color MonitorOutlineShadow = new Color(.01f, .02f, .025f, .9f);

    private readonly (string Name, string Button, Vector3 Lens, Vector3 Aim, Vector2 Mount, Vector2 Speaker)[] feeds =
    {
        ("舰桥控制台", "", Vector3.zero, Vector3.zero, Vector2.zero, Vector2.zero),
        ("货舱前区", "C 前", World(new Vector2(19.78f, 11.62f), 2.59f), World(new Vector2(25.2f, 17.8f), 1.05f), new Vector2(22.5f, 11), new Vector2(22.5f, 12.25f)),
        ("货舱后区", "C 后", World(new Vector2(34.6f, 12.31f), 2.46f), World(new Vector2(35.2f, 18.4f), .88f), new Vector2(37f, 11), new Vector2(37f, 12.25f)),
        ("休息区", "A", World(new Vector2(12.28f, 22.52f), 2.59f), World(new Vector2(8.1f, 16.8f), 1.12f), new Vector2(6.2f, 13), new Vector2(7.7f, 16.5f)),
        ("舰桥", "B", World(new Vector2(12.72f, 8.57f), 2.59f), World(new Vector2(8.9f, 4.65f), 1.18f), new Vector2(7.5f, 2), new Vector2(7.5f, 3.25f)),
        ("动力区", "D", World(new Vector2(47.85f, 7.57f), 2.59f), World(new Vector2(43.1f, 4.9f), 1.18f), new Vector2(44, 2), new Vector2(44, 3.45f)),
        ("后勤区", "E", World(new Vector2(47.95f, 34.56f), 2.59f), World(new Vector2(43.75f, 30.45f), 1.15f), new Vector2(44.5f, 28), new Vector2(44.5f, 29.25f)),
        ("逃生舱", "F", World(new Vector2(11.62f, 33.58f), 2.59f), World(new Vector2(8.0f, 29.35f), 1.03f), new Vector2(6, 27), new Vector2(6, 28.25f)),
        ("实验区", "G", World(new Vector2(55.1f, 22.48f), 2.59f), World(new Vector2(60.65f, 17.7f), 1.03f), new Vector2(64, 13), new Vector2(64, 14.25f))
    };

    private float powerDrainRemaining, broadcastRemaining;
    private int broadcastFeed, audibleBroadcastFeed;
    private bool broadcastArrived, broadcastPaceReversing;
    private Vector2 broadcastPaceTarget, broadcastProgressPosition;
    private float broadcastPacePause, broadcastWithoutProgress;
    private AudioSource roomBroadcastSpeaker;
    private bool BroadcastInterruptedByCombat => !broadcastArrived
        && (cargoHunter.Target != null || cargoHunter.AttackAge < AttackDuration);
    private string BroadcastPhaseLabel => broadcastArrived ? "声源附近徘徊"
        : BroadcastInterruptedByCombat ? "追击玩家" : "赶往声源";

    private Rect MonitoredRoom
    {
        get
        {
            if (monitor > PulseMonitor) return roomBounds[monitor < 5 ? monitor - 3 : monitor - 2];
            Rect cargo = roomBounds[2];
            if (monitor == PulseMonitor) cargo.xMin = CargoDividerX;
            else cargo.xMax = CargoDividerX;
            return cargo;
        }
    }

    private Rect MonitorCoverage
    {
        get
        {
            Rect view = MonitoredRoom;
            const float doorMargin = .85f;
            if (monitor == 1) view.xMax += doorMargin;
            else if (monitor == PulseMonitor) view.xMin -= doorMargin;
            else if (monitor == 3) view.yMin = BridgeHatch.y - doorMargin;
            else if (monitor == 4) view.yMax = BridgeHatch.y + doorMargin;
            return view;
        }
    }

    private float MonitorWorkspaceLeft(float width, float height)
    {
        if (PuzzlePanelVisible) return CoordinationPanelBounds(width, height).xMax + 14;
        if (ModuleRailsVisible) return ModuleRailsBounds(width, height).xMax + 20;
        return BridgeAlarm ? 469 : 405;
    }
    private const float MonitorRightGutter = 405;

    private Rect MonitorFrame(float width, float height)
    {
        const float top = 151, bottom = 78;
        Rect room = MonitorCoverage;
        float left = MonitorWorkspaceLeft(width, height);
        float availableWidth = width - left - MonitorRightGutter;
        float scale = Mathf.Min(availableWidth / room.width, (height - top - bottom) / room.height);
        Vector2 size = room.size * scale;
        return new Rect(left + (availableWidth - size.x) * .5f, (height + top - bottom - size.y) * .5f, size.x, size.y);
    }

    private Vector2 MonitorScreenPoint(Vector3 world, Rect frame)
    {
        Vector3 view = camera3D.WorldToViewportPoint(world);
        return new Vector2(frame.x + view.x * frame.width, frame.yMax - view.y * frame.height);
    }

    private Rect MonitorTargetBounds(Rect frame, Vector2 position, Transform[] joints, float margin)
    {
        Vector2 min = MonitorScreenPoint(World(position), frame), max = min;
        foreach (Transform joint in joints)
        {
            Vector2 point = MonitorScreenPoint(joint.position, frame);
            min = Vector2.Min(min, point);
            max = Vector2.Max(max, point);
        }
        // Joints track the pose without using the skin's larger animation culling bounds.
        float padding = Mathf.Max(5f, margin * frame.height / MonitorCoverage.height);
        return Rect.MinMaxRect(min.x - padding, min.y - padding, max.x + padding, max.y + padding);
    }

    private void DrawMonitorTargets(Rect frame)
    {
        Rect room = MonitorCoverage;
        bool showCrew = room.Contains(field.Position);
        bool showHunter = room.Contains(cargoHunter.Position) && cargoHunter.Root.gameObject.activeInHierarchy;
        if (!showCrew && !showHunter) return;

        GUI.BeginGroup(frame);
        var view = new Rect(Vector2.zero, frame.size);
        if (showCrew)
        {
            Rect bounds = MonitorTargetBounds(view, field.Position, field.Joints, .28f);
            DrawMonitorTargetBox(bounds, MonitorCrewColor);
        }
        if (showHunter)
        {
            float margin = cargoHunter.Form == HunterForm.Quadruped ? .44f : .30f;
            Rect bounds = MonitorTargetBounds(view, cargoHunter.Position, cargoHunter.Bones, margin);
            DrawMonitorTargetBox(bounds, MonitorHunterColor);
            if (monitor == PulseMonitor) DrawCameraPulseImpact(view, bounds);
        }
        GUI.EndGroup();
    }

    private static void DrawMonitorTargetBox(Rect bounds, Color color)
    {
        var shadow = Rect.MinMaxRect(bounds.xMin - 1, bounds.yMin - 1, bounds.xMax + 1, bounds.yMax + 1);
        GUI.DrawTexture(shadow, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, MonitorOutlineShadow, 4, 0);
        GUI.DrawTexture(bounds, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, color, 2, 0);
    }

    private void TickShipPower(float dt)
    {
        powerDrainRemaining -= dt;
        while (energy > 0 && powerDrainRemaining <= 0)
        {
            energy--;
            powerDrainRemaining += PowerDrainInterval;
        }
        if (energy == 0) powerDrainRemaining = PowerDrainInterval;
    }

    private void SelectMonitor(int feed)
    {
        cameraPulseAiming = false;
        monitor = feed;
        FrameCamera();
    }

    private void StartRoomBroadcast(int feed)
    {
        if (RouteGuest(ControlAction.Broadcast, feed)) return;
        if (!Tactical) return;
        if (step < Step.Cargo) { Tell("完成货舱接线后可启动房间广播。"); return; }
        if (feed <= 0 || feed >= feeds.Length) { Tell("先切到目标房间的监控，再按 X 广播。"); return; }
        if (broadcastFeed == feed) { Tell("该房间正在广播。"); return; }
        if (energy < BroadcastCost) { Tell("房间广播需要 2 格蓄电。按 5 手摇发电。"); return; }
        energy -= BroadcastCost;
        broadcastFeed = feed;
        broadcastRemaining = BroadcastApproachTime;
        broadcastArrived = broadcastPaceReversing = false;
        ResetBroadcastProgress();
        faultSearchRemaining = 0;
        incursion = Incursion.Quiet;
        if (BroadcastInterruptedByCombat) Tell($"{feeds[feed].Name}广播已开启。实验体正在追击玩家。", 4);
        else
        {
            ClearHunterPursuit();
            Tell($"{feeds[feed].Name}广播已开启。实验体正在赶往声源。", 4);
        }
    }

    private void ResetBroadcastProgress()
    {
        broadcastProgressPosition = cargoHunter.Position;
        broadcastWithoutProgress = 0;
    }

    private void FinishRoomBroadcast()
    {
        if (!BroadcastInterruptedByCombat) ClearHunterPursuit();
        broadcastFeed = 0;
        broadcastRemaining = 0;
        broadcastArrived = false;
    }

    private void SimulateRoomBroadcast(float dt)
    {
        broadcastRemaining -= dt;
        if (broadcastRemaining <= 0)
        {
            if (!broadcastArrived && !BroadcastInterruptedByCombat) Tell("广播结束，实验体未抵达声源。", 4);
            FinishRoomBroadcast();
            return;
        }

        if (cargoHunter.Stun > 0)
        {
            cargoHunter.Stun = Mathf.Max(0, cargoHunter.Stun - dt);
            ResetBroadcastProgress();
            return;
        }
        if (!broadcastArrived && EngageHunter(cargoHunter, dt, 4.35f, 1.8f, broadcastApproach: true))
        {
            ResetBroadcastProgress();
            return;
        }
        Vector2 destination = feeds[broadcastFeed].Speaker;
        if (!Near(cargoHunter.Position, destination, broadcastArrived ? BroadcastPaceRadius : BroadcastArrivalRadius))
        {
            if (broadcastPaceReversing)
                cargoHunter.BackingUp = broadcastPaceReversing = false;
            DriveHunter(cargoHunter, destination, 3.4f, dt);
            broadcastPaceTarget = cargoHunter.Position;
            if (!broadcastArrived)
            {
                if (!Near(cargoHunter.Position, broadcastProgressPosition, BroadcastProgressDistance))
                {
                    ResetBroadcastProgress();
                }
                else if ((broadcastWithoutProgress += dt) >= BroadcastBlockedTime)
                {
                    Tell("实验体通往声源的路线受阻，广播已结束。", 4);
                    FinishRoomBroadcast();
                }
            }
            return;
        }
        if (!broadcastArrived)
        {
            broadcastArrived = true;
            broadcastRemaining = BroadcastPaceTime;
            broadcastPaceTarget = cargoHunter.Position;
            broadcastPacePause = 0;
            cargoHunter.BackingUp = cargoHunter.Recovering = broadcastPaceReversing = false;
        }
        PaceAtBroadcast(destination, dt);
    }

    private void PaceAtBroadcast(Vector2 speaker, float dt)
    {
        if (broadcastPacePause > 0)
        {
            broadcastPacePause -= dt;
            return;
        }

        Vector2 start = cargoHunter.Position;
        Vector2 offset = broadcastPaceTarget - start;
        if (offset.sqrMagnitude < .0025f)
        {
            broadcastPaceTarget = FindBroadcastPaceTarget(speaker, out broadcastPaceReversing);
            cargoHunter.BackingUp = broadcastPaceReversing;
            broadcastPacePause = BroadcastPacePause;
            return;
        }

        Vector2 direction = broadcastPaceReversing ? -offset.normalized : offset.normalized;
        Vector2 previousFacing = cargoHunter.Facing;
        TurnHunter(cargoHunter, direction, dt);
        if (Vector2.Dot(cargoHunter.Facing, direction) < .95f)
        {
            if (cargoHunter.Facing == previousFacing) broadcastPaceTarget = start;
            return;
        }

        Vector2 step = Vector2.ClampMagnitude(offset, BroadcastPaceSpeed * dt);
        if (!HunterFits(start + step, cargoHunter.Facing))
        {
            broadcastPaceTarget = start;
            return;
        }
        cargoHunter.Position += step;
        cargoHunter.Speed = step.magnitude / dt;
    }

    private Vector2 FindBroadcastPaceTarget(Vector2 speaker, out bool reversing)
    {
        Vector2 start = cargoHunter.Position;
        Vector2 inward = speaker - start;
        Vector2 preferred = inward.sqrMagnitude > .04f ? inward.normalized : cargoHunter.Facing;
        Vector2 fallback = start;
        float smallestTurn = float.PositiveInfinity;
        bool reverseFallback = false;
        // Prefer returning across the source. Angle or shorten the next leg around nearby fixtures.
        foreach (float stride in BroadcastPaceStrides)
        {
            for (int i = 0; i < 8; i++)
            {
                float angle = ((i + 1) / 2) * (i % 2 == 0 ? -45f : 45f);
                Vector2 heading = RotateDirection(preferred, angle);
                Vector2 target = start + heading * stride;
                if (!Near(target, speaker, BroadcastPaceRadius) || !HunterRouteClear(start, target)) continue;
                float turn = Vector2.SignedAngle(cargoHunter.Facing, heading);
                if (HunterTurnClear(start, cargoHunter.Facing, turn) && HunterTurnClear(target, heading, 180f))
                {
                    reversing = false;
                    return target;
                }
                // Any valid forward pacing leg takes priority over a short pullback for clearance.
                bool rearward = !HunterTurnClear(start, cargoHunter.Facing, turn);
                if (rearward && (stride > .75f || !HunterTurnClear(start, cargoHunter.Facing,
                    Vector2.SignedAngle(cargoHunter.Facing, -heading)))) continue;
                float score = Mathf.Abs(turn) + (rearward ? 181f : 0);
                if (score + .01f >= smallestTurn) continue;
                smallestTurn = score;
                fallback = target;
                reverseFallback = rearward;
            }
        }
        reversing = reverseFallback;
        return fallback;
    }

    private void UpdateBroadcastAudio()
    {
        int feed = NeedsLobby || paused || failed || step == Step.Escaped ? 0 : broadcastFeed;
        if (feed == audibleBroadcastFeed) return;
        audibleBroadcastFeed = feed;
        roomBroadcastSpeaker.Stop();
        if (feed == 0) return;
        roomBroadcastSpeaker.transform.position = broadcastPods[feed].position;
        roomBroadcastSpeaker.Play();
    }
}
