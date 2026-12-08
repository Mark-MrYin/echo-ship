using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

public sealed partial class EchoPrototype
{
    private IEnumerator PreviewMainMenu(string folder)
    {
        Directory.CreateDirectory(folder);
        var settle = new WaitForSecondsRealtime(.40f);
        var frame = new WaitForEndOfFrame();
        yield return settle;
        yield return frame;
        Require(menuScreen == MenuScreen.Lobby && menuRoot.Q<TextField>("room-ip") == null,
            "the title menu initially presents its commands without an address field");
        CapturePuzzleFrame(Path.Combine(folder, "主菜单.png"));

        SubmitMenuCommand("open-join");
        yield return settle;
        yield return frame;
        Require(menuScreen == MenuScreen.Join, "the Join command opens the address form");
        CapturePuzzleFrame(Path.Combine(folder, "加入房间.png"));

        menuRoot.Q<TextField>("room-ip").value = "invalid";
        var connect = menuRoot.Q<Button>("connect-room");
        SubmitMenuCommand("connect-room");
        Require(connect.ClassListContains("menu-pressed") && menuButtonClick.samples > 0,
            "keyboard submit activates the same visual and audio button feedback as a click");
        yield return settle;
        Require(!connect.ClassListContains("menu-pressed"), "the confirmation feedback clears after a short press");
        Require(menuScreen == MenuScreen.Join && menuStatus.text == "请输入主机的 IPv4 地址",
            "invalid addresses display feedback on the join form");

        SubmitMenuCommand("close-join");
        yield return settle;
        Require(menuScreen == MenuScreen.Lobby, "Back returns to the title screen");
        SubmitMenuCommand("start-practice");
        yield return settle;
        Require(Practice && Playing && menuScreen == MenuScreen.Hidden, "Solo starts a playable practice session");
        Debug.Log("ECHO MAIN MENU PASS: title, join, invalid IPv4, return and practice.");
        Application.Quit();
    }

    private void SubmitMenuCommand(string name)
    {
        var button = menuRoot.Q<Button>(name);
        Require(button != null, $"menu command '{name}' exists");
        using var submit = NavigationSubmitEvent.GetPooled();
        submit.target = button;
        button.SendEvent(submit);
    }

    private IEnumerator PreviewLocomotionFrames(string folder, bool idleOnly = false)
    {
        yield return new WaitForSecondsRealtime(.3f);
        Directory.CreateDirectory(folder);
        Actor actor = idleOnly ? field : control;
        actor.Position = new Vector2(7.9f, 18.05f);
        const float yaw = -12;
        Vector3 origin = World(actor.Position);
        Vector3 eye = origin + (idleOnly ? new Vector3(.90f, 1.18f, 3.55f) : new Vector3(2.48f, 1.12f, 2.75f));
        camera3D.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(origin + Vector3.up * .94f - eye));
        camera3D.fieldOfView = 35;
        var source = actor.Body.OfType<SkinnedMeshRenderer>().Single();
        var pose = new Mesh();
        var proxy = new GameObject("Locomotion frame", typeof(MeshRenderer), typeof(MeshFilter));
        proxy.transform.SetParent(source.transform, false);
        proxy.GetComponent<MeshRenderer>().sharedMaterial = source.sharedMaterial;
        proxy.GetComponent<MeshFilter>().sharedMesh = pose;
        source.forceRenderingOff = true;
        if (idleOnly)
        {
            control.Root.gameObject.SetActive(false);
            actor.Yaw = yaw;
            PlaceActor(actor, Vector2.zero, 0);
            var key = new GameObject("Idle preview light").AddComponent<Light>();
            Vector3 keyPosition = origin + new Vector3(-.7f, 2.05f, 2.7f);
            key.transform.SetPositionAndRotation(keyPosition, Quaternion.LookRotation(origin + Vector3.up * .96f - keyPosition));
            key.type = LightType.Spot;
            key.spotAngle = 57;
            key.range = 6;
            key.intensity = 3.6f;
            key.color = new Color(.89f, .95f, 1f);
            key.renderMode = LightRenderMode.ForcePixel;
            const int idleFrames = 60;
            for (int i = 0; i < idleFrames; i++)
            {
                ApplyCrewPose(actor, (float)i / idleFrames);
                source.BakeMesh(pose);
                pose.RecalculateBounds();
                CaptureMapView(Path.Combine(folder, $"idle-{i:00}.png"), 640, 540);
            }
            Debug.Log("ECHO IDLE PREVIEW PASS: exported the alert breathing loop from the field crew rig.");
            Application.Quit();
            yield break;
        }
        const int frames = 24;
        foreach (float blend in new[] { 0f, .5f, 1f })
        {
            string gait = blend == 0 ? "walk" : blend == 1 ? "run" : "transition";
            for (int i = 0; i < frames; i++)
            {
                actor.MotionPhase = (float)i / frames;
                PlaceActor(actor, CameraRelativeMove(0, 1, yaw), 0, blend);
                source.BakeMesh(pose);
                pose.RecalculateBounds();
                CaptureMapView(Path.Combine(folder, $"{gait}-{i:00}.png"), 640, 454);
            }
        }
        Debug.Log("Exported walk, sprint and transition poses from the retargeted clips.");
        Application.Quit();
    }

    private IEnumerator PreviewPuzzlePanels(string folder)
    {
        Directory.CreateDirectory(folder);
        automatedReview = false;
        yield return new WaitForSecondsRealtime(.35f);
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "主菜单.png"));
        automatedReview = true;
        roomMode = RoomMode.Practice;
        Restart();

        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "第一人称-休息区.png"));
        mapOpen = true;
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "全舰地图.png"));
        mapOpen = false;
        paused = true;
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "游戏菜单.png"));
        paused = false;
        step = Step.Escaped;
        clock = 388;
        yield return null;
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "撤离成功.png"));
        step = Step.Power;
        failed = true;
        Tell("中控被实验体击倒。");
        yield return null;
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "撤离失败.png"));
        Restart();

        field.Position = new Vector2(11.1f, 18.2f);
        control.Position = new Vector2(7.7f, 18.2f);
        AimPreview(control, field.Position, EyeHeight);
        AimPreview(field, control.Position, .98f);
        PlaceActor(field, Vector2.zero, 0);
        PlaceActor(control, Vector2.zero, 0);
        FrameCamera();
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "玩家形象.png"));
        control.MotionPhase = .25f;
        PlaceActor(control, CameraRelativeMove(0, 1, control.Yaw), 0);
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "玩家走动.png"));
        Restart();

        step = Step.Cargo;
        field.Position = new Vector2(23.6f, 17.15f);
        AimPreview(field, new Vector2(30, 17.15f), 1.3f);
        PlaceActor(field, Vector2.zero, 0);
        ResetHunter(cargoHunter, new Vector2(28.1f, 17.15f), Vector2.left);
        doors["C-Main"].Open = true;
        toneTime = 0;
        UpdateWorld(.4f);
        FrameCamera();
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "第一人称-货舱.png"));
        Restart();

        step = Step.Wiring;
        field.Position = new Vector2(24, 17.35f);
        AimPreview(field, Equipment[1], 1.05f);
        PlaceActor(field, Vector2.zero, 0);
        FrameCamera();
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "外勤-任务高亮.png"));

        wiring = true;
        fieldTerminalOpen = true;
        control.Position = bridge;
        field.Position = markers[1].Position;
        panel = true;
        toneTime = 0;
        AimPreview(field, Equipment[1], 1.05f);
        AimPreview(control, ReaderPosition, ReaderHeight);
        PlaceActor(field, Vector2.zero, 0);
        PlaceActor(control, Vector2.zero, 0);
        FrameCamera();
        yield return new WaitForSecondsRealtime(.35f);
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "接线-外勤.png"));

        SwitchRole();
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "接线-中控规则.png"));
        mapOpen = true;
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "中控-全舰地图.png"));
        mapOpen = false;
        ChooseCablePort(0, 1);
        ChooseCablePort(1, 2);
        cableIssueMask = 2;
        RecordPuzzleResult(false, "1 条线路有误 · 核对标记的线路");
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "接线-中控.png"));
        RecordPuzzleResult(true, "主隔离门已开启 · 到货舱后区取动力模块");
        wiring = false;
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "接线-验收通过.png"));
        puzzleResultUntil = 0;
        CapturePuzzleFrame(Path.Combine(folder, "舰桥设备.png"));
        HandleConsole(5);
        AimGeneratorForCheck();
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "手摇发电.png"));
        generatorStart = -1;

        step = Step.Cargo;
        field.Position = markers[2].Position;
        AimPreview(field, Equipment[2], .82f);
        PlaceActor(field, Vector2.zero, 0);
        doors["C-Main"].Open = true;
        modulePickupProgress = ModuleSlideLegTime * 1.33f;
        SetModuleRailOffset(.45f);
        toneTime = 0;
        SelectMonitor(PulseMonitor);
        energy = 3;
        HandleConsole(2);
        UpdateWorld(.4f);
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "中控滑轨-货舱监控.png"));
        HandleConsole(2);
        ToggleBridgeGate();
        UpdateWorld(.4f);
        SelectMonitor(4);
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "舰桥监控-防御闸.png"));
        SelectMonitor(0);
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "中控滑轨-舰桥.png"));
        modulePickupProgress = 0;
        SetModuleRailOffset(0);

        step = Step.Power;
        doors[BridgeGate].Open = true;
        UpdateWorld(.4f);
        powerRequested = true;
        AdjustPuzzle(0);
        AdjustPuzzle(2);
        powerIssueMask = ValidatePower(powerMask);
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "动力配电.png"));

        step = Step.Authorization;
        field.Position = markers[4].Position;
        SendConfiguration();
        authorizationProgress = 1.3f;
        SelectMonitor(8);
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "实验区监控-舰长授权.png"));
        SelectMonitor(0);
        step = Step.Isolation;
        labRequested = true;
        ChooseLabChannel(0, labActive);
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "样品隔离.png"));
        incursion = Incursion.AtHatch;
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "样品隔离-舰桥预警.png"));
        incursion = Incursion.Quiet;
        SelectMonitor(1);
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "货舱监控.png"));
        energy = 3;
        ClickMonitoredBroadcast();
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "货舱监控-赶往声源.png"));
        ResetHunter(cargoHunter, feeds[1].Speaker, Vector2.right);
        SimulateIntrusion(.05f);
        UpdateWorld(0);
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "货舱监控-声源附近徘徊.png"));
        SelectMonitor(PulseMonitor);
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "货舱后区监控.png"));
        SelectMonitor(8);
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "实验区监控.png"));
        SelectMonitor(0);
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "退出监控.png"));

        step = Step.Cargo;
        field.Position = new Vector2(36.4f, 18.4f);
        PlaceActor(field, Vector2.zero, 0);
        var pulseTarget = new Vector2(34.6f, 17);
        energy = PulseEnergy;
        powerDrainRemaining = PowerDrainInterval;
        SelectMonitor(PulseMonitor);
        ResetHunter(cargoHunter, pulseTarget, Vector2.left);
        cargoHunter.Stun = .5f;
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "监控标框-人形.png"));
        ToggleCameraPulseAim();
        FireCameraPulse(pulseTarget);
        Require(cameraPulseHit, "the monitor preview lands a pulse on the marked humanoid");
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "监控标框-脉冲命中.png"));
        yield return new WaitForSecondsRealtime(.7f);
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "监控标框-眩晕.png"));

        ResetCameraPulse();
        ToggleCameraPulseAim();
        SelectHunterForm(cargoHunter, HunterForm.Quadruped);
        cargoHunter.Stun = .5f;
        yield return new WaitForEndOfFrame();
        CapturePuzzleFrame(Path.Combine(folder, "监控标框-四足.png"));
        Application.Quit();
    }

    private static void AimPreview(Actor actor, Vector2 point, float targetHeight)
    {
        Vector3 angles = Quaternion.LookRotation(World(point, targetHeight) - World(actor.Position, EyeHeight)).eulerAngles;
        actor.Yaw = angles.y;
        actor.Pitch = Mathf.DeltaAngle(0, angles.x);
    }

    private static void CapturePuzzleFrame(string path)
    {
        Texture2D pixels = ScreenCapture.CaptureScreenshotAsTexture();
        if (pixels == null) throw new InvalidOperationException("The UI preview frame could not be captured.");
        File.WriteAllBytes(path, pixels.EncodeToPNG());
        Destroy(pixels);
    }

    private void VerifyPuzzleGeneration()
    {
        var wires = new System.Collections.Generic.HashSet<int>();
        var circuits = new System.Collections.Generic.HashSet<int>();
        var samples = new System.Collections.Generic.HashSet<int>();
        int previousWire = -1, previousPower = -1, previousSample = -1;
        int[] masks = Enumerable.Range(1, (1 << CircuitCount) - 1).ToArray();
        for (int round = 0; round <= 256; round++)
        {
            if (round > 0) GeneratePuzzles(false);
            int wire = 0;
            for (int i = 0; i < cableOutputs.Length; i++)
            {
                int basePort = cableBasePorts[cableSymbols[i]];
                int expected = cableReversed[i] ? 5 - basePort : basePort;
                if (basePort < 1 || basePort > 4 || RequiredPort(i) != expected)
                    throw new InvalidOperationException($"Wrong straight or reverse port at round {round}, row {i + 1}.");
                wire |= (expected - 1) << (i * 2);
            }
            int sample = labActive * ChannelCount + labLeak;
            if (wire == previousWire || powerAnswer == previousPower || sample == previousSample)
                throw new InvalidOperationException($"Puzzle answer repeated in consecutive rounds at {round}.");
            if (round < 256 && !wires.Add(wire) || round < 50 && !circuits.Add(powerAnswer) || round < 30 && !samples.Add(sample))
                throw new InvalidOperationException($"Puzzle answer repeated before its pool was exhausted at {round}.");
            if (masks.Single(mask => ValidatePower(mask) == 0) != powerAnswer)
                throw new InvalidOperationException($"Wrong power answer at {round}.");
            if (Enumerable.Range(0, ChannelCount).Single(CanRecoverSample) != labActive ||
                Enumerable.Range(0, ChannelCount).Single(CanIsolateSample) != labLeak)
                throw new InvalidOperationException($"Wrong sample answer at {round}.");
            previousWire = wire;
            previousPower = powerAnswer;
            previousSample = sample;
        }
        Require(wires.Count == 256 && circuits.Count == 50 && samples.Count == 30, "all answer pools vary without replacement and return unique solutions");
    }

    private IEnumerator VerifyPrototype()
    {
        string[] args = Environment.GetCommandLineArgs();
        int previewArg = Array.IndexOf(args, "-echo-preview-dir");
        string previewPath = previewArg >= 0 && args.Length > previewArg + 1 ? args[previewArg + 1] : null;
        yield return new WaitForSecondsRealtime(.5f);
        if (previewPath != null) CaptureMapView(Path.Combine(previewPath, "休息区.png"));
        yield return new WaitForSecondsRealtime(.3f);

        try
        {
            VerifyPuzzleGeneration();
            Require(floors.Count == 14 && doors.Count == 4, "seven rooms and seven accessible corridors imported");
            VerifyLogistics();
            Restart();
            Require(artwork.Count == 27 && deckProps.childCount == 40 && deckArtMaterial.mainTexture != null && suitArtMaterial.mainTexture != null,
                "the scene artwork, compartment props, reader and stun device are present");
            VerifyReviewedProps();
            VerifyCargoRacks(previewPath);
            Require(securityLockerPlacements.Count == 2
                && securityLockerPlacements.All(locker => roomBounds[2].Contains(locker.center) && Mathf.Abs(locker.yMax - 24.83f) < .01f
                    && solid.Contains(locker) && !CanStand(locker.center, PlayerRadius))
                && CanStand(new Vector2(39.4f, 3.2f), PlayerRadius) && CanStand(new Vector2(46.8f, 3.2f), PlayerRadius),
                "both security lockers sit against the cargo south wall and their previous footprints in power are open");
            VerifyContainmentPods(previewPath);
            VerifyEquipment(previewPath);
            Restart();
            VerifyHunter(previewPath);
            Restart();
            VerifyHunterPursuitContinuity();
            Restart();
            VerifyHunterCornerNavigation();
            VerifyCargoRackApproach();
            VerifyCargoBroadcastApproach();
            VerifyModuleNoise();
            VerifyCargoSideRelease();
            VerifyCargoNortheastPatrol();
            VerifyBridgeHatchTransitions();
            Restart();
            VerifyLatePatrolCoverage();
            Restart();
            VerifyFaultInvestigation();
            Restart();
            if (previewPath != null)
            {
                field.Position = feeds[1].Mount + new Vector2(1.55f, 2.95f);
                PlaceActor(field, Vector2.zero, 0);
                AimPreview(field, feeds[1].Mount + Vector2.up * BroadcastDishOffset, BroadcastMountHeight + BroadcastEmitterRise);
                FrameCamera();
                CaptureMapView(Path.Combine(previewPath, "货舱-广播近景.png"));
                Restart();
            }
            VerifyCrewSkin();
            Vector2 initialPatrol = cargoHunter.Position;
            Require(CurrentZone(initialPatrol) == "G 实验区" && CanStand(initialPatrol, HunterRadius)
                && Vector2.Distance(initialPatrol, field.Position) > 50 && Vector2.Distance(initialPatrol, control.Position) > 50,
                "the hunter spawns in the far lab away from both crew members");
            for (int i = 0; i < 20; i++) Simulate(.05f);
            Require(step == Step.Boot && cargoHunter.Root.gameObject.activeSelf
                && (cargoHunter.Position - initialPatrol).sqrMagnitude > .25f, "the hunter patrols before any player interaction");
            step = Step.Wiring;
            field.Position = markers[1].Position;
            control.Position = bridge;
            for (int i = 0; i < 1200; i++) Simulate(.05f);
            Require(cargoHunter.Position.x >= CargoDividerX && health == FieldMaxHealth && controlHp == 3,
                "closed isolation doors protect the initial workstations while the hunter wanders");
            Restart();
            Require(feeds.Skip(1).All(feed => solid.Any(wall => wall.Contains(feed.Mount))
                && CanStand(feed.Speaker, HunterRadius, true)),
                "every broadcaster is fixed to a bulkhead and has a standable search point");
            VerifyBroadcastTiming();
            VerifyBroadcastPacing();
            Restart();
            VerifyBroadcastCombat();
            Restart();
            Mesh importedBroadcast = artwork["Broadcast"];
            Require(importedBroadcast.triangles.Length / 3 <= 18000
                && Vector3.Distance(importedBroadcast.bounds.size, new Vector3(.84f, .898f, .72f)) < .02f
                && Mathf.Abs(importedBroadcast.bounds.max.z) < .001f && broadcastArtMaterial.mainTexture != null
                && broadcastArtMaterial.GetTexture("_EmissionMap") != null,
                "the supplied FBX has a textured compact runtime mesh with a wall-plane origin");
            Require(field.ShoulderLamp.enabled && control.ShoulderLamp.enabled && field.ShoulderLamp.type == LightType.Spot
                && !monitorFill.enabled && Vector3.Distance(field.ShoulderLamp.transform.position, camera3D.transform.position) > .2f,
                "first-person illumination comes from a shoulder-mounted spotlight");
            Look(16, -12);
            FrameCamera();
            Require(Vector3.Angle(field.ShoulderLamp.transform.forward, camera3D.transform.forward) < 1,
                "the shoulder flashlight follows player aim");
            VerifyFlashlightStability();
            energy = 2;
            TickShipPower(PowerDrainInterval - .5f);
            Require(energy == 2, "standby load drains gradually");
            TickShipPower(.6f);
            Require(energy == 1 && powerDrainRemaining > 17f, "one energy cell drains after eighteen seconds");
            TickShipPower(PowerDrainInterval * 2);
            Require(energy == 0 && powerDrainRemaining == PowerDrainInterval && field.ShoulderLamp.enabled,
                "the ship battery bottoms out while portable lights still work");
            Restart();
            Require(walkSounds.All(clip => clip.samples > 0) && runSounds.All(clip => clip.samples > 0)
                && gateOpenSound.samples > 0 && gateCloseSound.samples > 0 && gateImpactSound.samples > 0
                && creatureRoar.samples > 0 && creatureAttack.samples > 0
                && generatorCrank.clip.samples > 0 && chargeSound.samples > 0
                && generatorFaultSound.samples > 0 && puzzleFaultSound.samples > 0,
                "recorded footsteps and generator sounds are included in the player");
            var order = new FootstepOrder();
            var random = new System.Random(614);
            int[] firstSteps = Enumerable.Range(0, FootstepVariants).Select(_ => order.Next(random)).ToArray();
            int[] nextSteps = Enumerable.Range(0, FootstepVariants).Select(_ => order.Next(random)).ToArray();
            Require(firstSteps.Distinct().Count() == FootstepVariants && nextSteps.Distinct().Count() == FootstepVariants
                && firstSteps.Last() != nextSteps.First() && !firstSteps.SequenceEqual(nextSteps),
                "footstep variants play in shuffled sets with no boundary repeat");
            Require(!CanStand(doors["A-F"].Center, PlayerRadius), "escape gate starts closed");
            Require(!camera3D.orthographic && Mathf.Abs(camera3D.transform.position.y - EyeHeight) < .01f
                && field.Body.All(part => part.forceRenderingOff) && deckCeiling.activeSelf, "first-person eye height and local body visibility");
            Require(Near(CameraRelativeMove(0, 1, 90), Vector2.right, .01f)
                && Near(CameraRelativeMove(1, 0, 90), Vector2.up, .01f), "movement rotates with the mouse heading");
            var steadyWalk = new Actor { MotionPhase = StartingGaitPhase };
            var steadySprint = new Actor { MotionPhase = StartingGaitPhase };
            for (int i = 0; i < 80; i++)
            {
                AdvanceCrewGait(steadyWalk, .05f, 0, 0);
                AdvanceCrewGait(steadySprint, .05f, 1, 1);
            }
            Require(steadyWalk.FootstepNumber == 7 && steadyWalk.FootstepRunWeight == 0
                && steadySprint.FootstepNumber == 11 && steadySprint.FootstepRunWeight == byte.MaxValue,
                "the slower steady gaits emit exactly one walking or sprinting sound per contact");
            Vector2 beforeSprint = field.Position;
            byte beforeSprintStep = field.FootstepNumber;
            float beforeSprintPhase = field.MotionPhase;
            MoveNetworkActor(field, Vector2.up, true, .05f);
            float firstSprintSpeed = Vector2.Distance(field.Position, beforeSprint) / .05f;
            Require(firstSprintSpeed > WalkSpeed && firstSprintSpeed < RunSpeed && field.MotionPhase > beforeSprintPhase
                && field.RunBlend > 0 && field.RunBlend < .25f && field.FootstepNumber == beforeSprintStep,
                "acceleration blends the pose without triggering a step");
            for (int i = 1; i < 7; i++) MoveNetworkActor(field, Vector2.up, true, .05f);
            Require(Mathf.Approximately(field.RunBlend, 1) && field.FootstepRunWeight > 0 && field.FootstepRunWeight < 255
                && field.FootstepNumber == unchecked((byte)(beforeSprintStep + 1)),
                "sprint reaches the existing top speed and blends the first landing");
            float phaseAtRelease = field.MotionPhase;
            byte stepAtRelease = field.FootstepNumber;
            MoveNetworkActor(field, Vector2.up, false, .05f);
            Require(field.RunBlend > .75f && field.RunBlend < 1 && field.MotionPhase > phaseAtRelease
                && field.FootstepNumber == stepAtRelease, "release slows the pose without restarting its cadence");
            for (int i = 1; i < 8; i++) MoveNetworkActor(field, Vector2.up, false, .05f);
            Require(field.RunBlend == 0 && field.FootstepRunWeight > 0 && field.FootstepRunWeight < 255
                && field.FootstepNumber == unchecked((byte)(stepAtRelease + 1)),
                "returning to a walk blends the landing before reaching the walking pose");
            beforeSprint = field.Position;
            phaseAtRelease = field.MotionPhase;
            stepAtRelease = field.FootstepNumber;
            MoveNetworkActor(field, Vector2.zero, true, .05f);
            Require(field.Position == beforeSprint && field.SprintBlend == 0
                && field.MotionPhase == phaseAtRelease && field.FootstepNumber == stepAtRelease,
                "stopping movement freezes the gait and holding sprint produces no extra sound");
            Restart();
            Look(10, -120);
            float savedYaw = field.Yaw;
            SwitchRole();
            WalkTo(bridge);
            control.Yaw = 180;
            InteractFromView();
            Require(!Tactical && step == Step.Boot, "looking away cannot activate the bridge console");
            AimPreview(control, ReaderPosition, ReaderHeight);
            InteractFromView();
            Require(step == Step.Wiring && Tactical, "bridge login");
            int visibleBroadcastHotspots = 0;
            for (int feed = 1; feed < feeds.Length; feed++)
            {
                SelectMonitor(feed);
                var view = feeds[feed];
                Rect bounds = MonitorCoverage;
                Vector3 nearCorner = camera3D.WorldToViewportPoint(World(bounds.min));
                Vector3 farCorner = camera3D.WorldToViewportPoint(World(bounds.max));
                Vector3 outside = camera3D.WorldToViewportPoint(World(bounds.center + Vector2.right * (bounds.width * .5f + .1f)));
                float pixelX = 1f / camera3D.pixelWidth, pixelY = 1f / camera3D.pixelHeight;
                Require(camera3D.orthographic && !deckCeiling.activeSelf && monitorFill.enabled && monitorBackdrop.enabled
                    && Vector3.Dot(camera3D.transform.forward, Vector3.down) > .999f
                    && Mathf.Abs(nearCorner.x) <= pixelX && Mathf.Abs(nearCorner.y - 1) <= pixelY
                    && Mathf.Abs(farCorner.x - 1) <= pixelX && Mathf.Abs(farCorner.y) <= pixelY && outside.x > 1,
                    $"{view.Name} overhead monitor is cropped to its room and door approaches");
                if (feed == 1 || feed == PulseMonitor)
                    Require(bounds.Contains(doors["C-Main"].Opening.min) && bounds.Contains(doors["C-Side"].Opening.max),
                        "the cargo camera includes both door openings beside the room divider");
                if (feed == 3 || feed == 4)
                    Require(bounds.Contains(doors[BridgeGate].Opening.min) && bounds.Contains(doors[BridgeGate].Opening.max),
                        "the bridge and rest-area cameras include both faces of the defense hatch");
                if (TryGetBroadcastHotspot(1366, 768, out Rect hotspot))
                {
                    visibleBroadcastHotspots++;
                    Require(hotspot.center.x - BroadcastLabelHalfWidth > HudMargin + 366
                        && hotspot.center.x + BroadcastLabelHalfWidth < 1366 - 388,
                        "visible broadcaster hotspots stay clear of the console controls");
                }
                Require(Vector3.Distance(broadcastPods[feed].position,
                        World(feeds[feed].Mount + Vector2.up * BroadcastDishOffset, BroadcastMountHeight + BroadcastEmitterRise)) < .02f
                    && broadcastModels[feed].GetComponent<MeshFilter>().sharedMesh == importedBroadcast
                    && broadcastGlowStates[feed] == 1, $"{view.Name} retains a usable physical broadcaster");
                if (previewPath != null)
                    CaptureMapView(Path.Combine(previewPath, $"监控-{feed:00}.png"), 960, 540);
            }
            Require(visibleBroadcastHotspots > 0, "broadcast hotspot clicks remain available where the speaker is visible");
            SelectMonitor(0);
            Require(!camera3D.orthographic && !monitorBackdrop.enabled && deckCeiling.activeSelf
                && camera3D.rect == new Rect(0, 0, 1, 1) && Mathf.Approximately(camera3D.fieldOfView, playerFieldOfView),
                "leaving a monitor restores the full-screen first-person view and ceiling");
            HandleConsole(5);
            UpdateGeneratorAudio();
            Require(generatorWasTurning, "starting the generator plays the ratchet loop");
            byte beforeMiss = faultNumber;
            float previousZone = generatorZoneStart, previousSpeed = generatorSpeed;
            HandleConsole(5);
            UpdateGameAudio();
            Require(!generatorWasTurning && !generatorSucceeded && faultNumber == unchecked((byte)(beforeMiss + 1))
                && playedFault == faultNumber && faultSite == FaultSite.Generator && faultPosition == control.Position
                && Vector3.Distance(faultSpeaker.transform.position, World(Equipment[0], 1.15f)) < .01f
                && energy == 0, "missing the timing emits one spatial generator fault and adds no energy");
            float lockoutEnd = generatorLockedUntil;
            byte missedResult = generatorResultNumber;
            clock = lockoutEnd - .1f;
            HandleConsole(5);
            Require(generatorStart < 0 && generatorLockedUntil == lockoutEnd && generatorResultNumber == missedResult
                && faultNumber == playedFault && energy == 0,
                "retrying a locked generator does not start a new attempt, extend the lockout or emit another fault");
            clock = lockoutEnd;
            HandleConsole(5);
            Require(generatorStart == clock && generatorZoneStart != previousZone && generatorSpeed != previousSpeed,
                "the generator reopens at expiry with a new timing zone and needle speed");
            AimGeneratorForCheck();
            HandleConsole(5);
            UpdateGeneratorAudio();
            Require(energy == 3 && generatorSucceeded && playedGeneratorResult == generatorResultNumber
                && faultNumber == playedFault,
                "manual generation charges the battery and plays the success cue");
            SwitchRole();
            Require(Mathf.Approximately(field.Yaw, savedYaw) && Mathf.Approximately(field.Pitch, 78) && CanLook,
                "each crew member retains yaw and clamped pitch across role switches");
            WalkTo(markers[1].Position);
            AimPreview(field, Equipment[1], 1.05f);
            InteractFromView();
            Require(wiring && UsingFieldTerminal && !CanLook, "terminal opens the puzzle and gives the mouse back to the player");
            fieldTerminalOpen = false;
            Require(CanLook, "closing the field puzzle restores camera controls");
            InteractFromView();
            SwitchRole();
            for (int i = 0; i < cableOutputs.Length; i++) ChooseCablePort(i, RequiredPort(i));
            AdjustPuzzle(1);
            SendConfiguration();
            SwitchRole();
            byte beforeCableFault = faultNumber;
            ConfirmForCheck();
            VerifyPuzzleFault(beforeCableFault);
            Require(wiring && !wiringSent && cableErrors == 1 && cableIssueMask == 2, "wrong cable mapping highlights only the mismatched row");
            SwitchRole();
            ChooseCablePort(1, RequiredPort(1));
            SendConfiguration();
            SwitchRole();
            Vector2 beforeWiring = cargoHunter.Position;
            ConfirmForCheck();
            Require(step == Step.Cargo && doors["C-Main"].Open && cargoHunter.Position == beforeWiring && faultNumber == playedFault,
                "wiring opens the door without creating or moving the hunter");
            UpdateWorld(.4f);
            Require(CanStand(doors["C-Main"].Center, PlayerRadius), "cargo door opens a walkable gap");
            SwitchRole();
            HandleConsole(2);
            Require(!CanStand(doors["C-Main"].Center, PlayerRadius), "cargo door collision follows the locked state");
            UpdateWorld(.4f);
            clock = cargoSealUntil - .05f;
            Simulate(.05f);
            Require(!doors["C-Main"].Open && DoorStatus("C-Main").StartsWith("封锁"), "cargo door remains sealed before its deadline");
            clock = cargoSealUntil;
            Simulate(.05f);
            Require(doors["C-Main"].Open && cargoSealReadyAt > clock, "the temporary cargo seal releases automatically");
            HandleConsole(2);
            Require(doors["C-Main"].Open, "the cargo seal cannot be immediately recycled");
            UpdateWorld(.4f);
            Vector2 pulseTarget = new Vector2(34.6f, 17);
            Require(HunterRouteClear(new Vector2(28, 17), pulseTarget),
                "the hunter can follow the field crew through the main door into the rear cargo bay");
            GenerateForCheck();
            GenerateForCheck();
            HandleConsole(3);
            Require(cameraPulseAiming && monitor == PulseMonitor, "camera pulse switches the operator to targeting view");
            Rect pulseFrame = MonitorFrame(1366, 768);
            Rect rails = ModuleRailsBounds(1366, 768);
            Require(ModuleRailsVisible && rails.width > ModuleRailsWidth && rails.x > HudMargin
                && rails.xMax < pulseFrame.xMin && pulseFrame.xMax < 1366 - 388,
                "the enlarged rail controls stay inside the workspace beside the cargo video and bridge console");
            Vector2 cursor = MonitorScreenPoint(World(pulseTarget, PulseAimHeight), pulseFrame);
            Require(TryCameraPulseAim(cursor, 1366, 768, out Vector2 aim) && Near(aim, pulseTarget, .15f)
                && !TryCameraPulseAim(new Vector2(pulseFrame.xMin - 1, cursor.y), 1366, 768, out _),
                "a click on the cropped monitor projects to the cargo target while the surrounding mask ignores clicks");
            var turretMount = cameraPulseHead.parent;
            Quaternion mountRotation = turretMount.rotation;
            Require(cameraPulseHead.GetComponent<MeshFilter>().sharedMesh == artwork["PulseTurretHead"]
                && turretMount.GetComponent<MeshFilter>().sharedMesh == artwork["PulseTurretMount"]
                && cameraPulseHead.GetComponent<MeshRenderer>().sharedMaterial.mainTexture != null
                && Mathf.Abs(cameraPulseMuzzle.localPosition.z - artwork["PulseTurretHead"].bounds.max.z) < .01f,
                "the mounted FBX parts keep their textured material and the muzzle sits at the front of the barrel");
            Require(Mathf.Abs(turretMount.position.x - broadcastPods[PulseMonitor].position.x) > 2f
                && solid.Any(wall => wall.Contains(feeds[PulseMonitor].Mount)),
                "the rear cargo pulse camera and broadcast speaker occupy separate bulkhead panels");
            int pulseEnergy = energy;
            FireCameraPulse(new Vector2(28, 17));
            Require(cameraPulseNumber == 0 && energy == pulseEnergy, "out-of-range shots consume no energy");
            FireCameraPulse(new Vector2(31.6f, 21.6f));
            Require(cameraPulseNumber == 0 && energy == pulseEnergy, "a cargo console blocks the camera pulse without consuming energy");
            energy = PulseEnergy - 1;
            FireCameraPulse(aim);
            Require(cameraPulseNumber == 0 && energy == PulseEnergy - 1, "the camera pulse cannot fire without enough stored energy");
            energy = pulseEnergy;
            ResetHunter(cargoHunter, pulseTarget + Vector2.up * 4, Vector2.left);
            FireCameraPulse(aim);
            Require(cameraPulseNumber == 1 && !cameraPulseHit && energy == pulseEnergy - PulseEnergy && cargoHunter.Stun == 0,
                "a missed camera pulse consumes energy without stunning the hunter");
            clock += PulseCooldown;
            ResetHunter(cargoHunter, pulseTarget, Vector2.left);
            cargoHunter.AttackAge = AttackContact - .1f;
            cargoHunter.SwingTarget = field;
            Require(!TryCameraPulseHit(aim + Vector2.left * 2.2f, out _), "the former quadruped footprint is not a pulse target");
            Vector2 headCursor = MonitorScreenPoint(World(aim + Vector2.left * .69f, PulseAimHeight), pulseFrame);
            Require(TryCameraPulseAim(headCursor, 1366, 768, out Vector2 headAim), "the forward edge of the humanoid can be aimed at");
            FireCameraPulse(headAim);
            Require(cameraPulseHit && cargoHunter.Stun == PulseStun && cargoHunter.AttackAge == AttackDuration
                && cargoHunter.SwingTarget == null && energy == pulseEnergy - PulseEnergy * 2,
                "hitting the forward edge stuns the humanoid, cancels its swing and spends two units of energy");
            UpdateWorld(0);
            Require(cameraPulseBeam.enabled && Vector3.Distance(cameraPulseBeam.GetPosition(0), cameraPulseMuzzle.position) < .001f,
                "the shot effect starts from the open muzzle on the projecting barrel");
            Require(Quaternion.Angle(turretMount.rotation, mountRotation) < .01f
                && Vector3.Dot(cameraPulseHead.forward, (cameraPulseBeam.GetPosition(cameraPulseBeam.positionCount - 1)
                    - cameraPulseMuzzle.position).normalized) > .995f,
                "the mount stays fixed while the imported head and muzzle turn toward the shot");
            clock += .26f;
            Simulate(.26f);
            UpdateWorld(.26f);
            Require(cargoHunter.Position == pulseTarget && cargoHunter.Speed == 0 && cameraPulseShock.enabled
                && CameraPulseStunRemaining > 3 && cargoHunter.Bones[0].localPosition.y < hunterRig.Rest[0].Position.y - .12f,
                "the stunned hunter stays still, visibly slumps and shows a timed electrical ring");
            if (previewPath != null) CaptureMapView(Path.Combine(previewPath, "炮塔命中.png"), 960, 540);
            FireCameraPulse(aim);
            Require(cameraPulseNumber == 2 && energy == pulseEnergy - PulseEnergy * 2, "camera cooldown blocks duplicate shots");
            clock += PulseStun;
            UpdateWorld(0);
            Require(!cameraPulseShock.enabled && CameraPulseStunRemaining == 0, "the stun feedback clears when its duration ends");
            HandleConsole(1);
            UpdateWorld(.4f);
            Require(camera3D.orthographic && !deckCeiling.activeSelf && control.Body.All(part => !part.forceRenderingOff),
                "overhead monitors expose the room interior and render the crew when they are in frame");
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            Application.Quit(3);
            yield break;
        }

        yield return new WaitForSecondsRealtime(.3f);
        if (previewPath != null) CaptureMapView(Path.Combine(previewPath, "货舱监控.png"));
        yield return new WaitForSecondsRealtime(.25f);
        try
        {
            SwitchRole();
            WalkTo(markers[2].Position, 1.48f);
            AimPreview(field, Equipment[2], .82f);
            cargoHunter.Stun = 0;
            int pickupEnergy = energy;
            TickModulePickup(.05f, true);
            UpdateModuleRailAudio();
            Require(moduleRailSpeaker.loop && moduleRailSpeaker.spatialBlend == 1
                && moduleRailSoundUntil > Time.unscaledTime,
                "advancing the module starts spatial sliding audio at the cabinet");
            TickModulePickup(ModuleRailJamLimit / MinModuleRailDrift + .1f, true);
            UpdateModuleRailAudio();
            Require(moduleRailJammed && Mathf.Abs(moduleRailOffset) >= ModuleRailJamLimit && ModuleStopsPassed == 0 && !puzzlePassed,
                "pulling without operator correction jams the cabinet rail and reports the failure");
            Require(moduleRailSoundUntil == 0, "the sliding audio stops when the module jams");
            float offsetBeforeTap = moduleRailOffset;
            float jammedDrift = moduleRailDrift;
            SwitchRole();
            AdjustModuleRail(offsetBeforeTap < 0 ? 1 : -1);
            SwitchRole();
            Require(Mathf.Approximately(Mathf.Abs(offsetBeforeTap) - Mathf.Abs(moduleRailOffset), ModuleRailTap)
                && moduleRailJammed && moduleRailDrift == jammedDrift,
                "one rail tap moves toward center without changing the active pull's drift");
            for (int i = 0; i <= ModuleStopCount; i++)
            {
                PullModuleForCheck((i + 1) * ModuleSlideLegTime);
                UpdateGameAudio();
                Require(modulePickupProgress == (i + 1) * ModuleSlideLegTime && moduleRailDrift == 0 && !moduleRailJammed && puzzlePassed
                    && puzzleResultStep == Step.Cargo && playedPuzzleResult == puzzleResultNumber
                    && puzzleResultDetail.Contains(i == ModuleStopCount ? "D 区" : "止退点"),
                    "each rail checkpoint shows the right success detail and plays the result cue");
            }
            Require(step == Step.Power && !moduleInstalled && energy == pickupEnergy,
                "rail calibration releases the power module without a capture or battery cost");
            WalkTo(markers[3].Position);
            Interact();
            UpdateWorld(0);
            Require(moduleInstalled && mountedModule.activeSelf && !storedModule.activeSelf && !powerRequested,
                "the carried module mounts on the D terminal before the routing puzzle starts");
            Vector2 beforeAlarm = cargoHunter.Position;
            Interact();
            Require(powerRequested && !BridgeAlarm && cargoHunter.Position == beforeAlarm,
                "the power terminal opens the puzzle without triggering a scripted hunt");
            SwitchRole();
            AdjustPuzzle(Array.FindIndex(busAmps, amps => amps != targetAmps));
            SendConfiguration();
            SwitchRole();
            byte beforePowerFault = faultNumber;
            ConfirmForCheck();
            VerifyPuzzleFault(beforePowerFault);
            Require(step == Step.Power && !powerSent && (powerIssueMask & 3) == 3, "bad power routing identifies count and amperage errors");
            SwitchRole();
            while (energy < 5) GenerateForCheck();
            int beforeBroadcast = energy;
            Vector2 beforeDiversion = cargoHunter.Position;
            SelectMonitor(2);
            mapOpen = true;
            ClickMonitoredBroadcast();
            mapOpen = false;
            Require(broadcastFeed == 0 && energy == beforeBroadcast, "an open map cannot trigger the monitor hotspot");
            ClickMonitoredBroadcast();
            FrameCamera();
            UpdateGameAudio();
            Require(broadcastFeed == 2 && energy == beforeBroadcast - BroadcastCost && doors[BridgeGate].Open
                && !BridgeAlarm && cargoHunter.Position == beforeDiversion
                && Vector3.Distance(roomBroadcastSpeaker.transform.position, broadcastPods[2].position) < .01f
                && broadcastGlowStates[2] == 2 && broadcastWaves.All(wave => wave.enabled),
                "clicking the wall broadcaster starts visible waves and plays sound from the dish without teleporting the hunter");
            ToggleBridgeGate();
            Require(!CanStand(BridgeHatch, PlayerRadius), "defense hatch physically closes");
            UpdateGameAudio();
            Require(!doors[BridgeGate].LastSoundOpen, "the hatch motion triggers its closing cue");
            SelectMonitor(1);
            ClickMonitoredBroadcast();
            Require(broadcastFeed == 1, "a later command can move a broadcast to a different monitored room");
            for (int i = 0; i < 500 && !broadcastArrived; i++) AdvanceIntrusion(.05f);
            Require(broadcastArrived && Near(cargoHunter.Position, feeds[1].Speaker, BroadcastArrivalRadius)
                && cargoHunter.Root.gameObject.activeSelf, "the hunter navigates to the speaker in the newly selected room");
            Vector2 arrival = cargoHunter.Position;
            AdvanceIntrusion(.75f);
            Require(broadcastFeed == 1 && !Near(cargoHunter.Position, arrival, .2f)
                && Near(cargoHunter.Position, feeds[1].Speaker, BroadcastPaceRadius), "the hunter takes a short pacing leg at the active speaker");
            AdvanceIntrusion(11.45f);
            Require(broadcastFeed == 0 && !doors[BridgeGate].Open,
                "the broadcast ends after the hunter paces and the defense hatch remains locked");
            ToggleBridgeGate();
            UpdateGameAudio();
            Require(doors[BridgeGate].LastSoundOpen, "manually reopening the hatch triggers its opening cue");
            for (int i = 0; i < CircuitCount; i++)
                if (((powerMask ^ powerAnswer) & 1 << i) != 0) AdjustPuzzle(i);
            SendConfiguration();
            SwitchRole();
            ConfirmForCheck();
            Require(step == Step.Authorization && puzzlePassed && puzzleResultStep == Step.Power && clock < puzzleResultUntil,
                "valid power routing restores power and shows pass feedback");
            WalkTo(markers[4].Position);
            CompleteAuthorizationForCheck();
            WalkTo(markers[5].Position);
            Interact();
            Require(labRequested && !BridgeAlarm, "the sample request does not trigger a scripted hunt");
            Require(CanRecoverSample(labActive) && CanIsolateSample(labLeak)
                && Enumerable.Range(0, ChannelCount).Count(CanRecoverSample) == 1
                && Enumerable.Range(0, ChannelCount).Count(CanIsolateSample) == 1,
                "instrument readings identify a unique recovery channel and a leak channel");
            SwitchRole();
            AdjustPuzzle(labLeak);
            AdjustPuzzle(labActive);
            SendConfiguration();
            SwitchRole();
            byte beforeLabFault = faultNumber;
            ConfirmForCheck();
            VerifyPuzzleFault(beforeLabFault);
            Require(step == Step.Isolation && !labSent && labIssueMask == 3, "lab terminal identifies both wrong operations");
            SwitchRole();
            ChooseLabChannel(0, labActive);
            ChooseLabChannel(1, labLeak);
            SendConfiguration();
            SwitchRole();
            if (!AtPuzzleTerminal)
            {
                // Return to the lab along the unlocked cargo and power route.
                WalkTo(markers[1].Position);
                WalkTo(markers[3].Position);
                WalkTo(markers[4].Position);
                WalkTo(markers[5].Position);
            }
            ConfirmForCheck();
            Require(step == Step.Evacuation && !doors["A-F"].Open && puzzlePassed && puzzleResultStep == Step.Isolation
                && clock < puzzleResultUntil, "passing isolation clears the evacuation interlock before launch is started");
            UpdateWorld(.4f);
            WalkTo(new Vector2(39, 10));
            WalkTo(new Vector2(39, 26));
            WalkTo(new Vector2(40.2f, 31.3f));
            Interact();
            Require(AtLogisticsClonePod, "the logistics clone pod is reachable from the lab by returning through cargo");
            SwitchRole();
            HandleConsole(4);
            Require(step == Step.Launch && countdown > 0, "control starts evacuation");
            UpdateWorld(.4f);
            WalkTo(new Vector2(8, 30.8f));
            Interact();
            Require(step == Step.Launch, "one crew member cannot launch alone");
            SwitchRole();
            WalkTo(new Vector2(8, 30.5f));
            Interact();
            Require(step == Step.Escaped, "both crew members reach F and launch");
            FrameCamera();
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            Application.Quit(3);
            yield break;
        }

        yield return null;
        if (previewPath != null) CaptureMapView(Path.Combine(previewPath, "撤离成功.png"));
        yield return new WaitForSecondsRealtime(.35f);
        try
        {
            Restart();
            SwitchRole();
            WalkTo(bridge);
            Interact();
            step = Step.Cargo;
            doors[BridgeGate].Open = true;
            doors["C-Main"].Open = true;
            UpdateWorld(.4f);
            GenerateForCheck();
            ToggleBridgeGate();
            ResetHunter(cargoHunter, new Vector2(8.75f, 15.4f), Vector2.down);
            EmitFault(FaultSite.BridgeTerminal, control.Position);
            for (int i = 0; i < 1100 && incursion != Incursion.AtHatch; i++) AdvanceIntrusion(.05f);
            Require(incursion == Incursion.AtHatch, "a bridge fault leads the hunter to the closed hatch");
            AdvanceIntrusion(2);
            Require(!doors[BridgeGate].Open && incursion == Incursion.AtHatch
                && bridgeGateIntegrity == GateFullIntegrity - GateImpactDamage && controlHp == 3,
                "each windup lands one hit and damages the gate while it still blocks the hunter");
            UpdateGameAudio();
            Require(heardGateImpact == gateImpactNumber && gateImpactMotion > 0, "gate strikes trigger spatial impact feedback");
            TickBridgeGateRepair(GateRepairDuration, true);
            Require(gateRepairProgress == 0 && bridgeGateIntegrity < GateFullIntegrity, "repair from the bridge console is out of range");
            LeaveDevice();
            WalkTo(BridgeHatch - Vector2.up * 1.2f);
            Require(CanRepairBridgeGate, "the operator can reach the repair point on the inner side of the hatch");
            TickBridgeGateRepair(.8f, true);
            TickBridgeGateRepair(.1f, false);
            Require(gateRepairProgress == 0 && bridgeGateIntegrity < GateFullIntegrity, "releasing the repair key clears the unfinished repair");
            TickBridgeGateRepair(GateRepairDuration, true);
            Require(bridgeGateIntegrity == GateFullIntegrity && !doors[BridgeGate].Open, "holding repair restores the damaged hatch");
            WalkTo(bridge);
            Interact();
            for (int i = 0; i < 700 && !BridgeGateBroken; i++) AdvanceIntrusion(.05f);
            AdvanceIntrusion(.35f);
            Require(BridgeGateBroken && doors[BridgeGate].Open && CanStand(BridgeHatch, HunterRadius),
                "ignored attacks break the hatch and clear its collision");
            ToggleBridgeGate();
            Require(doors[BridgeGate].Open, "a destroyed hatch cannot be locked from the console");
            Require(incursion == Incursion.Quiet, "breaking the hatch returns to normal threat detection");

            roomMode = RoomMode.Practice;
            Restart();
            SwitchRole();
            WalkTo(bridge);
            AimPreview(control, ReaderPosition, ReaderHeight);
            InteractFromView();
            Require(Tactical && step == Step.Wiring, "solo console login starts the field objective");
            HandleConsole(1);
            Require(MonitorView, "solo practice can view the bridge monitors");
            GenerateForCheck();
            InteractFromView();
            Vector2 desk = control.Position;
            if (CanLook) MoveNetworkActor(control, Vector2.down, false, .08f);
            Require(!DeviceOpen && CanLook && control.Position != desk, "solo operator can leave the console and move immediately");
            SwitchRole();
            Require(MissionDetail().Contains("C 货舱"), "solo field crew sees the cargo terminal objective after switching roles");
            WalkTo(markers[1].Position);
            AimPreview(field, Equipment[1], 1.05f);
            InteractFromView();
            Require(UsingFieldTerminal && PuzzlePanelVisible, "solo field crew can read the cargo terminal");
            SwitchRole();
            WalkTo(bridge);
            AimPreview(control, ReaderPosition, ReaderHeight);
            InteractFromView();
            Require(Tactical && PuzzlePanelVisible, "solo operator can configure the field puzzle");
            for (int i = 0; i < cableOutputs.Length; i++) ChooseCablePort(i, RequiredPort(i));
            AdjustPuzzle(1);
            SendConfiguration();
            SwitchRole();
            Require(UsingFieldTerminal && wiringSent, "changing roles preserves the open field terminal and submission");
            InteractFromView();
            Require(step == Step.Wiring && cableIssueMask == 2, "solo verification reports the incorrect connection");
            SwitchRole();
            Require(Tactical, "the operator stays at the console across role switches");
            ChooseCablePort(1, RequiredPort(1));
            SendConfiguration();
            SwitchRole();
            InteractFromView();
            Require(step == Step.Cargo && doors["C-Main"].Open, "solo operator and field crew solve the cargo puzzle in sequence");
            UpdateWorld(.4f);
            WalkTo(markers[2].Position);
            AimPreview(field, Equipment[2], .82f);
            InteractFromView();
            PullModuleForCheck(ModuleSlideLegTime);
            Require(step == Step.Cargo && ModuleStopsPassed == 1, "solo role switching fixes the first rail checkpoint");
            byte beforeInterruptedPickup = faultNumber;
            TickModulePickup(.5f, true);
            float pausedTravel = modulePickupProgress;
            float pausedOffset = moduleRailOffset, pausedDrift = moduleRailDrift;
            TickModulePickup(.5f, false);
            Require(Mathf.Abs(pausedDrift) >= MinModuleRailDrift && moduleRailDrift == pausedDrift && moduleRailOffset == pausedOffset
                && modulePickupProgress == pausedTravel, "releasing E keeps the drift, offset and progress at the cabinet");
            Vector2 atCabinet = field.Position;
            field.Position += Vector2.up * 4;
            TickModulePickup(.05f, false);
            UpdateGameAudio();
            Require(ModuleStopsPassed == 1 && modulePickupProgress == ModuleSlideLegTime && moduleRailOffset == 0 && moduleRailDrift == 0
                && !puzzlePassed && puzzleResultStep == Step.Cargo && puzzleResultDetail.Contains("外勤撤离")
                && playedPuzzleResult == puzzleResultNumber && faultNumber == beforeInterruptedPickup,
                "leaving the cabinet retains the latest rail checkpoint without emitting a ship fault");
            field.Position = atCabinet;
            PullModuleForCheck(ModuleSlideTime);
            Require(step == Step.Power, "solo role switching completes rail extraction after returning to the cabinet");
            WalkTo(markers[3].Position);
            AimPreview(field, Equipment[3], 1.05f);
            InteractFromView();
            InteractFromView();
            SwitchRole();
            for (int i = 0; i < CircuitCount; i++)
                if ((powerAnswer & 1 << i) != 0) AdjustPuzzle(i);
            SendConfiguration();
            SwitchRole();
            InteractFromView();
            Require(step == Step.Authorization, "solo verification restores power without a simultaneous key hold");
            WalkTo(markers[4].Position);
            CompleteAuthorizationForCheck();
            WalkTo(markers[5].Position);
            AimPreview(field, Equipment[5], SampleIsolationAimHeight);
            InteractFromView();
            SwitchRole();
            ChooseLabChannel(0, labActive);
            ChooseLabChannel(1, labLeak);
            SendConfiguration();
            SwitchRole();
            InteractFromView();
            Require(step == Step.Evacuation && !doors["A-F"].Open, "solo verification completes the lab puzzle and clears the escape interlock");
            UpdateWorld(.4f);
            SwitchRole();
            HandleConsole(4);
            UpdateWorld(.4f);
            WalkTo(new Vector2(8, 30.5f));
            SwitchRole();
            WalkTo(new Vector2(8, 30.8f));
            AimPreview(field, Equipment[7], 1.05f);
            InteractFromView();
            Require(step == Step.Escaped, "solo role switching completes the full evacuation");
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            Application.Quit(3);
            yield break;
        }
        Debug.Log("ECHO PLAYTHROUGH PASS");
        Application.Quit(0);
    }

    private void VerifyCargoRacks(string previewPath)
    {
        foreach (string side in new[] { "北", "南" })
        {
            Transform rack = deckProps.Find($"货舱{side}侧货柜");
            var renderer = rack.GetComponent<MeshRenderer>();
            Bounds bounds = renderer.bounds;
            var position = new Vector2(rack.position.x, -rack.position.z);
            Vector2 approach = Vector2.up * 1.4f;
            Require(rack.GetComponent<MeshFilter>().sharedMesh == artwork["CargoRack"]
                && renderer.sharedMaterial.mainTexture != null && (bounds.size - CargoRackDimensions).sqrMagnitude < .0001f
                && bounds.min.y > -.01f && bounds.max.y > EyeHeight
                && CanStand(position - approach, PlayerRadius) && CanStand(position + approach, PlayerRadius)
                && !ClearRay(position - approach, position + approach), $"the {side} cargo rack is textured, reaches above eye height and blocks sight");
        }
        Require(ClearRay(new Vector2(28.4f, 13.2f), new Vector2(28.4f, 21.6f), HunterRadius),
            "the hunter retains a route around the cargo racks");
        if (previewPath == null) return;
        Vector3 eye = World(new Vector2(28.9f, 17.55f), 1.71f);
        camera3D.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(World(new Vector2(25, 14.65f), 1.03f) - eye));
        camera3D.fieldOfView = 53;
        CaptureMapView(Path.Combine(previewPath, "货运柜-实机.png"), 1200, 675);
        FrameCamera();
    }

    private void VerifyContainmentPods(string previewPath)
    {
        foreach (string id in new[] { "A", "B" })
        {
            Transform pod = deckProps.Find("实验区收容舱 " + id);
            var position = new Vector2(pod.position.x, -pod.position.z);
            Bounds bounds = pod.GetComponent<MeshRenderer>().bounds;
            Require(roomBounds[6].Contains(new Vector2(bounds.min.x, -bounds.max.z))
                && roomBounds[6].Contains(new Vector2(bounds.max.x, -bounds.min.z))
                && Mathf.Abs(bounds.size.z - 4f) < .01f && !CanStand(position, PlayerRadius)
                && pod.GetComponent<MeshFilter>().sharedMesh == artwork["ContainmentPod" + id]
                && pod.GetComponent<MeshRenderer>().sharedMaterial.mainTexture != null,
                $"lab containment pod {id} uses its textured mesh and blocks movement");
        }
        Require(CanStand(new Vector2(57.3f, 15.65f), HunterRadius) && CanStand(new Vector2(57.3f, 20.35f), HunterRadius),
            "the walking aisle remains clear alongside both enlarged pods");
        if (previewPath == null) return;
        Vector3 eye = World(new Vector2(61.55f, 18.25f), 1.88f);
        camera3D.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(World(new Vector2(55.4f, 18), 1.02f) - eye));
        camera3D.fieldOfView = 59;
        CaptureMapView(Path.Combine(previewPath, "实验区收容器皿.png"), 1200, 675);
        FrameCamera();
    }

    private void VerifyFlashlightStability()
    {
        RoomMode previousMode = roomMode;
        bool previousReady = roomReady;
        roomMode = RoomMode.Guest;
        roomReady = true;
        role = 1;
        FrameCamera(1f / 60);
        control.Position += new Vector2(.38f, -.12f);
        PlaceActor(control, Vector2.right, 1f / 60);
        FrameCamera(1f / 60);
        Transform light = control.ShoulderLamp.transform;
        Vector3 camera = camera3D.transform.position, shoulder = light.position;
        Require(Vector3.Distance(camera, World(control.Position, EyeHeight)) > .10f, "the guest flashlight fixture begins with a smoothed view");
        FrameCamera();
        Require(Vector3.Distance(camera3D.transform.position, camera) < .001f && Vector3.Distance(light.position, shoulder) < .001f,
            $"an immediate camera refresh preserves the guest flashlight pose (view shifted {Vector3.Distance(camera3D.transform.position, camera):F3} m)");
        control.Root.Rotate(0, 100, 0);
        Require(Vector3.Distance(light.position, shoulder) < .001f, "crew body rotation no longer drags the spotlight");
        control.Pitch = 75;
        control.Yaw = 217;
        FrameCamera(1f / 60);
        Require(Vector3.Angle(light.forward, camera3D.transform.forward) < .1f, "the light follows steep aim without a separate pitch limit");
        control.Position += new Vector2(4, 0);
        PlaceActor(control, Vector2.zero, 0);
        FrameCamera(1f / 60);
        Require(Vector3.Distance(camera3D.transform.position, World(control.Position, EyeHeight)) < .001f
            && Vector3.Distance(light.position, camera3D.transform.position + Quaternion.Euler(0, control.Yaw, 0)
                * new Vector3(.25f, -.23f, .12f)) < .001f,
            "after a genuine position jump the flashlight and camera land together");
        roomMode = previousMode;
        roomReady = previousReady;
        Restart();
    }

    private void VerifyLogistics()
    {
        Require(!doors.ContainsKey("G-E") && !CanStand(new Vector2(60, 26), PlayerRadius)
            && !CanStand(new Vector2(55, 32), PlayerRadius)
            && solid.Any(wall => wall.Contains(new Vector2(59.5f, 23)))
            && solid.Any(wall => wall.Contains(new Vector2(50, 31.5f))),
            "both segments of the former logistics-to-lab corridor are gone and both entrances are bulkheads");

        Require(health == 2 && controlHp == 3, "field starts with two health and the operator starts with three");
        var oldClonePod = new Vector2(5.7f, 20f);
        Transform activePod = deckProps.Find("外勤复活克隆舱");
        Bounds activeBounds = activePod.GetComponent<MeshRenderer>().bounds;
        Require(activePod != null && activePod.GetComponent<MeshFilter>().sharedMesh == artwork["ClonePod"]
            && activePod.GetComponent<MeshRenderer>().sharedMaterial.mainTexture != null
            && activePod.position == World(LogisticsClonePod)
            && activeBounds.size.x >= artwork["CrewSuit"].bounds.size.y + .40f
            && Mathf.Abs(activeBounds.size.y - ClonePodDimensions.y) < .001f
            && solid.Any(rect => Near(rect.center, LogisticsClonePod, .001f)
                && Near(rect.size, new Vector2(activeBounds.size.x, activeBounds.size.z), .001f))
            && CanStand(oldClonePod, PlayerRadius) && !CanStand(LogisticsClonePod, PlayerRadius)
            && CanStand(LogisticsSpawn, PlayerRadius),
            "the textured clone pod occupies the active respawn point with a clear exit");
        Transform sparePod = deckProps.Find("备用克隆舱");
        Vector3 spareSize = sparePod.GetComponent<MeshRenderer>().bounds.size;
        Require(sparePod.GetComponent<MeshFilter>().sharedMesh == activePod.GetComponent<MeshFilter>().sharedMesh
            && sparePod.GetComponent<MeshRenderer>().sharedMaterial == activePod.GetComponent<MeshRenderer>().sharedMaterial
            && sparePod.position == World(LogisticsSparePod)
            && solid.Any(rect => Near(rect.center, LogisticsSparePod, .001f)
                && Near(rect.size, new Vector2(spareSize.x, spareSize.z), .001f))
            && CanStand(LogisticsSparePod + Vector2.down * 1.25f, PlayerRadius)
            && CanStand(LogisticsSparePod + Vector2.up * 1.25f, PlayerRadius),
            "the spare pod uses the same textured model and leaves walkable space on both sides");
        energy = LogisticsCloneCost;
        health = 1;
        DamageActor(field);
        Require(failed && energy == LogisticsCloneCost, "cloning is offline before cargo access and does not spend energy");
        Restart();
        step = Step.Cargo;
        field.Position = LogisticsSpawn;
        AimPreview(field, LogisticsClonePod, ClonePodInteractHeight);
        energy = LogisticsCloneCost;
        InteractFromView();
        Require(energy == LogisticsCloneCost && tone.Contains("自动克隆"), "the pod shows the automatic cloning cost without spending power");
        foreach (Vector2 end in new[] { Vector2.left, Vector2.right })
        {
            field.Position = LogisticsClonePod + end * (ClonePodDimensions.z / 2 + PlayerRadius + .06f);
            Require(CanStand(field.Position, PlayerRadius) && AtLogisticsClonePod, "both ends of the larger pod are accessible");
        }
        field.Position = LogisticsSparePod + Vector2.down * 1.25f;
        Require(!AtLogisticsClonePod, "the spare pod does not add another respawn interact point");

        field.Position = new Vector2(48.6f, 32.4f);
        AimPreview(field, LogisticsCharger, 1.20f);
        charges = 2;
        energy = 0;
        InteractFromView();
        Require(charges == 2 && energy == 0, "the logistics charger requires ship power");
        energy = 2;
        InteractFromView();
        InteractFromView();
        Require(charges == FieldMaxCharges && energy == 1, "the charger refills the field stun device with one energy and does not charge when full");

        step = Step.Authorization;
        moduleInstalled = true;
        charges = 1;
        energy = LogisticsCloneCost;
        health = 1;
        DamageActor(field);
        Require(!failed && field.Position == LogisticsSpawn && CanStand(LogisticsSpawn, PlayerRadius) && energy == 0 && health == FieldMaxHealth
            && charges == 1 && moduleInstalled && step == Step.Authorization,
            "exactly two energy respawns the field crew in E with full health, mission progress and remaining charges intact");
        energy = LogisticsCloneCost - 1;
        health = 1;
        DamageActor(field);
        Require(failed && energy == LogisticsCloneCost - 1, "insufficient clone power ends the run without spending the remaining energy");
    }

    private void VerifyReviewedProps()
    {
        Require(storedModule.GetComponent<MeshFilter>().sharedMesh == artwork["PowerModule"]
            && mountedModule.GetComponent<MeshFilter>().sharedMesh == artwork["PowerModule"]
            && Mathf.Abs(storedModule.GetComponent<Renderer>().bounds.min.y - CargoModuleHeight) < .001f
            && Mathf.Abs(mountedModule.GetComponent<Renderer>().bounds.min.y - InstalledModuleHeight) < .001f,
            "the same power module sits on both the C extraction rail and the D socket");
        VerifyModuleHardware();
        Bounds socket = transform.Find("配电终端模块槽").GetComponentInChildren<MeshRenderer>().bounds;
        Bounds terminal = deckProps.Find("动力区配电终端").GetComponent<Renderer>().bounds;
        Require(socket.Intersects(terminal) && socket.min.y < InstalledModuleHeight && socket.max.y >= InstalledModuleHeight,
            "the D mounting flange reaches the terminal and supports the installed module");
        foreach (string label in new[] { "舰长授权面板底座", "刷卡器落地支架" })
        {
            MeshRenderer mount = deckProps.Find(label).GetComponentInChildren<MeshRenderer>();
            Require(Mathf.Abs(mount.bounds.min.y) < .003f && mount.sharedMaterials.All(mat => mat.name.StartsWith("IS_")),
                label + " is grounded and uses the shared equipment finishes");
        }
        Transform panel = deckProps.Find("实验区隔离台/六槽操作面");
        Bounds bounds = panel.GetComponent<Renderer>().bounds;
        var stand = panel.parent.Find("Blender落地底座").GetComponentInChildren<MeshRenderer>();
        Require(stand.sharedMaterials.Length == 7 && stand.sharedMaterials.All(mat => mat.name.StartsWith("IS_"))
            && Mathf.Abs(stand.bounds.min.y) < .003f && Mathf.Abs(stand.bounds.max.y - bounds.min.y) < .003f
            && stand.bounds.size.x <= bounds.size.x + .001f && stand.bounds.size.z <= bounds.size.z + .001f,
            "the Blender stand sits on the deck and meets the console top inside its collision footprint");
        Require(panel.GetComponent<MeshFilter>().sharedMesh == artwork["SampleIsolation"]
            && Mathf.Abs(bounds.min.y - SampleStandHeight) < .001f
            && Mathf.Abs(bounds.max.y - (SampleStandHeight + SampleIsolationDimensions.y)) < .001f
            && SampleIsolationAimHeight > bounds.min.y && SampleIsolationAimHeight < bounds.max.y
            && CanStand(markers[(int)Step.Isolation].Position, PlayerRadius),
            "the G sample panel sits on its raised stand with a reachable interaction point");
    }

    private void VerifyModuleHardware()
    {
        Transform fixedRail = transform.Find("货柜固定导轨");
        Vector3 fixedStart = fixedRail.localPosition;
        Vector3 carriageStart = moduleRailCarriage.localPosition;
        Bounds fixedBounds = fixedRail.GetComponentInChildren<MeshRenderer>().bounds;
        foreach (float pull in new[] { 0f, 1f / 3f, 2f / 3f, 1f })
        {
            modulePickupProgress = ModuleSlideTime * pull;
            moduleRailOffset = .4f;
            UpdateWorld(0);
            Bounds movingBounds = moduleRailCarriage.GetComponentInChildren<MeshRenderer>().bounds;
            var moduleOffset = new Vector3(moduleRailOffset * CargoModuleLateralTravel, CargoModuleHeight - CargoRailBaseHeight, 0);
            Require(Vector3.Distance(moduleRailCarriage.localPosition, carriageStart + World(Vector2.up * (CargoRailTravel * pull))) < .001f
                && Vector3.Distance(storedModule.transform.localPosition, moduleRailCarriage.localPosition + moduleOffset) < .001f
                && Mathf.Abs(movingBounds.max.y - CargoModuleHeight) < .003f && fixedRail.localPosition == fixedStart
                && Mathf.Min(movingBounds.max.z, fixedBounds.max.z) - Mathf.Max(movingBounds.min.z, fixedBounds.min.z) > .09f,
                $"the module and carriage travel together with at least 9 cm of rail overlap at {pull:P0} travel");
        }
        modulePickupProgress = moduleRailOffset = 0;
        UpdateWorld(0);
    }

    private void PullModuleForCheck(float target)
    {
        for (int i = 0; i < 360 && modulePickupProgress < target; i++)
        {
            clock += .05f;
            if (moduleRailJammed && clock >= moduleNextAdjustment)
            {
                SwitchRole();
                AdjustModuleRail(moduleRailOffset < 0 ? 1 : -1);
                SwitchRole();
            }
            TickModulePickup(.05f, true);
        }
    }

    private void VerifyLatePatrolCoverage()
    {
        step = Step.Power;
        field.Position = control.Position = new Vector2(-20, -20);
        doors["C-Main"].Open = true;
        UpdateWorld(.4f);
        VerifyStaminaAndHidingLockers();
        ResetHunter(cargoHunter, new Vector2(34.5f, 17), Vector2.right);
        var goals = new HashSet<Vector2>();
        UnityEngine.Random.State randomState = UnityEngine.Random.state;
        UnityEngine.Random.InitState(711);
        try
        {
            doors["C-Main"].Open = doors["C-Side"].Open = false;
            for (int i = 0; i < 1700; i++)
            {
                MoveCreature(.05f);
                RequireClearHunterPose();
                if (cargoHunter.WanderUntil > 0) goals.Add(cargoHunter.WanderGoal);
                if (cargoHunter.Position.x < 30) throw new InvalidOperationException("Wandering crossed closed cargo doors.");
            }
        }
        finally { UnityEngine.Random.state = randomState; }
        Require(goals.Count >= 4, "the hunter chooses multiple reachable wander goals behind closed cargo doors");
        doors["C-Main"].Open = true;
        UpdateWorld(.4f);
        foreach (Vector2 facing in new[] { Vector2.up, Vector2.down })
        {
            ResetHunter(cargoHunter, new Vector2(33.09f, 20.25f), facing);
            for (int i = 0; i < 340 && !Near(cargoHunter.Position, staging, .32f); i++)
                DriveHunter(cargoHunter, staging, 3.1f, .05f);
            Require(Near(cargoHunter.Position, staging, .32f),
                $"the hunter can leave the rear cargo terminal for the bridge route ({cargoHunter.Position}, {cargoHunter.Facing})");
        }

        Vector2 rearCargo = new Vector2(34.6f, 17);
        foreach (Vector2 corner in new[] { new Vector2(28.22f, 20.95f), new Vector2(27.71f, 16) })
        {
            ResetHunter(cargoHunter, corner, Vector2.down);
            RequireClearHunterPose();
            for (int i = 0; i < 300 && !Near(cargoHunter.Position, rearCargo, .35f); i++)
            {
                DriveHunter(cargoHunter, rearCargo, 2.45f, .05f);
                RequireClearHunterPose();
            }
            Require(Near(cargoHunter.Position, rearCargo, .35f), $"the hunter slides out from the rack corner at {corner}");
        }
    }

    private void VerifyQuadrupedHunter()
    {
        SelectHunterForm(cargoHunter, HunterForm.Quadruped);
        ResetHunter(cargoHunter, new Vector2(34.6f, 17), Vector2.left);
        var skin = cargoHunter.Visual.Skin;
        Require(skin.gameObject.activeSelf && !cargoHunter.Faceless.Skin.gameObject.activeSelf
            && skin.sharedMesh == artwork[QuadrupedModel] && cargoHunter.Bones.Length == 15
            && cargoHunter.Speaker.transform.parent == cargoHunter.Quadruped.Head,
            "one quadruped rig, renderer and voice source replace the faceless form");
        Require(TryCameraPulseHit(cargoHunter.Position + Vector2.left * 2.1f, out _),
            "the turret can hit the quadruped at the end of its longer silhouette");
        UpdateHunterModel(cargoHunter, true, 0);
        var baked = new Mesh();
        skin.BakeMesh(baked);
        Vector3[] idle = baked.vertices;
        cargoHunter.Speed = 2;
        cargoHunter.AttackAge = AttackContact;
        UpdateHunterModel(cargoHunter, true, .17f);
        skin.BakeMesh(baked);
        Require(cargoHunter.Motion > .9f && cargoHunter.Gait > .1f
            && baked.vertices.Where((vertex, i) => (vertex - idle[i]).sqrMagnitude > .001f).Count() > 300,
            "the restored quadruped steps and deforms during a claw strike");
        Destroy(baked);
        SelectHunterForm(cargoHunter, HunterForm.Faceless);
        Require(cargoHunter.Faceless.Skin.gameObject.activeSelf && !skin.gameObject.activeSelf
            && cargoHunter.Speaker.transform.parent == cargoHunter.Faceless.Head,
            "switching rounds leaves one humanoid renderer and relocates the voice source");
        ResetHunter(cargoHunter, HunterSpawn, Vector2.left);
    }

    private void VerifyHunter(string previewPath)
    {
        VerifyQuadrupedHunter();
        var cargoSkin = cargoHunter.Visual.Skin;
        Require(cargoSkin.sharedMesh == artwork[HunterModel]
            && cargoSkin.bones.Length == 23 && hunterArtMaterial.mainTexture != null
            && Mathf.Abs(cargoSkin.sharedMesh.bounds.size.y - 2.47f) < .03f,
            "the tall faceless hunter uses its textured biped mesh and baked 23-bone rig");
        var pose = new Mesh();
        UpdateHunterModel(cargoHunter, true, 0);
        cargoSkin.BakeMesh(pose);
        Vector3[] idleVertices = pose.vertices;
        cargoHunter.Speed = 2;
        UpdateHunterModel(cargoHunter, true, .14f);
        cargoSkin.BakeMesh(pose);
        Vector3[] walkingVertices = pose.vertices;
        Require(walkingVertices.Where((vertex, i) => (vertex - idleVertices[i]).sqrMagnitude > .001f).Count() > 300
            && idleVertices.Min(vertex => vertex.y) > -.04f && walkingVertices.Min(vertex => vertex.y) > -.06f,
            "the sampled first walk loop deforms the biped skin and keeps it above the deck");
        Require(hunterRig.Walk.StrideLength > 2.38f && hunterRig.Chase.StrideLength > 2.95f,
            "the humanoid covers more ground per patrol and chase cycle");
        Transform rightHand = cargoHunter.Bones.Single(bone => bone.name == "Hand.R");
        Transform leftFoot = cargoHunter.Bones.Single(bone => bone.name == "Foot.L");
        cargoHunter.Speed = 0;
        cargoHunter.AttackAge = ClawRelease;
        UpdateHunterModel(cargoHunter, true, .12f);
        Vector3 raisedHand = rightHand.position;
        Vector3 bracedFoot = leftFoot.position;
        cargoHunter.AttackAge = AttackContact;
        UpdateHunterModel(cargoHunter, true, .12f);
        cargoSkin.BakeMesh(pose);
        Require(pose.vertices.Where((vertex, i) => (vertex - walkingVertices[i]).sqrMagnitude > .01f).Count() > 300,
            "the contact pose deforms the skin for the claw strike");
        Vector3 handSweep = cargoHunter.Root.InverseTransformVector(rightHand.position - raisedHand);
        Require(handSweep.z > .55f && cargoHunter.Root.InverseTransformPoint(raisedHand).x < -.65f
            && Vector3.Distance(bracedFoot, leftFoot.position) < .01f,
            "the wide rake winds up to the side and sweeps forward with the stationary feet planted");
        cargoHunter.Speed = 2;
        cargoHunter.Motion = 1;
        cargoHunter.Gait = .33f;
        cargoHunter.AttackAge = AttackDuration;
        UpdateHunterModel(cargoHunter, true, 0);
        Vector3 walkingFoot = leftFoot.position, walkingHand = rightHand.position;
        cargoHunter.AttackAge = AttackContact;
        UpdateHunterModel(cargoHunter, true, 0);
        Require(Vector3.Distance(walkingFoot, leftFoot.position) < .001f && Vector3.Distance(walkingHand, rightHand.position) > .35f,
            "the attack changes the upper body without overriding the lower-body gait");
        UpdateHunterModel(cargoHunter, true, .17f);
        Require(Vector3.Distance(walkingFoot, leftFoot.position) > .04f && cargoHunter.Gait > .33f,
            "the walking feet keep stepping during a claw attack");
        cargoHunter.Speed = 0;
        cargoHunter.AttackAge = AttackDuration;
        Destroy(pose);

        UpdateHunterMusic(HunterMusicFadeIn);
        Require(hunterMusic.volume == 0 && hunterMusic.loop, "patrol is silent and the pursuit score is loopable");
        cargoHunter.Target = field;
        UpdateHunterMusic(HunterMusicFadeIn * .5f);
        Require(Mathf.Approximately(hunterMusic.volume, HunterMusicVolume * .5f), "detecting the field player fades the score in");
        UpdateHunterMusic(HunterMusicFadeIn * .5f);
        Require(Mathf.Approximately(hunterMusic.volume, HunterMusicVolume), "the pursuit score reaches its intended level");
        cargoHunter.Target = null;
        UpdateHunterMusic(HunterMusicFadeOut * .5f);
        Require(Mathf.Approximately(hunterMusic.volume, HunterMusicVolume * .5f), "losing the target fades the score out");
        cargoHunter.Target = control;
        UpdateHunterMusic(HunterMusicFadeIn * .25f);
        Require(hunterMusic.volume > HunterMusicVolume * .5f && hunterMusic.volume < HunterMusicVolume,
            "reacquiring a player reverses the fade from the existing level");
        cargoHunter.Target = null;
        UpdateHunterMusic(HunterMusicFadeOut);
        Require(hunterMusic.volume == 0, "the pursuit score clears after the fade out");

        field.Position = new Vector2(40, 31);
        control.Position = new Vector2(9.2f, 18);
        ResetHunter(cargoHunter, new Vector2(8, 18), Vector2.left);
        Require(!EngageHunter(cargoHunter, .05f, 3, 2) && cargoHunter.Target == null,
            "a silent operator behind the hunter is not detected at melee distance");
        RecordMovementNoise(control, 0, true);
        Require(!HunterHears(cargoHunter, control), "stationary sprint input does not alert the hunter");
        RecordMovementNoise(control, 1, true);
        Require(HunterHears(cargoHunter, control), "the hunter detects sprinting at the original spacing");
        Require(EngageHunter(cargoHunter, .05f, 3, 2) && cargoHunter.Target == control,
            "a moving operator can be heard from outside the view cone");
        control.FootstepRange = 0;
        RecordMovementNoise(control, .36f, true);
        Require(control.FootstepRange == 0, "the hunter receives one alert per noise interval");
        UpdateHunterAudio(cargoHunter);
        float nextRoar = cargoHunter.NextRoarTime;
        UpdateHunterAudio(cargoHunter);
        Require(cargoHunter.WasPursuing && nextRoar > Time.unscaledTime && cargoHunter.NextRoarTime == nextRoar,
            "a hunter roars on acquiring a target and does not repeat on every frame");
        control.FootstepRange = 0;
        Vector2 lastContact = cargoHunter.LastContact;
        control.Position = new Vector2(9.5f, 18);
        EngageHunter(cargoHunter, .05f, 3, 2);
        Require(cargoHunter.LastContact == lastContact,
            "a silent unseen player moving behind the hunter does not update their last known position");

        ResetHunter(cargoHunter, new Vector2(9, 11.95f), Vector2.up);
        control.Position = new Vector2(8.55f, 14.12f);
        var gate = doors[BridgeGate];
        gate.Open = false;
        control.FootstepRange = 7.5f;
        Require(!HunterSees(cargoHunter, control) && !HunterHears(cargoHunter, control),
            "a sealed bridge hatch blocks both sight and footsteps");
        Require(!CanStand(new Vector2(15, 7), PlayerRadius) && !CanStand(new Vector2(20, 7), PlayerRadius)
            && !CanStand(new Vector2(23, 11), PlayerRadius), "the old bridge-to-cargo link is sealed at both ends");
        Require(solid.Any(wall => wall.Contains(new Vector2(15, 6))) && solid.Any(wall => wall.Contains(new Vector2(22, 11))),
            "both ends have bulkhead collision imported from the revised deck model");
        gate.Open = true;
        Require(HunterSees(cargoHunter, control) && CanStand(BridgeHatch, HunterRadius),
            "the rest-area hatch admits the enlarged monster and has clear sight when open");

        control.FootstepRange = 0;
        ResetHunter(cargoHunter, new Vector2(8, 18), Vector2.right);
        control.Position = new Vector2(9.65f, 18);
        EngageHunter(cargoHunter, .05f, 3, 2);
        Require(controlHp == 3, "the attack begins with a readable windup before applying damage");
        for (int i = 0; i < 9; i++)
        {
            control.Position += Vector2.right * .045f;
            EngageHunter(cargoHunter, .05f, 3, 2);
        }
        Require(role == 0 && controlHp == 2 && cargoHunter.Position.x > 8.45f && cargoHunter.Speed > 0
            && cargoHunter.AttackAge < AttackDuration, "the hunter advances and hits the retreating operator once while still moving");
        control.Position = new Vector2(40, 31);
        field.Position = new Vector2(9.2f, 18);
        role = 1;
        ResetHunter(cargoHunter, new Vector2(8, 18), Vector2.right);
        for (int i = 0; i < 10; i++) EngageHunter(cargoHunter, .05f, 3, 2);
        Require(health == FieldMaxHealth - 1, "the cargo hunter can also hit inactive field crew");
        ResetHunter(cargoHunter, new Vector2(8, 18), Vector2.right);
        EngageHunter(cargoHunter, .05f, 3, 2);
        field.Position = new Vector2(11, 18);
        for (int i = 0; i < 9; i++) EngageHunter(cargoHunter, .05f, 3, 2);
        Require(health == FieldMaxHealth - 1, "leaving attack range before contact makes the hunter miss");

        ResetHunter(cargoHunter, new Vector2(8, 18), Vector2.right);
        field.Position = new Vector2(9, 18);
        control.Position = new Vector2(9.6f, 18);
        Require(HunterSees(cargoHunter, field) && HunterSees(cargoHunter, control)
            && EngageHunter(cargoHunter, .05f, 3, 2) && cargoHunter.Target == field,
            "the nearer crew member takes priority when both are visible");

        if (previewPath != null) CaptureHunterReview(previewPath);
    }

    private void VerifyHunterPursuitContinuity()
    {
        Hunter hunter = cargoHunter;
        var start = new Vector2(8, 18);
        ResetHunter(hunter, start, Vector2.right);
        field.Position = new Vector2(10.5f, 18);
        control.Position = new Vector2(10.7f, 18);
        EngageHunter(hunter, .02f, 0, 2);
        Require(hunter.Target == field && HunterSees(hunter, control), "the closest visible player starts the chase");
        for (int i = 0; i < 12; i++)
        {
            control.Position.x = i % 2 == 0 ? 10.4f : 10.6f;
            EngageHunter(hunter, .02f, 0, 2);
            if (hunter.Target != field) throw new InvalidOperationException("Hunter switched between nearly equidistant crew.");
        }
        field.Position.x = 11.5f;
        control.Position.x = 10.4f;
        EngageHunter(hunter, .02f, 0, 2);
        Require(hunter.Target == control, "the hunter can still switch to a clearly closer visible player");

        Vector2 lastContact = hunter.LastContact;
        EmitFault(FaultSite.FieldTerminal, start - Vector2.right);
        control.Position = start - Vector2.right * .5f;
        field.Position = start - Vector2.right * 1.5f;
        field.FootstepRange = 3.5f;
        Require(!HunterSees(hunter, control) && !HunterSees(hunter, field) && HunterHears(hunter, field),
            "the current target disappears and another player makes one footstep outside the view cone");
        SimulateIntrusion(.05f);
        Require(hunter.Target == control && hunter.LastContact == lastContact && hunter.Position.x > start.x,
            "a new fault and an isolated footstep do not make the hunter abandon its last contact on losing sight");
        field.FootstepRange = 0;

        ResetHunter(hunter, start, Vector2.right);
        field.Position = new Vector2(9.5f, 18);
        control.Position = new Vector2(11, 18);
        EngageHunter(hunter, .02f, 0, 2);
        field.Position.x = 11.5f;
        control.Position.x = 9.25f;
        EngageHunter(hunter, .02f, 0, 2);
        Require(hunter.Target == field && hunter.SwingTarget == field && hunter.LastContact == field.Position,
            "the hunter stays committed to the same player through its swing and remembers the latest sighting");

        ResetHunter(hunter, new Vector2(13, 7.4f), Vector2.right);
        Vector2 openGoal = new Vector2(13.5f, 7.4f), blockedGoal = new Vector2(13.8f, 7.4f);
        DriveHunter(hunter, openGoal, 3.65f, .01f);
        Require(hunter.DirectPath && !HunterRouteClear(hunter.Position, blockedGoal),
            "a small shift at the bridge bulkhead closes a previously clear straight route");
        DriveHunter(hunter, blockedGoal, 3.65f, .01f);
        Require(!hunter.DirectPath && hunter.PathGoal == blockedGoal,
            "the hunter replans for a blocked moving goal before its normal route refresh");
        RequireClearHunterPose();
    }

    private void VerifyHunterCornerNavigation()
    {
        VerifyHunterFacesTravel();
        Vector2 openCorner = Vector2.zero;
        for (int z = 3; z < DeckDepth - 3 && openCorner == Vector2.zero; z++)
            for (int x = 3; x < DeckWidth - 3 && openCorner == Vector2.zero; x++)
                if (CanStand(new Vector2(x, z), 2.3f)) openCorner = new Vector2(x, z);
        var bend = new Queue<Vector2>();
        Require(openCorner != Vector2.zero && QueueHunterBend(bend, openCorner - Vector2.right * 2,
            openCorner, openCorner + Vector2.up * 2) && bend.Count == 4
            && !bend.Contains(openCorner) && bend.Any(p => p.x < openCorner.x && p.y > openCorner.y),
            "a right-angle grid junction becomes collision-checked diagonal arc segments");

        var wallSide = new Vector2(13.8f, 7.4f);
        Require(CanStand(wallSide, HunterRadius) && !HunterFits(wallSide, Vector2.right),
            "the long body needs more clearance than its center at the bridge bulkhead");
        ResetHunter(cargoHunter, new Vector2(13.5f, 7.4f), Vector2.right);
        var wallTarget = new Vector2(14.53f, 7.4f);
        for (int i = 0; i < 30; i++)
        {
            DriveHunter(cargoHunter, wallTarget, 3.65f, .05f);
            RequireClearHunterPose();
        }
        var corridor = new Vector2(9, 11.3f);
        for (int i = 0; i < 130 && !Near(cargoHunter.Position, corridor, .30f); i++)
        {
            DriveHunter(cargoHunter, corridor, 3.65f, .05f);
            RequireClearHunterPose();
        }
        Require(Near(cargoHunter.Position, corridor, .30f),
            $"hunter leaves the bridge corner and reaches the hatch corridor ({cargoHunter.Position})");

        Door gate = doors[BridgeGate];
        gate.Open = false;
        var restArea = new Vector2(8.6f, 16.1f);
        for (int i = 0; i < 40; i++) DriveHunter(cargoHunter, restArea, 3.65f, .05f);
        Require(cargoHunter.Position.y < BridgeHatch.y, "a closed hatch blocks the corner escape route");
        gate.Open = true;
        for (int i = 0; i < 130 && !Near(cargoHunter.Position, restArea, .33f); i++)
        {
            DriveHunter(cargoHunter, restArea, 3.65f, .05f);
            RequireClearHunterPose();
        }
        Require(Near(cargoHunter.Position, restArea, .33f),
            $"hunter replans through a reopened hatch without clipping the frame ({cargoHunter.Position})");
    }

    private void VerifyHunterFacesTravel()
    {
        // Find a real corner where the old circular clearance rejected a physically clear turn.
        for (int z = 10 * HunterGridScale; z < 25 * HunterGridScale; z++)
        for (int x = 3 * HunterGridScale; x < 41 * HunterGridScale; x++)
        {
            Vector2 start = new Vector2(x, z) / HunterGridScale;
            if (!CanStand(start, HunterRadius) || CanStand(start, HunterBodyOffset + HunterBodyRadius)) continue;
            for (int bearing = 0; bearing < 360; bearing += 45)
            {
                Vector2 direction = RotateDirection(Vector2.right, bearing);
                Vector2 facing = RotateDirection(direction, 135);
                Vector2 goal = start + direction * 1.5f;
                if (AlignBridgePassage(start, goal) != goal || !HunterFits(start, facing) || !HunterRouteClear(start, goal)
                    || !HunterTurnClear(start, facing, Vector2.SignedAngle(facing, direction))) continue;
                ResetHunter(cargoHunter, start, facing);
                for (int i = 0; i < 35 && !Near(cargoHunter.Position, goal, .15f); i++)
                {
                    DriveHunter(cargoHunter, goal, 2.05f, .05f);
                    RequireClearHunterPose();
                    if (cargoHunter.BackingUp) throw new InvalidOperationException("Hunter backed up despite a clear turn.");
                }
                Require(Near(cargoHunter.Position, goal, .15f) && Vector2.Dot(cargoHunter.Facing, direction) > .95f,
                    "the hunter turns to walk forward near a corner when the full turning sweep is clear");
                return;
            }
        }
        throw new InvalidOperationException("No corner fixture was found for the forward-turn check.");
    }

    private void RequireClearHunterPose()
    {
        if (!HunterFits(cargoHunter.Position, cargoHunter.Facing))
            throw new InvalidOperationException($"Hunter overlapped an obstacle at {cargoHunter.Position} facing {cargoHunter.Facing}.");
    }

    private void VerifyCargoRackApproach()
    {
        var failures = new List<string>();
        foreach (float x in new[] { 27.50f, 27.65f, 27.80f, 28.0f })
        foreach (float y in new[] { 12.85f, 13.18f, 13.46f, 13.68f })
        for (int angle = 0; angle < 360; angle += 45)
        {
            var source = new Vector2(x, y);
            Vector2 facing = RotateDirection(Vector2.right, angle);
            if (!HunterFits(source, facing)) continue;
            ResetHunter(cargoHunter, source, facing);
            for (int i = 0; i < 220 && !Near(cargoHunter.Position, staging, .18f); i++)
            {
                DriveHunter(cargoHunter, staging, 3.1f, .05f);
                RequireClearHunterPose();
            }
            if (!Near(cargoHunter.Position, staging, .18f))
                failures.Add($"{source} facing {angle} stopped at {cargoHunter.Position}");
        }
        Require(failures.Count == 0, "hunter routes from the north cargo rack corner to the bridge staging point. "
            + $"{failures.Count} stuck: " + string.Join("; ", failures.Take(8)));
    }

    private void VerifyCargoBroadcastApproach()
    {
        var failures = new List<string>();
        int approaches = 0;
        doors["C-Main"].Open = doors["C-Side"].Open = false;
        Vector2 speaker = feeds[1].Speaker;
        foreach (float dt in new[] { .05f, 1f / 60 })
        foreach (float x in new[] { 27.75f, 28f, 28.25f, 28.5f, 28.75f, 29f })
        foreach (float y in new[] { 19.25f, 19.75f, 20.25f, 20.75f, 21f, 21.5f, 22f })
        for (int angle = 0; angle < 360; angle += 45)
        {
            var start = new Vector2(x, y);
            Vector2 facing = RotateDirection(Vector2.right, angle);
            if (!HunterFits(start, facing)) continue;
            approaches++;
            ResetHunter(cargoHunter, start, facing);
            for (float elapsed = 0; elapsed < 9f && !Near(cargoHunter.Position, speaker, BroadcastArrivalRadius); elapsed += dt)
            {
                DriveHunter(cargoHunter, speaker, 3.4f, dt);
                RequireClearHunterPose();
            }
            if (!Near(cargoHunter.Position, speaker, BroadcastArrivalRadius))
                failures.Add($"{start} facing {angle} at {1 / dt:F0} Hz stopped at {cargoHunter.Position.ToString("F3")} facing {cargoHunter.Facing.ToString("F3")}");
        }
        Require(approaches > 0 && failures.Count == 0, $"hunter routes from the south cargo rack to the C-front broadcaster with the isolation doors shut. {failures.Count} stuck in {approaches} approaches. "
            + string.Join("; ", failures.Take(10)));
    }

    private void VerifyCargoNortheastPatrol()
    {
        step = Step.Power;
        incursion = Incursion.Quiet;
        field.Position = control.Position = new Vector2(-20, -20);
        doors["C-Main"].Open = doors["C-Side"].Open = false;
        Vector2 start = new Vector2(28.9f, 12.65f);
        ResetHunter(cargoHunter, start, Vector2.down);
        for (int i = 0; i < 460 && Near(cargoHunter.Position, start, 2f); i++)
        {
            MoveCreature(.05f);
            RequireClearHunterPose();
        }
        Require(!Near(cargoHunter.Position, start, 2f), "wandering leaves the northeast cargo corner with both doors shut");
    }

    private void VerifyStaminaAndHidingLockers()
    {
        ResetStamina(field);
        for (int i = 0; i < 94; i++)
        {
            // Reposition inside a clear section to test a continuous sprint without hitting a wall.
            field.Position = new Vector2(8, 18);
            field.Yaw = 90;
            MoveNetworkActor(field, Vector2.up, true, .05f);
        }
        Require(field.Exhausted && field.Stamina == 0, "continuous sprinting exhausts stamina");
        for (int i = 0; i < 50; i++) RecoverStamina(field, .05f);
        Require(!field.Exhausted && field.Stamina >= .30f, "after a rest, stamina recovers and sprinting unlocks");

        role = 0;
        ResetHidingLockers();
        foreach (HidingLocker cabinet in hidingLockers)
        {
            field.Position = cabinet.Exit;
            AimPreview(field, cabinet.Center, 1.45f);
            Require(NearbyHidingLocker() >= 0, $"the cabinet can be reached from its front ({cabinet.Center})");
            Require(TryUseHidingLocker() && cabinet.Open, "interact swings the cabinet door open");
            UpdateHidingLockers(.4f);
            Require(cabinet.Angle > 80
                && cabinet.LeftHinge.localRotation.eulerAngles.y > 250
                && cabinet.RightHinge.localRotation.eulerAngles.y < 105,
                "the two cabinet leaves swing outward in opposite directions");
            Require(TryUseHidingLocker() && field.HidingLocker >= 0 && !cabinet.Open,
                "the second interaction hides the crew member and shuts the door");
            UpdateHidingLockers(.4f);
            FrameCamera();
            Require(cabinet.Angle == 0 && cabinet.LeftHinge.localRotation == Quaternion.identity
                && cabinet.RightHinge.localRotation == Quaternion.identity
                && Vector3.Dot(camera3D.transform.forward, World(cabinet.Front)) > .99f
                && !field.ShoulderLamp.isActiveAndEnabled && control.ShoulderLamp.isActiveAndEnabled,
                "the hidden player faces outward with closed doors and the shoulder lamp off");
            VerifyHorizontalLockerSlit(cabinet);
            field.FootstepRange = 7.5f;
            Require(!HunterSees(cargoHunter, field) && !HunterHears(cargoHunter, field),
                "the hunter cannot acquire a hidden player through sight or footstep sound");
            Require(TryUseHidingLocker() && field.HidingLocker < 0 && field.Position == cabinet.Exit,
                "interact inside the cabinet returns the crew member to the aisle");
            FrameCamera();
            Require(field.ShoulderLamp.isActiveAndEnabled, "the shoulder lamp comes back on outside the locker");
        }
        ResetHidingLockers();
        field.Position = control.Position = new Vector2(-20, -20);
    }

    private void VerifyHorizontalLockerSlit(HidingLocker cabinet)
    {
        var linings = new[] { cabinet.LeftHinge.GetChild(1), cabinet.RightHinge.GetChild(1) };
        var colliders = linings.Select(lining =>
        {
            var shape = lining.gameObject.AddComponent<MeshCollider>();
            shape.sharedMesh = lining.GetComponent<MeshFilter>().sharedMesh;
            return shape;
        }).ToArray();
        Physics.SyncTransforms();
        Transform view = camera3D.transform;
        Vector3 center = view.position + view.right * .03f;
        bool Hits(Vector3 point) => colliders.Any(shape => shape.Raycast(new Ray(point, view.forward), out _, .75f));
        bool slit = !Hits(center) && !Hits(center - view.right * .06f)
            && Hits(center + Vector3.up * .075f) && Hits(center - Vector3.up * .075f);
        foreach (MeshCollider shape in colliders) Destroy(shape);
        Require(slit, "the locker opening is clear at eye level and occluded immediately above and below");
    }

    private void CompleteAuthorizationForCheck()
    {
        AimPreview(field, Equipment[4], 1.05f);
        InteractFromView();
        TickCaptainAuthorization(AuthorizationHoldTime, true);
        Require(step == Step.Authorization && authorizationProgress == 0, "the field station cannot authorize on its own");
        SwitchRole();
        byte previousFault = faultNumber;
        SendConfiguration();
        float deadline = authorizationUntil;
        SendConfiguration();
        Require(AuthorizationArmed && authorizationUntil == deadline && faultNumber == unchecked((byte)(previousFault + 1)),
            "the operator arms one timed link and emits one spatial handshake sound");
        SwitchRole();
        TickCaptainAuthorization(1f, true);
        TickCaptainAuthorization(.05f, false);
        Require(step == Step.Authorization && authorizationProgress == 0, "interrupted authorization must be held again");
        TickCaptainAuthorization(AuthorizationHoldTime, true);
        Require(step == Step.Isolation && !AuthorizationArmed && puzzleResultStep == Step.Authorization,
            "a continuous field transfer after operator authorization unlocks the isolation terminal");
    }

    private void VerifyCargoSideRelease()
    {
        Restart();
        step = Step.Cargo;
        var side = doors["C-Side"];
        field.Position = new Vector2(28.8f, 23);
        Interact();
        Require(!side.Open, "the emergency release cannot be reached from the front bay");
        field.Position = new Vector2(31.2f, 23);
        AimPreview(field, side.Center, 1.30f);
        InteractFromView();
        UpdateWorld(.4f);
        Require(side.Open && DoorStatus("C-Side") == "常开" && !doors["C-Main"].Open && CanStand(side.Center, HunterRadius),
            "the rear release opens a separate permanent passage usable by the hunter");
        Restart();
    }

    private void VerifyModuleNoise()
    {
        Restart();
        step = Step.Cargo;
        ResetHunter(cargoHunter, new Vector2(27f, 17f), Vector2.right);
        SignalModuleNoise(false);
        Require(moduleNoiseUntil == 0, "closed cargo doors block the extraction noise");
        modulePickupProgress = ModuleResonanceTravel;
        SignalModuleNoise(true);
        Require(moduleNoiseUntil == 0, "the longer extraction cue still cannot cross a sealed route");

        doors["C-Main"].Open = true;
        UpdateWorld(.4f);
        clock = 1;
        TryHearModuleNoise();
        Require(moduleNoiseUntil > clock && moduleNoisePendingUntil == 0,
            "recent extraction noise gets through after the seal opens even if pulling has stopped");
        moduleNoiseUntil = moduleNoisePendingUntil = nextModuleNoiseCheck = 0;
        field.Position = control.Position = new Vector2(-20, -20);
        ResetHunter(cargoHunter, HunterSpawn, Vector2.left);
        clock = 1;
        SignalModuleNoise(false);
        Require(moduleNoiseUntil > clock + 12f, "sustained extraction attracts the hunter from its lab spawn");
        for (int i = 0; i < 460 && !Near(cargoHunter.Position, markers[2].Position, 1.5f); i++)
            AdvanceIntrusion(.05f);
        Require(Near(cargoHunter.Position, markers[2].Position, 1.5f) && cargoHunter.Target == null,
            "the hunter follows the connected deck route from the lab to the extraction cabinet");

        modulePickupProgress = moduleNoiseUntil = moduleNoisePendingUntil = nextModuleNoiseCheck = 0;
        field.Position = markers[2].Position;
        AimPreview(field, Equipment[2], .82f);
        ResetHunter(cargoHunter, new Vector2(34.5f, 17), Vector2.up);
        TickModulePickup(.05f, false);
        Require(moduleNoiseUntil == 0 && modulePickupProgress == 0, "an idle extraction cabinet does not attract the hunter");
        clock += .5f;
        TickModulePickup(.05f, true);
        Require(modulePickupProgress > 0 && moduleNoiseUntil > clock, "the sliding rail is audible to the nearby hunter");
        field.Position = control.Position = new Vector2(-20, -20);
        float before = Vector2.Distance(cargoHunter.Position, markers[2].Position);
        AdvanceIntrusion(1.2f);
        Require(Vector2.Distance(cargoHunter.Position, markers[2].Position) < before - .5f && cargoHunter.Target == null,
            "the hunter approaches the source without needing to see a player");

        field.Position = markers[2].Position;
        AimPreview(field, Equipment[2], .82f);
        modulePickupProgress = ModuleSlideTime - .025f;
        moduleRailOffset = moduleRailDrift = moduleNoiseUntil = 0;
        nextModuleNoiseCheck = clock + 1;
        TickModulePickup(.05f, true);
        Require(step == Step.Power && moduleNoiseUntil > clock && moduleReleaseSpeaker.clip.samples > 0,
            "the final release produces a fresh audible cue even before the next slide-noise check");
        Restart();
    }

    private void VerifyBridgeHatchTransitions()
    {
        Restart();
        step = Step.Evacuation;
        role = 1;
        control.Position = bridge;
        field.Position = new Vector2(40, 31);
        energy = 3;
        Door gate = doors[BridgeGate];
        ResetHunter(cargoHunter, new Vector2(8.75f, 12.02f), Vector2.down);
        ToggleBridgeGate();
        Require(gate.Open && energy == 3, "the bridge gate refuses to close on the hunter's tail without using energy");
        ResetHunter(cargoHunter, hatchInterior, Vector2.down);
        ToggleBridgeGate();
        Require(!gate.Open && energy == 2 && !Tactical, "the operator can close the gate from the bridge after the entire hunter clears it");
        ToggleBridgeGate();
        UpdateWorld(.4f);
        Require(gate.Open && energy == 2, "the operator can reopen the bridge gate off the console without using energy");

        var entries = new[] {
            (new Vector2(8.55f, 14.35f), Vector2.down),
            (new Vector2(8.75f, 13.60f), Vector2.up),
            (new Vector2(7.85f, 14.40f), Vector2.right),
            (new Vector2(8.65f, 13.82f), Vector2.down)
        };
        for (int i = 0; i < entries.Length; i++)
        {
            ResetHunter(cargoHunter, entries[i].Item1, entries[i].Item2);
            RequireClearHunterPose();
            control.Position = i == 2 ? new Vector2(6.75f, 7.30f) : bridge;
            controlHp = 3;
            incursion = Incursion.Quiet;
            EmitFault(FaultSite.BridgeTerminal, control.Position);
            for (int frame = 0; frame < 240 && controlHp == 3; frame++)
            {
                AdvanceIntrusion(.05f);
                RequireClearHunterPose();
            }
            Require(controlHp == 2 && roomBounds[1].Contains(cargoHunter.Position),
                $"the hunter crosses an open hatch and hits a stationary operator (approach {i + 1}, position {cargoHunter.Position}, facing {cargoHunter.Facing}, phase {incursion})");
        }
    }

    private void CaptureHunterReview(string folder)
    {
        ResetHunter(cargoHunter, new Vector2(25.5f, 17.2f), Vector2.left);
        Vector3 origin = World(cargoHunter.Position);
        Vector3 eye = World(new Vector2(22.75f, 19.45f), 1.48f);
        camera3D.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(origin + Vector3.up * 1.24f - eye));
        camera3D.fieldOfView = 65;
        var fill = new GameObject("Hunter preview light", typeof(Light)).GetComponent<Light>();
        fill.type = LightType.Point;
        fill.transform.position = eye + Vector3.up;
        fill.range = 8;
        fill.intensity = 1.9f;
        cargoHunter.Speed = 2f;
        UpdateHunterModel(cargoHunter, true, .10f);
        var skin = cargoHunter.Visual.Skin;
        var pose = new Mesh();
        var baked = new GameObject("Hunter preview pose", typeof(MeshFilter), typeof(MeshRenderer));
        baked.transform.SetParent(cargoHunter.Root, false);
        baked.GetComponent<MeshFilter>().sharedMesh = pose;
        baked.GetComponent<MeshRenderer>().sharedMaterial = skin.sharedMaterial;
        skin.forceRenderingOff = true;
        skin.BakeMesh(pose);
        CaptureMapView(Path.Combine(folder, "无面实验体-巡猎.png"), 960, 540);
        cargoHunter.Speed = 4.35f;
        UpdateHunterModel(cargoHunter, true, .15f);
        skin.BakeMesh(pose);
        CaptureMapView(Path.Combine(folder, "实验体-奔跑.png"), 960, 540);
        cargoHunter.Speed = 0;
        cargoHunter.Motion = 0;
        foreach (var frame in new[] { (ClawRelease, "蓄力"), (AttackContact, "抓击"), (ClawFollowThrough, "收势"), (AttackDuration, "复位") })
        {
            cargoHunter.AttackAge = frame.Item1;
            UpdateHunterModel(cargoHunter, true, 0);
            skin.BakeMesh(pose);
            CaptureMapView(Path.Combine(folder, $"实验体-右手斜抓-{frame.Item2}.png"), 960, 540);
        }
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-echo-hunter-motion-preview") >= 0)
            CaptureHunterMotion(folder, skin, pose, fill);
        cargoHunter.Root.gameObject.SetActive(false);
        skin.forceRenderingOff = false;
        fill.enabled = false;
        Destroy(fill.gameObject);
        Destroy(baked);
        Destroy(pose);

        eye = World(new Vector2(8.6f, 16.15f), EyeHeight);
        camera3D.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(World(BridgeHatch, 1.32f) - eye));
        CaptureMapView(Path.Combine(folder, "舰桥-休息区入口.png"), 960, 540);
        camera3D.fieldOfView = playerFieldOfView;

        eye = World(new Vector2(11.6f, 7.15f), EyeHeight);
        camera3D.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(World(new Vector2(15, 6.15f), 1.45f) - eye));
        CaptureMapView(Path.Combine(folder, "舰桥-东侧舱壁.png"));
        eye = World(new Vector2(23.9f, 14.75f), EyeHeight);
        camera3D.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(World(new Vector2(22.05f, 11), 1.45f) - eye));
        CaptureMapView(Path.Combine(folder, "货舱-北侧舱壁.png"));

        eye = World(new Vector2(22.35f, 13.9f), EyeHeight);
        camera3D.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(World(new Vector2(19.92f, 11.65f), 2.25f) - eye));
        CaptureMapView(Path.Combine(folder, "货舱-角落摄像头.png"));
        eye = World(new Vector2(6.05f, 17.9f), EyeHeight);
        camera3D.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(World(new Vector2(3.18f, 15.85f), 1.35f) - eye));
        CaptureMapView(Path.Combine(folder, "休息区-西侧舱壁.png"));
        eye = World(new Vector2(6.15f, 6.05f), EyeHeight);
        camera3D.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(World(new Vector2(3.12f, 5.15f), 1.40f) - eye));
        CaptureMapView(Path.Combine(folder, "舰桥-西侧舱壁.png"));
        eye = World(new Vector2(60.65f, 18.25f), EyeHeight);
        camera3D.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(World(new Vector2(65.88f, 18.25f), 1.40f) - eye));
        CaptureMapView(Path.Combine(folder, "实验区-东侧舱壁.png"));
    }

    private void VerifyCrewSkin()
    {
        var fieldSuit = field.Body.OfType<SkinnedMeshRenderer>().Single();
        var controlSuit = control.Body.OfType<SkinnedMeshRenderer>().Single();
        Require(fieldSuit.sharedMesh == controlSuit.sharedMesh && fieldSuit.bones.Length == 12,
            "both roles use the supplied player mesh with independent rigs");
        Mesh source = fieldSuit.sharedMesh;
        var vertices = source.vertices;
        var weights = source.boneWeights;
        int fingerTips = 0;
        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 point = vertices[i];
            if (point.y >= .83f || Mathf.Abs(point.x) <= .39f) continue;
            fingerTips++;
            if (weights[i].boneIndex0 != (point.x < 0 ? 7 : 8) || weights[i].weight0 < .98f)
                throw new InvalidOperationException("A glove vertex was incorrectly assigned to the leg.");
        }
        Require(fingerTips > 100, "gloves follow the forearms below the belt");
        float beforeIdle = clock;
        foreach (Actor actor in new[] { field, control })
        {
            clock = 0;
            PlaceActor(actor, Vector2.zero, 0);
            Quaternion head = actor.Joints[11].rotation;
            Vector3 leftBoot = actor.Joints[9].position, rightBoot = actor.Joints[10].position;
            clock = CrewIdlePeriod * .35f;
            UpdateEquipment(actor);
            Require(Quaternion.Angle(head, actor.Joints[11].rotation) > 12
                && Vector3.Distance(leftBoot, actor.Joints[9].position) < .001f
                && Vector3.Distance(rightBoot, actor.Joints[10].position) < .001f,
                "the stationary crew rig looks around with both boots planted");
        }
        clock = beforeIdle;
        ApplyCrewPose(field);
        var sampled = new Mesh();
        fieldSuit.BakeMesh(sampled);
        Vector3[] atRest = sampled.vertices;
        field.MotionPhase = .25f;
        PlaceActor(field, -Vector2.up, 0);
        fieldSuit.BakeMesh(sampled);
        Vector3[] posed = sampled.vertices;
        int moved = 0;
        for (int i = 0; i < atRest.Length; i++) if ((atRest[i] - posed[i]).sqrMagnitude > .001f) moved++;
        Require(moved > atRest.Length / 8, "the new player suit deforms during the imported walk cycle");
        Quaternion walkThigh = field.Joints[1].localRotation;
        PlaceActor(field, -Vector2.up, 0, 1);
        Require(walkClip.Period > runClip.Period && Quaternion.Angle(walkThigh, field.Joints[1].localRotation) > 6,
            "run uses a separate sample from the Mixamo clip instead of a faster walk");
        field.MotionPhase = 0;
        PlaceActor(field, Vector2.zero, 0);
        Destroy(sampled);
    }

    private void GenerateForCheck()
    {
        HandleConsole(5);
        AimGeneratorForCheck();
        HandleConsole(5);
    }

    private void AimGeneratorForCheck()
    {
        clock = generatorStart + (generatorZoneStart + GeneratorZoneWidth / 2 - generatorPhase) / generatorSpeed;
    }

    private void VerifyEquipment(string previewPath)
    {
        role = 1;
        control.Position = new Vector2(9.03f, 6.96f);
        PlaceActor(control, Vector2.zero, 0);
        AimPreview(control, ReaderPosition, ReaderHeight);
        InteractFromView();
        Require(Tactical && control.Gear.Move == GearMove.Scan, "normal bridge login starts the operator badge scan");
        control.Gear.Started = Time.unscaledTime - .42f;
        FrameCamera();
        UpdateEquipment(control);
        Vector3 readerFace = cardReader.TransformPoint(new Vector3(0, -.018f, .044f));
        Require(accessBadge.gameObject.activeSelf && control.Gear.FirstPersonArms.enabled && readerPulse.enabled
            && Vector3.Distance(accessBadge.position, readerFace) < .065f, "the badge reaches the reader and triggers its light and sound");
        if (previewPath != null) CaptureMapView(Path.Combine(previewPath, "中控刷卡.png"), 1366, 768);
        ResetEquipment(control);

        role = 0;
        field.Position = new Vector2(7.55f, 19.40f);
        Vector2 encounter = new Vector2(7.55f, 17.65f);
        ResetHunter(cargoHunter, encounter, Vector2.up);
        UpdateHunterModel(cargoHunter, true, 0);
        PlaceActor(field, Vector2.zero, 0);
        AimPreview(field, encounter, 1.05f);
        byte sequence = field.Gear.Number;
        Repel();
        Require(charges == 2 && cargoHunter.Position == encounter && cargoHunter.Stun > 0
            && field.Gear.Number != sequence && field.Gear.Move == GearMove.Fire,
            "a successful repel uses one charge and starts the draw animation");
        field.Gear.Started = Time.unscaledTime - DrawTime * .5f;
        FrameCamera();
        UpdateEquipment(field);
        Require(field.Gear.Device.gameObject.activeSelf && !field.Gear.Arc.enabled, "the device rises before the discharge");
        field.Gear.Started = Time.unscaledTime - DrawTime - .045f;
        UpdateHunterModel(cargoHunter, true, 0);
        UpdateEquipment(field);
        Require(field.Gear.Arc.enabled && field.Gear.Flash.enabled && field.Gear.Played && cargoHunter.Position != encounter,
            "the fired pulse applies the knockback with its animated arc, flash and sound");
        if (previewPath != null) CaptureMapView(Path.Combine(previewPath, "外勤放电.png"), 1366, 768);
        field.Gear.Started = Time.unscaledTime - FireTime - .01f;
        UpdateEquipment(field);
        Require(!field.Gear.Device.gameObject.activeSelf && !field.Gear.Arc.enabled && !field.Gear.FirstPersonArms.enabled,
            "the short equipment action returns to normal first-person locomotion");
    }

    private void VerifyPuzzleFault(byte previous)
    {
        UpdateGameAudio();
        bool validSource = faultSite == FaultSite.BridgeTerminal && faultPosition == control.Position
            || faultSite == FaultSite.FieldTerminal && faultPosition == field.Position;
        Require(faultNumber == unchecked((byte)(previous + 1)) && playedFault == faultNumber && validSource
            && Vector3.Distance(faultSpeaker.transform.position, World(faultPosition, 1.15f)) < .01f,
            "an incorrect solution emits one spatial fault at one crew member");
        Require(!puzzlePassed && puzzleResultStep == step && clock < puzzleResultUntil
            && puzzleResultDetail.Contains("有误") && playedPuzzleResult == puzzleResultNumber,
            "incorrect configuration shows the mismatched items and plays the local result cue");
    }

    private void VerifyFaultInvestigation()
    {
        Vector2 source = new Vector2(9.6f, 18);
        ResetHunter(cargoHunter, new Vector2(8, 18), Vector2.left);
        control.Position = bridge;
        field.Position = source;
        float before = Vector2.Distance(cargoHunter.Position, source);
        EmitFault(FaultSite.FieldTerminal, field.Position);
        field.Position = HunterSpawn;
        AdvanceIntrusion(.6f);
        Require(faultPosition == source && faultSearchRemaining > 0
            && Vector2.Distance(cargoHunter.Position, source) < before - .45f,
            $"the hunter walks toward the original fault location after the crew member moves ({cargoHunter.Position} toward {source})");

        step = Step.Cargo;
        ResetHunter(cargoHunter, new Vector2(9, 10.2f), Vector2.down);
        EmitFault(FaultSite.BridgeTerminal, control.Position);
        for (int i = 0; i < 60 && !roomBounds[1].Contains(cargoHunter.Position); i++) AdvanceIntrusion(.05f);
        Require(incursion == Incursion.Quiet && roomBounds[1].Contains(cargoHunter.Position),
            "a bridge fault draws the hunter through the hatch without a scripted hunt");
    }

    private void AdvanceIntrusion(float seconds)
    {
        int count = Mathf.CeilToInt(seconds / .05f);
        for (int i = 0; i < count && !failed; i++)
        {
            clock += .05f;
            SimulateIntrusion(.05f);
            UpdateWorld(.05f);
        }
    }

    private void VerifyBroadcastTiming()
    {
        step = Step.Cargo;
        role = 1;
        panel = true;
        control.Position = bridge;
        energy = BroadcastCost * 2;
        doors[BridgeGate].Open = false;
        ResetHunter(cargoHunter, hatchApproach, Vector2.down);
        StartRoomBroadcast(4);
        Require(broadcastFeed == 4 && !broadcastArrived && broadcastRemaining == BroadcastApproachTime,
            "the monitor starts with a distinct 32-second approach timer");
        for (int i = 0; i < 160 && broadcastFeed != 0; i++)
        {
            SimulateIntrusion(.05f);
            RequireClearHunterPose();
        }
        Require(broadcastFeed == 0 && cargoHunter.Position.y > BridgeHatch.y && tone.Contains("路线受阻"),
            $"a blocked bridge route ends the broadcast with feedback (feed={broadcastFeed}, remaining={broadcastRemaining:F2}, hunter={cargoHunter.Position}, status={tone})");

        StartRoomBroadcast(1);
        ResetHunter(cargoHunter, feeds[1].Speaker, Vector2.right);
        broadcastRemaining = .15f;
        SimulateIntrusion(.05f);
        Require(broadcastArrived && broadcastRemaining == BroadcastPaceTime,
            "a late arrival still starts the full five-second pacing timer");
        for (int i = 0; i < 95; i++) SimulateIntrusion(.05f);
        Require(broadcastFeed == 1 && broadcastArrived && Mathf.Abs(broadcastRemaining - .25f) < .001f,
            "the pacing timer runs independently from the approach timer");
        SimulateIntrusion(.3f);
        Require(broadcastFeed == 0 && !broadcastArrived,
            "the broadcast returns control to the hunter's usual behavior when the pacing timer expires");
    }

    private void VerifyBroadcastPacing()
    {
        field.Position = control.Position = new Vector2(-20, -20);
        foreach (HunterForm form in new[] { HunterForm.Faceless, HunterForm.Quadruped })
        {
            SelectHunterForm(cargoHunter, form);
            for (int feed = 1; feed < feeds.Length; feed++)
            {
                Vector2 speaker = feeds[feed].Speaker;
                Vector2 facing = HunterFits(speaker, Vector2.right) ? Vector2.right : Vector2.up;
                ResetHunter(cargoHunter, speaker, facing);
                broadcastFeed = feed;
                broadcastArrived = false;
                broadcastRemaining = BroadcastApproachTime;
                float travel = 0;
                for (int frame = 0; frame < 80; frame++)
                {
                    Vector2 start = cargoHunter.Position;
                    SimulateIntrusion(.05f);
                    travel += Vector2.Distance(start, cargoHunter.Position);
                    if (!Near(cargoHunter.Position, speaker, BroadcastPaceRadius)
                        || !HunterFits(cargoHunter.Position, cargoHunter.Facing))
                        throw new InvalidOperationException($"{form} left the walkable broadcast area at {feeds[feed].Name}.");
                }
                Require(broadcastArrived && broadcastFeed == feed && travel > 2f,
                    $"{form} paces around {feeds[feed].Name} within the local speaker area ({travel:0.0} m traveled)");
            }
        }
    }

    private void VerifyBroadcastCombat()
    {
        step = Step.Power;
        role = 1;
        panel = true;
        control.Position = bridge;
        energy = BroadcastCost * 2;
        var start = new Vector2(23.5f, 17.5f);
        ResetHunter(cargoHunter, start, Vector2.left);
        field.Position = start - Vector2.right * 1.15f;
        StartRoomBroadcast(1);
        for (int i = 0; i < 12; i++) SimulateIntrusion(.05f);
        Require(health == FieldMaxHealth - 1 && cargoHunter.Target == field && BroadcastPhaseLabel == "追击玩家"
            && broadcastFeed == 1 && broadcastRemaining < BroadcastApproachTime && !broadcastArrived,
            "a hunter approaching the broadcaster attacks a crew member in its path while the countdown continues");
        field.Position = new Vector2(47, 30);
        for (int i = 0; i < 240 && !broadcastArrived; i++)
        {
            SimulateIntrusion(.05f);
            RequireClearHunterPose();
        }
        Require(cargoHunter.Target == null && broadcastArrived && broadcastFeed == 1
            && broadcastRemaining == BroadcastPaceTime && Near(cargoHunter.Position, feeds[1].Speaker, BroadcastArrivalRadius),
            "after losing the crew member, the hunter reaches the still-active speaker and begins its five-second pacing phase");

        ResetHunter(cargoHunter, start, Vector2.right);
        field.Position = start - Vector2.right * .8f;
        StartRoomBroadcast(2);
        broadcastRemaining = .12f;
        for (int i = 0; i < 3; i++) SimulateIntrusion(.05f);
        Require(broadcastFeed == 0 && cargoHunter.Target == field && cargoHunter.SwingTarget == field,
            "close contact behind the hunter can trigger a strike and broadcast expiry leaves the strike in progress");
    }

    private void WalkTo(Vector2 goal, float range = .4f)
    {
        Actor actor = Selected;
        foreach (Vector2 waypoint in FindPath(actor.Position, goal).Points.Concat(new[] { goal }))
        {
            for (int i = 0; i < 18 && !Near(actor.Position, waypoint, .052f); i++)
            {
                Vector2 direction = Vector2.ClampMagnitude(waypoint - actor.Position, .05f);
                actor.Position = Move(actor.Position, direction, PlayerRadius);
            }
        }
        PlaceActor(actor, Vector2.zero, 0);
        Require(Near(actor.Position, goal, range), $"walk from the connected map to {goal}, reached {actor.Position}");
    }

    private void CaptureHunterMotion(string folder, SkinnedMeshRenderer skin, Mesh pose, Light fill)
    {
        const int fps = 20, total = 62;
        const float speed = 2.2f;
        float dt = 1f / fps;
        var start = new Vector2(28.5f, 17.25f);
        ResetHunter(cargoHunter, start, Vector2.left);
        field.Position = new Vector2(25.40f, 17.25f);
        health = FieldMaxHealth;
        cargoHunter.Gait = .17f;
        cargoHunter.Motion = 1;
        camera3D.fieldOfView = 53;
        fill.intensity = 3.1f;
        string frames = Path.Combine(folder, "hunter-motion-frames");
        Directory.CreateDirectory(frames);
        for (int i = 0; i < total; i++)
        {
            if (cargoHunter.SwingTarget != null) field.Position += Vector2.left * (1.30f * dt);
            EngageHunter(cargoHunter, dt, speed, 4);
            UpdateHunterModel(cargoHunter, true, dt);
            Vector2 cameraPoint = Vector2.Lerp(start, cargoHunter.Position, .83f) + new Vector2(-3.60f, 1.58f);
            Vector3 eye = World(cameraPoint, 1.47f);
            Vector3 aim = World(cargoHunter.Position + Vector2.left * .28f, 1.21f);
            camera3D.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(aim - eye));
            fill.transform.position = eye + Vector3.up * .82f;
            skin.BakeMesh(pose);
            CaptureMapView(Path.Combine(frames, $"{i:000}.png"), 640, 360);
        }
        Require(health == FieldMaxHealth - 1, "the captured cargo sequence contains one real moving claw hit");
    }

    private void CaptureMapView(string path, int width = 1366, int height = 768)
    {
        Rect view = camera3D.rect;
        if (MonitorView) width = Mathf.RoundToInt(height * camera3D.aspect);
        var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
        var previous = RenderTexture.active;
        var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        try
        {
            camera3D.targetTexture = target;
            camera3D.rect = new Rect(0, 0, 1, 1);
            camera3D.Render();
            RenderTexture.active = target;
            pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            pixels.Apply();
            File.WriteAllBytes(path, pixels.EncodeToPNG());
        }
        finally
        {
            camera3D.targetTexture = null;
            camera3D.rect = view;
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            Destroy(pixels);
        }
    }

    private static void Require(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException("Failed: " + description);
        Debug.Log("Checked: " + description);
    }
}
