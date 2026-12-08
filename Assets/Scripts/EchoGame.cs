using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

public sealed partial class EchoPrototype
{
    private const int FieldMaxHealth = 2;
    private const int FieldMaxCharges = 3;
    private const int LogisticsRechargeCost = 1;
    private const int LogisticsCloneCost = 2;
    private const float CargoSealDuration = 12f, CargoSealRecovery = 10f;
    private static readonly Vector2 LogisticsClonePod = new Vector2(40.1f, 32.3f);
    private static readonly Vector2 LogisticsCharger = new Vector2(48.6f, 33.65f);
    private static readonly Vector2 LogisticsSpawn = new Vector2(40.2f, 30.6f);
    private float clock;
    private float cargoSealUntil, cargoSealReadyAt;
    private bool SideOpen => doors["C-Side"].Open;
    private bool AtCargoSideRelease => step >= Step.Cargo && !SideOpen && field.Position.x > 30.4f
        && Near(field.Position, new Vector2(31.2f, 23), 1.7f);
    private bool LogisticsAvailable => step >= Step.Cargo;
    private bool AtLogisticsClonePod => LogisticsAvailable && Near(field.Position, LogisticsClonePod, 2.08f);
    private bool AtLogisticsCharger => LogisticsAvailable && Near(field.Position, LogisticsCharger, 1.85f);

    private void Restart()
    {
        field.Position = new Vector2(9, 19.9f);
        control.Position = new Vector2(9, 16.6f);
        field.Yaw = control.Yaw = 0;
        field.Pitch = control.Pitch = 0;
        guestCameraActor = null;
        field.MotionPhase = control.MotionPhase = StartingGaitPhase;
        field.HearingStepDistance = control.HearingStepDistance = 0;
        field.FootstepRange = control.FootstepRange = 0;
        field.SprintBlend = control.SprintBlend = 0;
        ResetStamina(field);
        ResetStamina(control);
        ResetHidingLockers();
        ResetEquipment(field);
        ResetEquipment(control);
        fieldTerminalOpen = false;
        SelectHunterForm(cargoHunter, NewRoundHunter());
        ResetHunter(cargoHunter, HunterSpawn, Vector2.left);
        step = Step.Boot;
        role = energy = monitor = 0;
        powerDrainRemaining = PowerDrainInterval;
        broadcastFeed = 0;
        broadcastRemaining = 0;
        broadcastArrived = broadcastPaceReversing = false;
        health = FieldMaxHealth;
        charges = FieldMaxCharges;
        clock = countdown = 0;
        cargoSealUntil = cargoSealReadyAt = 0;
        modulePickupProgress = moduleRailOffset = moduleRailDrift = moduleNextAdjustment = 0;
        moduleKeyDirection = 0;
        pendingRailAdjustments.Clear();
        moduleNoiseUntil = moduleNoisePendingUntil = nextModuleNoiseCheck = 0;
        moduleNoisePendingRange = 0;
        moduleRailJammed = false;
        moduleInstalled = false;
        ResetCameraPulse();
        generatorStart = -1;
        generatorLockedUntil = 0;
        lastGeneratorZone = lastGeneratorSpeed = -1;
        faultNumber = 0;
        faultSearchRemaining = 0;
        panel = wiring = paused = mapOpen = failed = false;
        ResetCoordination();
        ResetBridgeHatch();
        foreach (var pair in doors)
        {
            Door door = pair.Value;
            door.Open = pair.Key == BridgeGate;
            door.Progress = door.Open ? 1 : 0;
        }
        PlaceActor(field, Vector2.zero, 0);
        PlaceActor(control, Vector2.zero, 0);
        UpdateWorld(0);
        ResetGameAudio();
        FrameCamera();
        SyncCursor();
        Tell(Practice ? "按 TAB 切到中控，前往 B 舰桥登录。" : "中控前往 B 舰桥。外勤在 C 货舱准备接入。", 5);
    }

    private void Tell(string message, float duration = 3f)
    {
        tone = message;
        toneTime = clock + duration;
    }

    private void Update()
    {
        PollRoom();
        if (!NeedsLobby && Application.isFocused && Input.GetKeyDown(KeyCode.Escape))
        {
            if (mapOpen && Playing) { PlayHudButton(); mapOpen = false; }
            else if (Playing && DeviceOpen) { PlayHudButton(); LeaveDevice(); }
            else
            {
                if (paused) PlayerPrefs.Save();
                Selected.SprintBlend = 0;
                paused = !paused;
            }
        }
        float dt = Mathf.Min(Time.deltaTime, .05f);
        bool runningWorld = !NeedsLobby && !failed && step != Step.Escaped && (Host || Guest || !paused);
        if (runningWorld) clock += dt;
        guestAxes = Vector2.zero;
        guestRunning = guestConfirm = guestRepair = false;
        bool fieldConfirm = false, repairHeld = false, modulePickupHeld = false, authorizationHeld = false;
        field.FootstepRange = control.FootstepRange = 0;
        if (!NeedsLobby && Playing && Application.isFocused)
        {
            if (Practice && Input.GetKeyDown(KeyCode.Tab)) SwitchRole();
            if (ReadHudShortcut(KeyCode.M)) mapOpen = !mapOpen;
            if (!mapOpen && DeviceOpen && Input.GetMouseButtonDown(1)) LeaveDevice();
            if (CanLook && Cursor.lockState == CursorLockMode.Locked)
                Look(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y"));
            if (!mapOpen && Input.GetKeyDown(KeyCode.E)) InteractFromView();
            if (Tactical && !mapOpen) ReadConsole();
            if (!mapOpen && CanOperateBridgeGate && ReadHudShortcut(KeyCode.Z)) ToggleBridgeGate();
            if (CanLook && Input.GetKeyDown(KeyCode.Space))
                Repel();
            Vector2 axes = CanLook ? new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical")) : Vector2.zero;
            bool sprint = Input.GetKey(KeyCode.LeftShift);
            repairHeld = role == 1 && CanLook && Input.GetKey(KeyCode.R);
            if (Guest)
            {
                guestAxes = axes;
                guestRunning = sprint;
                guestConfirm = !mapOpen && Tactical && PuzzleSent && Input.GetKey(KeyCode.F);
                guestRepair = repairHeld;
            }
            else
            {
                MoveNetworkActor(Selected, axes, sprint, dt);
                fieldConfirm = !mapOpen && UsingFieldTerminal && Input.GetKey(KeyCode.E);
                modulePickupHeld = CanLook && role == 0 && Input.GetKey(KeyCode.E);
                authorizationHeld = modulePickupHeld && !mapOpen;
            }
        }
        if (runningWorld && !Guest)
        {
            RecoverStamina(field, dt);
            RecoverStamina(control, dt);
            if (Host && roomReady)
            {
                bool freshInput = RemoteInputCurrent;
                MoveNetworkActor(control, freshInput && !(panel && AtBridge) ? remoteAxes : Vector2.zero, remoteRunning, dt);
                TickJointApproval(dt, fieldConfirm || roomProbeConfirm, freshInput && remoteConfirm);
                repairHeld = freshInput && remoteRepair;
                TickRemoteRailAdjustments();
            }
            TickBridgeGateRepair(dt, repairHeld && !failed);
            Simulate(dt);
            TickModulePickup(dt, modulePickupHeld || roomProbePickup);
            TickCaptainAuthorization(dt, authorizationHeld || roomProbeAuthorization);
        }
        UpdateWorld(dt);
        FrameCamera(dt);
        UpdateEquipment(field);
        UpdateEquipment(control);
        UpdateGameAudio();
        SyncCursor();
        if (Guest && roomProbe) { guestAxes = roomProbeAxes; guestConfirm = roomProbeConfirm; guestRepair = roomProbeRepair; }
        SendRoomState();
    }

    private void MoveNetworkActor(Actor actor, Vector2 axes, bool sprint, float dt)
    {
        Vector2 input = CameraRelativeMove(axes.x, axes.y, actor.Yaw);
        if (actor.HidingLocker >= 0 || input.sqrMagnitude == 0)
        {
            actor.SprintBlend = 0;
            PlaceActor(actor, Vector2.zero, dt);
            return;
        }

        sprint &= !actor.Exhausted && actor.Stamina > 0;
        float previousRunBlend = Mathf.SmoothStep(0, 1, actor.SprintBlend);
        actor.SprintBlend = Mathf.MoveTowards(actor.SprintBlend, sprint ? 1f : 0f, dt / (sprint ? SprintRampUp : SprintRampDown));
        float runBlend = Mathf.SmoothStep(0, 1, actor.SprintBlend);
        float speed = Mathf.Lerp(WalkSpeed, RunSpeed, runBlend);
        Vector2 previous = actor.Position;
        actor.Position = Move(previous, input * (speed * dt), PlayerRadius);
        Vector2 travelled = actor.Position - previous;
        float distance = travelled.magnitude;
        if (sprint && distance > .001f)
        {
            actor.Stamina = Mathf.Max(0, actor.Stamina - dt / 4.5f);
            actor.StaminaRecoveryDelay = .9f;
            if (actor.Stamina <= 0) actor.Exhausted = true;
        }
        RecordMovementNoise(actor, distance, sprint);
        AdvanceCrewGait(actor, distance / speed, previousRunBlend, runBlend);
        PlaceActor(actor, travelled.normalized, dt, runBlend);
    }

    private static void RecoverStamina(Actor actor, float dt)
    {
        actor.StaminaRecoveryDelay = Mathf.Max(0, actor.StaminaRecoveryDelay - dt);
        if (actor.StaminaRecoveryDelay > 0) return;
        actor.Stamina = Mathf.Min(1, actor.Stamina + dt / 5f);
        if (actor.Stamina >= .30f) actor.Exhausted = false;
    }

    private static void ResetStamina(Actor actor)
    {
        actor.Stamina = 1;
        actor.StaminaRecoveryDelay = 0;
        actor.Exhausted = false;
    }

    private void SwitchRole()
    {
        Selected.SprintBlend = 0;
        PlaceActor(Selected, Vector2.zero, 0);
        role = 1 - role;
        cameraPulseAiming = false;
        monitor = Tactical && BridgeAlarm ? 3 : 0;
        if (Tactical && step == Step.Cargo) monitor = 2;
        FrameCamera();
        SyncCursor();
    }

    private void Interact()
    {
        if (role == 1 && AtBridge && step != Step.Launch)
        {
            if (Tactical) { LeaveDevice(); return; }
            panel = true;
            monitor = 0;
            BeginGearMove(control, GearMove.Scan);
            if (step == Step.Boot)
            {
                step = Step.Wiring;
                Tell("舰桥在线。外勤前往 C 货舱接线台。", 5);
            }
            return;
        }

        Vector2 pos = Selected.Position;
        if (step == Step.Wiring && role == 0 && Near(pos, markers[1].Position, 1.85f))
        {
            if (!fieldTerminalOpen)
            {
                wiring = fieldTerminalOpen = true;
                toneTime = 0;
            }
            else if (jointValidation) TestWire();
            return;
        }
        if (step == Step.Launch && Near(pos, new Vector2(8, 30.8f), 2))
        {
            Rect cabin = new Rect(3.4f, 27.4f, 9.2f, 6.15f);
            if (!cabin.Contains(field.Position) || !cabin.Contains(control.Position))
            {
                Tell("等待两名船员进入逃生舱。", 4);
                return;
            }
            step = Step.Escaped;
            return;
        }

        if (role == 1)
        {
            Tell("中控在舰桥主控台旁按 E 登录。", 2);
            return;
        }
        if (AtCargoSideRelease)
        {
            doors["C-Side"].Open = true;
            Tell("应急侧门已常开。可绕回货舱前区，实验体也能通过。", 5);
            return;
        }
        if (AtLogisticsClonePod)
        {
            Tell($"外勤阵亡时自动克隆 · 需要 {LogisticsCloneCost} 格蓄电 · 当前 {energy} 格。", 4);
            return;
        }
        if (AtLogisticsCharger)
        {
            if (charges == FieldMaxCharges) Tell("电击枪充能已满。", 3);
            else if (energy < LogisticsRechargeCost) Tell("蓄电不足 · 请让中控发电。", 3);
            else
            {
                energy -= LogisticsRechargeCost;
                charges = FieldMaxCharges;
                Tell($"电击枪已充满 · {charges} 次 · 消耗 {LogisticsRechargeCost} 格舰船蓄电。", 4);
            }
            return;
        }

        switch (step)
        {
            case Step.Cargo when Near(pos, markers[2].Position):
                break;
            case Step.Power when Near(pos, markers[3].Position):
                if (!moduleInstalled)
                {
                    moduleInstalled = true;
                    Tell("动力模块已安装。再按 E 接入配电终端。", 4);
                    break;
                }
                if (powerRequested && !fieldTerminalOpen) { fieldTerminalOpen = true; break; }
                fieldTerminalOpen = true;
                if (powerRequested && !jointValidation) break;
                if (!CheckPowerRouting()) break;
                fieldTerminalOpen = false;
                step = Step.Authorization;
                break;
            case Step.Authorization when AtCaptainPanel:
                if (!AuthorizationArmed) Tell("请中控按 F 发起授权。");
                break;
            case Step.Isolation when Near(pos, markers[5].Position):
                if (labRequested && !fieldTerminalOpen) { fieldTerminalOpen = true; break; }
                fieldTerminalOpen = true;
                if (labRequested && !jointValidation) break;
                if (!CheckLabIsolation()) break;
                fieldTerminalOpen = false;
                step = Step.Evacuation;
                break;
            default:
                Tell("靠近标出的设备，再按 E。", 2);
                break;
        }
    }

    private void TestWire()
    {
        if (!wiringSent) return;
        int mistakes = 0;
        cableIssueMask = 0;
        for (int i = 0; i < cableSymbols.Length; i++)
        {
            if (cableOutputs[i] == RequiredPort(i)) continue;
            mistakes++;
            cableIssueMask |= 1 << i;
        }
        wiringSent = false;
        cableErrors = mistakes;
        if (mistakes > 0)
        {
            ReportPuzzleFault($"{mistakes} 条线路有误 · 核对标记的线路");
            return;
        }
        RecordPuzzleResult(true, "主隔离门已开启 · 到货舱后区取动力模块");
        wiring = false;
        fieldTerminalOpen = false;
        step = Step.Cargo;
        doors["C-Main"].Open = true;
    }

    private void ReadConsole()
    {
        if (ReadHudShortcut(KeyCode.Alpha1)) HandleConsole(1);
        if (ReadHudShortcut(KeyCode.Alpha5)) HandleConsole(5);
        if (ReadHudShortcut(KeyCode.Alpha2)) HandleConsole(2);
        if (ReadHudShortcut(KeyCode.Alpha3)) HandleConsole(3);
        if (ReadHudShortcut(KeyCode.Alpha4)) HandleConsole(4);
        for (int slot = 1; slot <= 4; slot++)
            if (ReadHudShortcut((KeyCode)((int)KeyCode.Alpha5 + slot), choice: true)) AdjustPuzzle(slot - 1);
        if ((step == Step.Authorization || !PuzzleSent) && ReadHudShortcut(KeyCode.F, choice: true)) SendConfiguration();
        if (step == Step.Cargo) ReadModuleRailKeys();
        if (ReadHudShortcut(KeyCode.X)) StartRoomBroadcast(monitor);
    }

    private void HandleConsole(int command)
    {
        if (command != 1 && command != 3 && RouteGuest(ControlAction.Console, command)) return;
        if (!Tactical) return;
        switch (command)
        {
            case 1:
                SelectMonitor((monitor + 1) % feeds.Length);
                break;
            case 2:
                SetIsolationDoor();
                break;
            case 3:
                ToggleCameraPulseAim();
                break;
            case 4:
                if (step != Step.Evacuation) { Tell("撤离需要舰长授权，并解除逃生舱安全联锁。"); return; }
                if (!doors[BridgeGate].Open) { Tell("先按 Z 打开舰桥防御闸，再启动撤离。"); return; }
                step = Step.Launch;
                doors["A-F"].Open = true;
                countdown = 180;
                panel = false;
                monitor = 0;
                cameraPulseAiming = false;
                generatorStart = -1;
                Tell("撤离开始。两人进入 F 后操作发射台。", 6);
                FrameCamera();
                break;
            case 5:
                if (GeneratorLockoutRemaining > 0)
                {
                    Tell($"发电机锁定中，{Mathf.CeilToInt(GeneratorLockoutRemaining)} 秒后可重试。");
                    return;
                }
                if (energy == 8) { Tell("蓄电已满。"); return; }
                if (generatorStart < 0) { StartGenerator(); Tell("指针进入青色区时，再按 5 发电。"); return; }
                bool hit = GeneratorNeedle >= generatorZoneStart && GeneratorNeedle <= generatorZoneStart + GeneratorZoneWidth;
                generatorStart = -1;
                generatorSucceeded = hit;
                generatorResultNumber = unchecked((byte)(generatorResultNumber + 1));
                if (hit)
                {
                    if (energy == 0) powerDrainRemaining = PowerDrainInterval;
                    energy = Mathf.Min(8, energy + 3);
                    Tell("发电成功，蓄电 +3。");
                }
                else
                {
                    generatorLockedUntil = clock + GeneratorLockoutSeconds;
                    EmitFault(FaultSite.Generator, control.Position);
                    Tell($"发电失败，锁定 {GeneratorLockoutSeconds} 秒。舰桥发出了故障声。");
                }
                break;
        }
    }

    private void SetIsolationDoor()
    {
        Door door = doors["C-Main"];
        if (step < Step.Cargo) { Tell("先完成货舱接线。"); return; }
        if (!door.Open) { ReleaseCargoSeal(false); return; }
        if (clock < cargoSealReadyAt) { Tell($"主隔离门复位中 · {Mathf.CeilToInt(cargoSealReadyAt - clock)} 秒后可关。"); return; }
        if (DoorwayOccupied(door))
        { Tell("门洞被占用，隔离门无法关闭。"); return; }
        if (energy == 0) { Tell("隔离门需要 1 格蓄电。"); return; }
        energy--;
        door.Open = false;
        cargoSealUntil = clock + CargoSealDuration;
        Tell($"主隔离门封锁 {CargoSealDuration:0} 秒 · 倒计时结束后自动开启。");
    }

    private void ReleaseCargoSeal(bool expired)
    {
        doors["C-Main"].Open = true;
        cargoSealUntil = 0;
        cargoSealReadyAt = clock + CargoSealRecovery;
        Tell(expired ? "主隔离门封锁到时，正在自动开启！" : "主隔离门正在开启。");
    }

    private void TickModulePickup(float dt, bool held)
    {
        if (failed || step != Step.Cargo) return;
        int stops = ModuleStopsPassed;
        if (!FieldAtModule)
        {
            float retained = stops * ModuleSlideLegTime;
            if (modulePickupProgress > retained || moduleRailJammed)
                RecordPuzzleResult(false, $"外勤撤离货柜 · 已固定 {stops}/{ModuleStopCount} 个止退点");
            modulePickupProgress = retained;
            moduleRailOffset = moduleRailDrift = 0;
            moduleRailJammed = false;
            return;
        }
        if (!held || role != 0 || !FacingEquipment(Equipment[2], .82f) || moduleRailJammed) return;

        // Only the host chooses the bias. Pausing or clearing a jam keeps the same pull.
        if (moduleRailDrift == 0)
        {
            float speed = UnityEngine.Random.Range(MinModuleRailDrift, MaxModuleRailDrift);
            moduleRailDrift = UnityEngine.Random.value < .5f ? -speed : speed;
        }
        SetModuleRailOffset(moduleRailOffset + moduleRailDrift * dt);
        if (moduleRailJammed) return;
        float nextStop = (stops + 1) * ModuleSlideLegTime;
        float previousTravel = modulePickupProgress;
        modulePickupProgress = Mathf.Min(nextStop, modulePickupProgress + dt);
        if (modulePickupProgress > previousTravel) SignalModuleNoise(modulePickupProgress >= ModuleSlideTime);
        if (modulePickupProgress < nextStop) return;
        moduleRailOffset = moduleRailDrift = 0;
        pendingRailAdjustments.Clear();
        if (nextStop < ModuleSlideTime)
        {
            RecordPuzzleResult(true, $"止退点 {stops + 1}/{ModuleStopCount} 已固定 · 继续抽拉");
            return;
        }
        RecordPuzzleResult(true, "从货舱北门前往 D 区安装");
        step = Step.Power;
    }

    private void AdjustModuleRail(int direction)
    {
        if (!Tactical || step != Step.Cargo) return;
        if (RouteGuest(ControlAction.Rail, direction < 0 ? 0 : 1)) return;
        if (CanCorrectModuleRail && clock >= moduleNextAdjustment) ApplyModuleRailAdjustment(direction);
    }

    private bool CanCorrectModuleRail => panel && AtBridge && step == Step.Cargo && FieldAtModule;
    private int moduleKeyDirection;
    private float nextModuleKeyRepeat;

    private void ReadModuleRailKeys()
    {
        int direction = (Input.GetKey(KeyCode.RightArrow) ? 1 : 0) - (Input.GetKey(KeyCode.LeftArrow) ? 1 : 0);
        float now = Time.unscaledTime;
        if (direction != 0 && (direction != moduleKeyDirection || now >= nextModuleKeyRepeat))
        {
            AdjustModuleRail(direction);
            nextModuleKeyRepeat = now + .12f;
        }
        moduleKeyDirection = direction;
    }

    private void TickRemoteRailAdjustments()
    {
        if (!CanCorrectModuleRail) { pendingRailAdjustments.Clear(); return; }
        if (clock >= moduleNextAdjustment && pendingRailAdjustments.Count > 0)
            ApplyModuleRailAdjustment(pendingRailAdjustments.Dequeue());
    }

    private void ApplyModuleRailAdjustment(int direction)
    {
        if (moduleRailOffset * direction >= 0) return;
        moduleNextAdjustment = clock + ModuleRailRepeat;
        float nextOffset = moduleRailOffset + direction * ModuleRailTap;
        SetModuleRailOffset(moduleRailOffset * nextOffset < 0 ? 0 : nextOffset);
    }

    private void SetModuleRailOffset(float offset)
    {
        moduleRailOffset = Mathf.Clamp(offset, -.85f, .85f);
        float deviation = Mathf.Abs(moduleRailOffset);
        if (moduleRailJammed)
        {
            if (deviation <= ModuleRailCentered)
            {
                moduleRailJammed = false;
                RecordPuzzleResult(true, "滑轨已回正 · 外勤可继续抽拉");
            }
        }
        else if (deviation >= ModuleRailJamLimit)
        {
            moduleRailJammed = true;
            RecordPuzzleResult(false, "抽拉已暂停 · 中控将模块移回图中的居中区");
        }
    }

    private void Simulate(float dt)
    {
        TickShipPower(dt);
        if (cargoSealUntil > 0 && clock >= cargoSealUntil) ReleaseCargoSeal(true);
        if (step == Step.Launch && (countdown -= dt) <= 0)
        {
            countdown = 0;
            failed = true;
            Tell("撤离超时。按重新开始再试一次。", 1000);
        }
        if (!failed) SimulateIntrusion(dt);
    }

    private void Repel()
    {
        if (RouteGuest(ControlAction.Repel)) return;
        Actor actor = Selected;
        if (actor.Gear.Move == GearMove.Fire && Time.unscaledTime - actor.Gear.Started < DrawTime + ArcTime) return;
        if (!CanRepel(cargoHunter, actor))
        { Tell("防身器射程 2.5 米，需要清晰视线。", 2); return; }
        if ((role == 0 ? charges : controlStunCharges) <= 0) { Tell("防身器充能耗尽。"); return; }
        if (role == 0) charges--;
        else controlStunCharges--;
        BeginGearMove(actor, GearMove.Fire);
        StunHunter(cargoHunter, 2.4f);
    }

    private void FinishRepel(Actor actor)
    {
        Vector2 direction = (cargoHunter.Position - actor.Position).normalized;
        for (int i = 0; i < 8; i++) MoveHunterStep(cargoHunter, direction * .15f);
        Tell("实验体被击退。趁僵直脱离视线。");
    }

    private void MoveCreature(float dt)
    {
        Hunter hunter = cargoHunter;
        if (EngageHunter(hunter, dt, 4.35f, 1.8f))
        {
            hunter.WanderUntil = 0;
            return;
        }

        if (hunter.WanderUntil <= 0)
        {
            hunter.WanderRest -= dt;
            if (hunter.WanderRest > 0) return;
            if (!PickWanderGoal(hunter))
            {
                hunter.WanderRest = .5f;
                return;
            }
        }

        float remaining = Vector2.Distance(hunter.Position, hunter.WanderGoal);
        if (!Near(hunter.Position, hunter.WanderProgressAt, .25f))
        {
            hunter.WanderProgressAt = hunter.Position;
            hunter.WanderStall = 0;
        }
        else hunter.WanderStall += dt;

        hunter.WanderUntil -= dt;
        if (remaining <= .42f || hunter.WanderStall > 4f || hunter.WanderUntil <= 0)
        {
            hunter.WanderUntil = 0;
            hunter.WanderRest = UnityEngine.Random.Range(.4f, 1.6f);
            return;
        }
        DriveHunter(hunter, hunter.WanderGoal, 2.05f, dt);
    }

    private bool PickWanderGoal(Hunter hunter)
    {
        for (int attempt = 0; attempt < 8; attempt++)
        {
            Vector2 offset = UnityEngine.Random.insideUnitCircle;
            float range = UnityEngine.Random.Range(3.2f, attempt < 3 ? 15f : 8f);
            Vector2 point = Vector2Int.RoundToInt((hunter.Position + offset.normalized * range) * HunterGridScale);
            point /= HunterGridScale;
            if (Near(point, hunter.WanderGoal, 2f) || !CanStand(point, HunterNavRadius)) continue;
            var result = FindPath(hunter.Position, point, HunterRadius, 6500, hunter.Facing);
            if (!result.HasEntry) continue;
            Vector2 reached = hunter.Position;
            foreach (Vector2 waypoint in result.Points) reached = waypoint;
            if (!Near(reached, point, .40f)) continue;
            hunter.WanderGoal = reached;
            hunter.WanderUntil = 28f;
            hunter.WanderStall = 0;
            hunter.WanderProgressAt = hunter.Position;
            hunter.Repath = 0;
            hunter.Recovering = false;
            return true;
        }
        return false;
    }

    private void DamageActor(Actor victim)
    {
        if (victim == control)
        {
            if (--controlHp <= 0)
            { failed = true; Tell("中控被实验体击倒。", 1000); }
            else Tell($"中控受击，剩余 {controlHp} 格生命。", 3);
            return;
        }
        if (--health > 0) { Tell("外勤受击！SHIFT 冲刺，空格使用防身器。", 2.5f); return; }
        if (LogisticsAvailable && energy >= LogisticsCloneCost)
        {
            energy -= LogisticsCloneCost;
            ResetEquipment(field);
            field.Position = LogisticsSpawn;
            field.Yaw = field.Pitch = 0;
            field.MotionPhase = StartingGaitPhase;
            field.HearingStepDistance = field.FootstepRange = field.SprintBlend = 0;
            fieldTerminalOpen = false;
            ResetStamina(field);
            health = FieldMaxHealth;
            PlaceActor(field, Vector2.zero, 0);
            if (cargoHunter.Target == field) ClearHunterPursuit();
            FrameCamera();
            Tell($"外勤已在 E 后勤区复生 · 消耗 {LogisticsCloneCost} 格蓄电。", 5);
        }
        else
        {
            failed = true;
            Tell(LogisticsAvailable ? $"舰船蓄电不足 · 克隆需要 {LogisticsCloneCost} 格。" : "货舱尚未解锁 · 后勤克隆舱离线。", 1000);
        }
    }

    private void UpdateWorld(float dt)
    {
        UpdateHidingLockers(dt);
        gateImpactMotion = Mathf.Max(0, gateImpactMotion - dt);
        foreach (var pair in doors)
        {
            Door door = pair.Value;
            door.Progress = Mathf.MoveTowards(door.Progress, door.Open ? 1 : 0, dt * 3.5f);
            bool defenseGate = pair.Key == BridgeGate;
            float travel = defenseGate && BridgeGateBroken ? 1.26f : 1.02f;
            Vector3 shift = World(door.Travel * (door.Progress * travel - door.ClosedOffset));
            Vector3 impact = defenseGate && gateImpactMotion > 0
                ? Vector3.forward * (Mathf.Sin(gateImpactMotion * 83) * gateImpactMotion * .24f) : Vector3.zero;
            door.Left.localPosition = -shift + impact;
            door.Right.localPosition = shift + impact;
            UpdateDoorStatusLights(door, defenseGate && BridgeGateBroken);
        }
        UpdateCameraPulse();
        storedModule.SetActive(step < Step.Power);
        Vector2 carriage = Equipment[2] + Vector2.up * (CargoRailTravel * Mathf.Clamp01(modulePickupProgress / ModuleSlideTime));
        moduleRailCarriage.localPosition = World(carriage, CargoRailBaseHeight);
        storedModule.transform.localPosition = World(carriage + Vector2.right * (CargoModuleLateralTravel * moduleRailOffset),
            CargoModuleHeight);
        mountedModule.SetActive(moduleInstalled);
        foreach (var m in markers) m.Ring.SetActive(m.Step == step);
        UpdateHunterModel(cargoHunter, true, dt);
        for (int i = 0; i < emergencyLights.Count; i++)
        {
            bool restored = step >= Step.Authorization && energy > 0;
            emergencyLights[i].color = restored ? new Color(.65f, .86f, 1f) : new Color(1, .65f, .42f);
            emergencyLights[i].intensity = restored ? .95f : .50f;
        }
    }

    private void PlaceActor(Actor actor, Vector2 input, float dt, float runBlend = 0)
    {
        actor.Root.position = World(actor.Position);
        AnimateCrew(actor, input, dt, runBlend);
    }

    private static bool Inside(Rect bounds, Vector2 p, float extra) => p.x > bounds.xMin - extra && p.x < bounds.xMax + extra
        && p.y > bounds.yMin - extra && p.y < bounds.yMax + extra;

    private static bool DoorContains(Door door, Vector2 point, float margin) => Inside(door.Opening, point, margin);

    private Vector2 Move(Vector2 point, Vector2 delta, float radius)
    {
        var x = new Vector2(point.x + delta.x, point.y);
        if (CanStand(x, radius)) point = x;
        var y = new Vector2(point.x, point.y + delta.y);
        if (CanStand(y, radius)) point = y;
        return point;
    }

    private bool ClearRay(Vector2 a, Vector2 b, float radius = .025f)
    {
        int samples = Mathf.CeilToInt(Vector2.Distance(a, b) / .15f);
        for (int i = 1; i < samples; i++) if (!CanStand(Vector2.Lerp(a, b, (float)i / samples), radius)) return false;
        if (radius > .025f && !CanStand(b, radius)) return false;
        return true;
    }

}
