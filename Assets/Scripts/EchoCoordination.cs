using System;
using System.Linq;
using UnityEngine;

public sealed partial class EchoPrototype
{
    private readonly int[] cableSymbols = new int[4];
    private readonly bool[] cableReversed = new bool[4];
    private readonly int[] cableOutputs = new int[4];
    private bool wiringSent, powerRequested, powerSent, labRequested, labSent;
    private const float JointHoldTime = .75f;
    private bool jointField, jointControl, jointValidation;
    private float jointProgress;
    private int cableErrors, cableIssueMask, powerMask, powerIssueMask, labActive, labLeak, labCursor, labIssueMask;
    private Step puzzleResultStep;
    private bool puzzlePassed;
    private byte puzzleResultNumber;
    private float puzzleResultUntil;
    private string puzzleResultDetail = "";
    private readonly int[] labEntries = new int[2];
    private readonly int[] labEcho = new int[ChannelCount];
    private readonly int[] labPressure = new int[ChannelCount];

    private enum Incursion { Quiet, Alert, AtHatch, Corridor, Hunt, Receding }
    private Incursion incursion;
    private AudioSource alarmSpeaker;
    private AudioClip warningPulse, breachPulse;
    private float breachTimer, intrusionPursuit, pendingWarning;
    private int corridorIndex, controlHp, controlStunCharges;
    private static readonly Vector2 staging = new Vector2(21.1f, 18.1f);
    // The bench on the rest-area side narrows the approach to the left of the gate center.
    private static readonly Vector2 hatchApproach = new Vector2(8.75f, 14.35f);
    private static readonly Vector2 hatchInterior = new Vector2(8.75f, 11.50f);
    private static readonly Vector2 bridgeEntry = new Vector2(9, 7.95f);
    private readonly Vector2[] bridgeRoute = { staging, new Vector2(16, 18.1f), new Vector2(8.55f, 18.1f), hatchApproach, bridgeEntry };
    private bool BridgeAlarm => incursion != Incursion.Quiet && incursion != Incursion.Receding;

    private void ResetCoordination()
    {
        if (Host || Practice || automatedReview)
            GeneratePuzzles(!roomProbe && !automatedReview);
        Array.Clear(cableOutputs, 0, cableOutputs.Length);
        wiringSent = powerRequested = powerSent = labRequested = labSent = false;
        jointField = jointControl = jointValidation = false;
        jointProgress = 0;
        puzzleResultUntil = 0;
        cableErrors = cableIssueMask = powerMask = powerIssueMask = labIssueMask = corridorIndex = labCursor = 0;
        labEntries[0] = labEntries[1] = -1;
        incursion = Incursion.Quiet;
        breachTimer = intrusionPursuit = pendingWarning = 0;
        controlHp = 3;
        controlStunCharges = 2;
    }

    private static int ReverseCablePort(int port) => 5 - port;

    private int RequiredPort(int slot)
    {
        int basePort = cableBasePorts[cableSymbols[slot]];
        return cableReversed[slot] ? ReverseCablePort(basePort) : basePort;
    }

    private void AdjustPuzzle(int index)
    {
        if (RouteGuest(ControlAction.Adjust, index)) return;
        if (!Tactical) return;
        if (wiring && index < cableOutputs.Length)
        {
            ChooseCablePort(index, cableOutputs[index] % 4 + 1);
        }
        else if (step == Step.Power && powerRequested)
        {
            powerMask ^= 1 << index;
            powerSent = false;
            powerIssueMask = 0;
        }
        else if (step == Step.Isolation && labRequested)
        {
            ChooseLabChannel(labCursor, index);
        }
    }

    private void ChooseCablePort(int slot, int output)
    {
        if (RouteGuest(ControlAction.Cable, slot, output)) return;
        if (!Tactical || !wiring || cableOutputs[slot] == output) return;
        cableOutputs[slot] = output;
        cableIssueMask &= ~(1 << slot);
        wiringSent = false;
    }

    private void ChooseLabChannel(int task, int channel)
    {
        if (RouteGuest(ControlAction.Lab, task, channel)) return;
        if (!Tactical || step != Step.Isolation || !labRequested) return;
        if (labEntries[task] != channel)
        {
            labEntries[task] = channel;
            labIssueMask &= ~(1 << task);
            labSent = false;
        }
        labCursor = 1 - task;
    }

    private bool IsPowerOn(int index) => (powerMask & 1 << index) != 0;

    private (int count, int amps, int categoryCount) GetPowerLoad(int mask)
    {
        int count = 0, amps = 0, categoryCount = 0;
        for (int i = 0; i < busAmps.Length; i++)
        {
            if ((mask & 1 << i) == 0) continue;
            count++;
            amps += busAmps[i];
            if (busTypes[i] == targetBusType) categoryCount++;
        }
        return (count, amps, categoryCount);
    }

    private int ValidatePower(int mask)
    {
        var load = GetPowerLoad(mask);
        return (load.count != targetCircuits ? 1 : 0) | (load.amps != targetAmps ? 2 : 0) |
            (load.categoryCount != targetBusCount ? 4 : 0);
    }

    private bool CanRecoverSample(int i) => labEcho[i] >= activeEchoThreshold && labPressure[i] < leakPressureThreshold;
    private bool CanIsolateSample(int i) => labPressure[i] >= leakPressureThreshold &&
        (labEcho[i] >= isolationEchoThreshold) == labLeakHighEcho;

    private void SendConfiguration()
    {
        if (RouteGuest(ControlAction.Upload)) return;
        if (!Tactical || !(Practice || Host && roomReady || automatedReview)) return;
        if (wiring)
        {
            if (cableOutputs.Any(p => p == 0)) { Tell("四条线都需要设置端口。", 3); return; }
            wiringSent = true;
        }
        else if (step == Step.Power && powerRequested)
        {
            if (powerMask == 0) { Tell("至少先打开一条回路。", 3); return; }
            powerSent = true;
        }
        else if (step == Step.Isolation && labRequested)
        {
            if (labEntries.Any(index => index < 0) || labEntries[0] == labEntries[1])
            { Tell("回收和隔离要分配给两个不同的通道。", 3); return; }
            labSent = true;
        }
        else return;
        jointProgress = 0;
        toneTime = 0;
    }

    private void TickJointApproval(float dt, bool fieldHeld, bool controlHeld)
    {
        bool eligible = !Practice && (Host && roomReady || automatedReview) && PuzzleSent && AtPuzzleTerminal && fieldTerminalOpen && panel && AtBridge;
        jointField = eligible && fieldHeld;
        jointControl = eligible && controlHeld;
        if (!jointField || !jointControl) { jointProgress = 0; return; }
        jointProgress = Mathf.Min(JointHoldTime, jointProgress + dt);
        if (jointProgress < JointHoldTime) return;
        jointProgress = 0;
        ValidateConfiguration();
    }

    private void ValidateConfiguration()
    {
        jointValidation = true;
        try { Interact(); }
        finally { jointValidation = jointField = jointControl = false; }
    }

    private void RecordPuzzleResult(bool passed, string detail)
    {
        puzzleResultStep = step;
        puzzlePassed = passed;
        puzzleResultDetail = detail;
        puzzleResultUntil = clock + 3.5f;
        puzzleResultNumber = unchecked((byte)(puzzleResultNumber + 1));
    }

    private bool CheckPowerRouting()
    {
        if (!powerRequested)
        {
            powerRequested = true;
            BeginIntrusion(15);
            toneTime = 0;
            return false;
        }
        if (!powerSent) { Tell("中控尚未下发回路配置。"); return false; }
        powerSent = false;
        powerIssueMask = ValidatePower(powerMask);
        if (powerIssueMask == 0)
        {
            RecordPuzzleResult(true, "应急动力已恢复 · 经北侧走廊前往 G 区");
            return true;
        }
        string mismatches = string.Join("、", new[] { "回路数", "总电流", "线路限制" }
            .Where((_, index) => (powerIssueMask & 1 << index) != 0));
        ReportPuzzleFault($"{mismatches}有误 · 核对高亮项");
        return false;
    }

    private bool CheckLabIsolation()
    {
        if (!labRequested)
        {
            labRequested = true;
            BeginIntrusion(12);
            toneTime = 0;
            return false;
        }
        if (!labSent) { Tell("中控尚未下发隔离指令。"); return false; }
        labSent = false;
        labIssueMask = (labEntries[0] == labActive ? 0 : 1) | (labEntries[1] == labLeak ? 0 : 2);
        if (labIssueMask == 0)
        {
            RecordPuzzleResult(true, "逃生舱安全联锁已解除 · 中控可按 4 撤离");
            return true;
        }
        ReportPuzzleFault(labIssueMask == 3 ? "回收和隔离通道均有误 · 核对回波和压差"
            : labIssueMask == 1 ? "回收通道有误 · 核对回波和压差" : "隔离通道有误 · 核对回波和压差");
        return false;
    }

    private void BeginIntrusion(float warningSeconds)
    {
        if (step >= Step.Launch) return;
        if (incursion != Incursion.Quiet || broadcastFeed != 0) { pendingWarning = warningSeconds; return; }
        incursion = Incursion.Alert;
        corridorIndex = 0;
        breachTimer = warningSeconds;
        intrusionPursuit = 0;
        alarmSpeaker.PlayOneShot(warningPulse);
    }

    private void ToggleBridgeGate()
    {
        if (RouteGuest(ControlAction.Gate)) return;
        if (!CanOperateBridgeGate) return;
        if (BridgeGateBroken) { Tell("闸门已被撞坏。用广播引开实验体。"); return; }
        Door gate = doors[BridgeGate];
        if (!gate.Open)
        {
            gate.Open = true;
            Tell("舰桥防御闸已打开。");
            return;
        }
        if (BridgeGateOccupied(gate))
        { Tell("防御闸门洞被占用。"); return; }
        if (energy < 1) { Tell("防御闸需要 1 格蓄电。"); return; }
        energy--;
        gate.Open = false;
        Tell("舰桥防御闸已锁定。按 Z 可重新开启。", 4);
    }

    private void EndIntrusion(string message)
    {
        incursion = Incursion.Receding;
        faultSearchRemaining = 0;
        ClearHunterPursuit();
        Tell(message, 4);
    }

    private void ClearHunterPursuit()
    {
        cargoHunter.Target = cargoHunter.SwingTarget = null;
        cargoHunter.AttackAge = AttackDuration;
        cargoHunter.Memory = cargoHunter.Repath = cargoHunter.BlockedTime = 0;
        cargoHunter.BackingUp = cargoHunter.Recovering = false;
        cargoHunter.Path.Clear();
    }

    private void SimulateIntrusion(float dt)
    {
        if (dt <= 0) return;
        Door gate = doors[BridgeGate];
        cargoHunter.Speed = 0;
        if (broadcastFeed != 0) { SimulateRoomBroadcast(dt); return; }
        if (incursion == Incursion.AtHatch && gate.Open)
        {
            ClearHunterPursuit();
            incursion = Incursion.Corridor;
            alarmSpeaker.PlayOneShot(breachPulse);
            Tell(BridgeGateBroken ? "防御闸被撞开！实验体正在进入舰桥。" : "防御闸已开启。实验体正向舰桥推进。", 4);
        }
        if (InvestigateFault(dt)) return;
        switch (incursion)
        {
            case Incursion.Quiet:
                MoveCreature(dt);
                return;
            case Incursion.Receding:
                if (cargoHunter.Stun > 0) { cargoHunter.Stun = Mathf.Max(0, cargoHunter.Stun - dt); return; }
                DriveHunter(cargoHunter, staging, 3.8f, dt);
                if (Near(cargoHunter.Position, staging, .25f))
                {
                    incursion = Incursion.Quiet;
                    activePatrol = null;
                    if (pendingWarning > 0)
                    {
                        float warning = pendingWarning;
                        pendingWarning = 0;
                        BeginIntrusion(warning);
                    }
                }
                return;
            case Incursion.Alert:
                if ((breachTimer -= dt) > 0) { MoveCreature(dt); return; }
                ClearHunterPursuit();
                incursion = Incursion.Corridor;
                alarmSpeaker.PlayOneShot(breachPulse);
                return;
            case Incursion.AtHatch:
                AssaultBridgeHatch(dt);
                return;
            case Incursion.Corridor:
                if (cargoHunter.Stun > 0) { cargoHunter.Stun = Mathf.Max(0, cargoHunter.Stun - dt); return; }
                if (corridorIndex == bridgeRoute.Length - 1)
                {
                    if (!gate.Open && Near(cargoHunter.Position, hatchApproach, .32f))
                    {
                        EnterHatchAssault();
                        return;
                    }
                    if (cargoHunter.Position.y <= hatchInterior.y + .07f && OnBridgeSide(cargoHunter.Position)
                        && (HunterSees(cargoHunter, control) || HunterSees(cargoHunter, field)))
                    {
                        EnterBridgeHunt();
                        EngageHunter(cargoHunter, dt, 3.65f, 2.65f, prioritizeOperator: true);
                        return;
                    }
                }
                Vector2 corridorGoal = corridorIndex == bridgeRoute.Length - 1 && !gate.Open && !OnBridgeSide(cargoHunter.Position)
                    ? hatchApproach : bridgeRoute[corridorIndex];
                DriveHunter(cargoHunter, corridorGoal, 3.1f, dt);
                if (Near(cargoHunter.Position, bridgeRoute[corridorIndex], .18f))
                {
                    cargoHunter.Repath = 0;
                    if (++corridorIndex == bridgeRoute.Length) EnterBridgeHunt();
                }
                return;
        }

        intrusionPursuit += dt;
        if (!EngageHunter(cargoHunter, dt, 3.65f, 2.65f, prioritizeOperator: true))
            TurnHunter(cargoHunter, new Vector2(-cargoHunter.Facing.y, cargoHunter.Facing.x), dt * .22f);
        if (intrusionPursuit >= 35)
            EndIntrusion("实验体正在撤离舰桥。");
    }

    private void EnterHatchAssault()
    {
        incursion = Incursion.AtHatch;
        corridorIndex = bridgeRoute.Length - 1;
        gateStrikeCooldown = .9f;
        cargoHunter.AttackAge = AttackDuration;
    }

    private void EnterBridgeHunt()
    {
        incursion = Incursion.Hunt;
        intrusionPursuit = 0;
    }

    private void BuildIntrusionAudio()
    {
        alarmSpeaker = gameObject.AddComponent<AudioSource>();
        alarmSpeaker.playOnAwake = false;
        alarmSpeaker.volume = .30f;
        warningPulse = AlarmClip("舰桥预警", 440f, .17f);
        breachPulse = AlarmClip("舰桥遇袭", 260f, .23f);
        var speaker = new GameObject("舱室广播扬声器");
        speaker.transform.SetParent(transform, false);
        roomBroadcastSpeaker = MakeSoundSource(speaker, 26);
        roomBroadcastSpeaker.clip = AlarmClip("舱室广播警示音", 345f, .29f);
        roomBroadcastSpeaker.volume = .58f;
        roomBroadcastSpeaker.loop = true;
    }

    private static AudioClip AlarmClip(string label, float pitch, float pulse)
    {
        const int rate = 22050;
        int pulseSamples = Mathf.RoundToInt(pulse * rate);
        var samples = new float[pulseSamples * 3];
        for (int i = 0; i < samples.Length; i++)
        {
            float phase = (float)(i % pulseSamples) / pulseSamples;
            if (phase > .7f || i / pulseSamples == 1) continue;
            float envelope = Mathf.Sin(phase / .7f * Mathf.PI);
            samples[i] = .38f * envelope * Mathf.Sin(i / (float)rate * pitch * 2 * Mathf.PI);
        }
        AudioClip clip = AudioClip.Create(label, samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }
}
