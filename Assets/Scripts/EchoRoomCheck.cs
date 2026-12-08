using System;
using System.Collections;
using UnityEngine;

public sealed partial class EchoPrototype
{
    private bool roomProbe, roomProbeConfirm, roomProbeRepair, roomProbePickup, roomProbeAuthorization;
    private Vector2 roomProbeAxes;
    private const int RoomProbePort = 18788;

    private void ConfirmForCheck()
    {
        Step before = step;
        Interact();
        TickJointApproval(1, true, false);
        TickJointApproval(1, false, true);
        Require(step == before && PuzzleSent && jointProgress == 0, "separate confirmations cannot submit a puzzle");
        TickJointApproval(.25f, true, true);
        Require(step == before && jointProgress > 0 && PuzzleSent, "both confirmations must stay held");
        TickJointApproval(.60f, true, true);
    }

    private IEnumerator UntilRoom(Func<bool> ready, float timeout = 12)
    {
        float deadline = Time.realtimeSinceStartup + timeout;
        while (!ready() && Time.realtimeSinceStartup < deadline) yield return null;
    }

    private bool RoomCheck(bool result, string label)
    {
        if (result) Debug.Log("Room checked: " + label);
        else { Debug.LogError("Room check failed: " + label); Application.Quit(3); }
        return result;
    }

    private void ProbeBridgeLogin()
    {
        AimPreview(control, ReaderPosition, ReaderHeight);
        guestAxes = Vector2.zero;
        nextPacket = 0;
        SendRoomState();
        InteractFromView();
    }

    private IEnumerator VerifyRoomHost()
    {
        roomProbe = true;
        HostRoom(RoomProbePort);
        if (!RoomCheck(Host, "host opened a real TCP room")) yield break;
        SelectHunterForm(cargoHunter, HunterForm.Quadruped);
        yield return UntilRoom(() => roomReady);
        if (!RoomCheck(roomReady && role == 0, "field and operator have separate connections")) yield break;
        control.Position = bridge + Vector2.up * .6f;
        yield return UntilRoom(() => panel);
        if (!RoomCheck(panel && control.Position.y < bridge.y + .5f && step == Step.Wiring && MissionDetail().Contains("C 货舱"),
            "remote movement and aimed console interaction reach the host")) yield break;
        StunHunter(cargoHunter, 45f);
        field.Position = markers[1].Position;
        cableBasePorts[0] = 4;
        for (int i = 0; i < cableSymbols.Length; i++)
        {
            cableSymbols[i] = i;
            cableReversed[i] = i % 2 == 1;
        }
        AimPreview(field, Equipment[1], 1.05f);
        InteractFromView();
        if (!RoomCheck(UsingFieldTerminal, "field crew follows the objective and reads the cargo terminal")) yield break;
        yield return UntilRoom(() => wiringSent && jointControl, 12 + GeneratorLockoutSeconds);
        if (!RoomCheck(wiringSent && jointControl && !jointField, "remote configuration arrives at the field terminal")) yield break;
        yield return new WaitForSecondsRealtime(1);
        if (!RoomCheck(step == Step.Wiring && jointProgress == 0, "holding F alone does not solve the puzzle")) yield break;
        roomProbeConfirm = true;
        yield return UntilRoom(() => step == Step.Cargo);
        if (!RoomCheck(step == Step.Cargo && doors["C-Main"].Open, "concurrent confirmations open cargo on the authoritative host")) yield break;

        roomProbeConfirm = false;
        field.Position = markers[2].Position;
        AimPreview(field, Equipment[2], .82f);
        roomProbePickup = true;
        yield return UntilRoom(() => broadcastFeed == 5);
        yield return new WaitForSecondsRealtime(.3f);
        ResetHunter(cargoHunter, feeds[5].Speaker, Vector2.right);
        yield return UntilRoom(() => broadcastArrived);
        if (!RoomCheck(broadcastArrived, "the authoritative hunter starts the pacing phase at the speaker")) yield break;
        yield return new WaitForSecondsRealtime(.3f);
        cargoHunter.Position = new Vector2(34.6f, 17);
        energy = PulseEnergy;
        powerDrainRemaining = PowerDrainInterval;
        yield return UntilRoom(() => cameraPulseNumber == 1);
        if (!RoomCheck(cameraPulseNumber == 1 && cameraPulseHit && energy == 0 && CameraPulseStunRemaining > 0 && tone.Contains("眩晕"),
            "the host validates the operator pulse, spends energy and stuns the hunter")) yield break;
        yield return new WaitForSecondsRealtime(.3f);
        // Keep the nearby hunter still until the live rail pull is detected, then isolate the rail controls from combat.
        StunHunter(cargoHunter, 35f);
        yield return UntilRoom(() => broadcastFeed == 0 && moduleNoiseUntil > clock);
        if (!RoomCheck(moduleNoiseUntil > clock, "the host detects rail noise during the shared extraction")) yield break;
        ResetHunter(cargoHunter, HunterSpawn, Vector2.left);
        StunHunter(cargoHunter, 45f);
        yield return UntilRoom(() => step == Step.Power, 30);
        roomProbePickup = false;
        if (!RoomCheck(step == Step.Power && ModuleStopsPassed == ModuleStopCount,
            "remote rail corrections let the field crew extract the module")) yield break;
        field.Position = markers[3].Position;
        Array.Copy(new[] { 2, 3, 4, 6, 8, 14 }, busAmps, CircuitCount);
        SetPowerRequirements((1 << 1) | (1 << 5), 0);
        Interact();
        Interact();
        yield return UntilRoom(() => powerSent && jointControl);
        if (!RoomCheck(powerSent && jointControl && !jointField, "power routing is sent by the operator")) yield break;
        roomProbeConfirm = true;
        yield return UntilRoom(() => !RemoteInputCurrent);
        yield return null;
        if (!RoomCheck(roomReady && !RemoteInputCurrent && step == Step.Power && jointProgress == 0,
            "a stalled connection clears both-player progress before it can commit")) yield break;
        yield return UntilRoom(() => step == Step.Authorization);
        if (!RoomCheck(step == Step.Authorization, "power routing requires a fresh two-player hold")) yield break;

        roomProbeConfirm = false;
        yield return new WaitForSecondsRealtime(.2f);
        field.Position = markers[4].Position;
        AimPreview(field, Equipment[4], 1.05f);
        yield return UntilRoom(() => AuthorizationArmed);
        if (!RoomCheck(AuthorizationArmed && faultPosition == markers[4].Position, "the operator authorizes the field terminal over the room connection")) yield break;
        roomProbeAuthorization = true;
        yield return UntilRoom(() => step == Step.Isolation);
        roomProbeAuthorization = false;
        if (!RoomCheck(step == Step.Isolation, "the host completes the field transfer before allowing sample isolation")) yield break;
        field.Position = markers[5].Position;
        labActive = 0;
        labLeak = 5;
        isolationEchoThreshold = 52;
        GenerateSampleReadings();
        Interact();
        yield return UntilRoom(() => labSent && jointControl);
        if (!RoomCheck(labSent && jointControl && !jointField, "sample routing is sent by the operator")) yield break;
        roomProbeConfirm = true;
        yield return UntilRoom(() => step == Step.Evacuation);
        if (!RoomCheck(step == Step.Evacuation && !doors["A-F"].Open,
            "joint sample approval clears the escape interlock")) yield break;
        panel = false;
        control.Position = BridgeHatch - Vector2.up * 1.2f;
        energy = 2;
        powerDrainRemaining = PowerDrainInterval;
        bridgeGateIntegrity = 64;
        doors[BridgeGate].Open = false;
        yield return UntilRoom(() => bridgeGateIntegrity >= 88);
        if (!RoomCheck(bridgeGateIntegrity == 88, "remote operator completed a repair on the authoritative host")) yield break;
        yield return UntilRoom(() => !doors[BridgeGate].Open && energy == 1);
        if (!RoomCheck(!doors[BridgeGate].Open && energy == 1, "a remote operator can operate the bridge gate off the console")) yield break;
        yield return UntilRoom(() => !roomReady);
        if (!RoomCheck(!roomReady && jointProgress == 0, "guest disconnection clears the confirmation")) yield break;
        float before = clock;
        yield return new WaitForSecondsRealtime(.25f);
        if (!RoomCheck(Mathf.Approximately(clock, before), "disconnect stops simulation until a guest returns")) yield break;
        Debug.Log("ECHO LAN HOST PASS");
        Application.Quit(0);
    }

    private IEnumerator VerifyRoomGuest()
    {
        roomProbe = true;
        JoinRoom("127.0.0.1", RoomProbePort);
        cableSymbols[0] = -91;
        labEcho[0] = -92;
        targetAmps = -93;
        powerAnswer = -94;
        labActive = -95;
        labLeak = -96;
        yield return UntilRoom(() => roomReady && Near(control.Position, bridge, 2));
        if (!RoomCheck(roomReady && role == 1, "guest owns only the operator role")) yield break;
        if (!RoomCheck(cargoHunter.Form == HunterForm.Quadruped && cargoHunter.Quadruped.Skin.gameObject.activeSelf
            && !cargoHunter.Faceless.Skin.gameObject.activeSelf && cargoHunter.Speaker.transform.parent == cargoHunter.Quadruped.Head,
            "guest uses the single monster form picked by the host")) yield break;
        float start = control.Position.y;
        byte startingFootstep = control.FootstepNumber;
        roomProbeAxes = Vector2.up;
        yield return UntilRoom(() => control.Position.y < start - .25f && control.FootstepNumber != startingFootstep);
        roomProbeAxes = Vector2.zero;
        if (!RoomCheck(control.Position.y < start - .25f, "guest receives its authoritative position")) yield break;
        if (!RoomCheck(control.FootstepNumber != startingFootstep && control.PlayedFootstep == control.FootstepNumber
            && control.FootstepRunWeight == 0, "guest plays the host-confirmed walking cue")) yield break;
        ProbeBridgeLogin();
        yield return UntilRoom(() => Tactical && wiring);
        if (!RoomCheck(control.Gear.Move == GearMove.Scan && control.Gear.Number != 0,
            "the operator receives the host-confirmed badge scan")) yield break;
        if (!RoomCheck(Tactical && wiring && cableBasePorts[0] == 4 && cableSymbols[0] == -91 && !cableReversed[1],
            "operator receives base ports without the field's symbols or lamp colors")) yield break;
        HandleConsole(1);
        FrameCamera();
        if (!RoomCheck(Near(control.Position, bridge, 2.1f)
            && Vector3.Distance(shipAudioListener.position, World(control.Position, EyeHeight)) < .01f
            && Vector3.Distance(shipAudioListener.position, camera3D.transform.position) > 5,
            "the listener stays with the operator when the monitor camera cuts away")) yield break;
        InteractFromView();
        LeaveDevice();
        yield return UntilRoom(() => CanLook);
        if (!RoomCheck(CanLook && !MonitorView && monitor == 0, "repeated leave requests release the console without reopening it")) yield break;
        float desk = control.Position.y;
        roomProbeAxes = Vector2.down;
        yield return UntilRoom(() => control.Position.y > desk + .25f);
        roomProbeAxes = Vector2.zero;
        if (!RoomCheck(control.Position.y > desk + .25f, "operator can walk after leaving the console")) yield break;
        ProbeBridgeLogin();
        yield return UntilRoom(() => Tactical);
        if (!RoomCheck(Tactical && wiring, "operator can log back in with the field terminal still active")) yield break;
        byte faultBefore = faultNumber;
        byte resultBefore = generatorResultNumber;
        HandleConsole(5);
        yield return UntilRoom(() => generatorWasTurning && (clock - generatorStart) * generatorSpeed + generatorPhase > 1.8f
            && GeneratorNeedle < .2f);
        if (!RoomCheck(generatorWasTurning && GeneratorNeedle < .2f, "guest sees the needle return outside the timing zone")) yield break;
        HandleConsole(5);
        yield return UntilRoom(() => playedGeneratorResult != resultBefore);
        if (!RoomCheck(playedFault != faultBefore && faultSite == FaultSite.Generator && faultPosition == control.Position
            && energy == 0 && !generatorSucceeded && GeneratorLockoutRemaining > 0,
            $"controller receives the spatial fault from a missed charge (cue {playedFault}, result {playedGeneratorResult}, energy {energy})")) yield break;
        float lockoutEnd = generatorLockedUntil;
        byte missedResult = generatorResultNumber;
        byte missedFault = faultNumber;
        HandleConsole(5);
        yield return UntilRoom(() => tone.StartsWith("发电机锁定中", StringComparison.Ordinal));
        if (!RoomCheck(GeneratorLockoutRemaining > 0 && generatorLockedUntil == lockoutEnd && generatorStart < 0
            && generatorResultNumber == missedResult && faultNumber == missedFault && energy == 0,
            "the host denies a remote retry during the synchronized generator lockout")) yield break;
        yield return UntilRoom(() => GeneratorLockoutRemaining <= 0);
        if (!RoomCheck(GeneratorLockoutRemaining <= 0, "the guest countdown reaches zero")) yield break;
        HandleConsole(5);
        yield return UntilRoom(() => generatorWasTurning && GeneratorNeedle >= generatorZoneStart + .055f
            && GeneratorNeedle <= generatorZoneStart + .15f);
        if (!RoomCheck(generatorWasTurning && generatorSpeed > 0 && generatorZoneStart >= .27f,
            "guest receives the timing zone and speed and hears the active generator ratchet")) yield break;
        byte generatorBefore = generatorResultNumber;
        HandleConsole(5);
        yield return UntilRoom(() => playedGeneratorResult != generatorBefore);
        if (!RoomCheck(generatorSucceeded && energy == 3 && !generatorWasTurning && playedGeneratorResult != generatorBefore,
            "guest hears successful charging after the authoritative timing result")) yield break;
        for (int i = 0; i < cableOutputs.Length; i++)
            ChooseCablePort(i, i % 2 == 1 ? 5 - cableBasePorts[i] : cableBasePorts[i]);
        SendConfiguration();
        yield return UntilRoom(() => PuzzleSent);
        if (!RoomCheck(PuzzleSent, "prepared configuration is acknowledged")) yield break;
        roomProbeConfirm = true;
        yield return UntilRoom(() => step == Step.Cargo && doors["C-Main"].Open);
        if (!RoomCheck(step == Step.Cargo && doors["C-Main"].Open && puzzlePassed && puzzleResultStep == Step.Wiring
            && clock < puzzleResultUntil, "both clients see that wiring passed and opened the cargo door")) yield break;
        if (!RoomCheck(doors["C-Main"].LastSoundOpen, "the guest triggers the opening cue on the door update")) yield break;
        SelectMonitor(5);
        ClickMonitoredBroadcast();
        yield return UntilRoom(() => broadcastFeed == 5 && audibleBroadcastFeed == 5);
        if (!RoomCheck(broadcastFeed == 5 && audibleBroadcastFeed == 5 && energy == 1 && powerDrainRemaining > 0
            && !broadcastArrived && broadcastRemaining > BroadcastPaceTime
            && Vector3.Distance(roomBroadcastSpeaker.transform.position, broadcastPods[5].position) < .01f,
            "guest monitor clicks activate the chosen physical broadcaster and synchronize the energy cost and timer")) yield break;
        yield return UntilRoom(() => broadcastArrived);
        if (!RoomCheck(broadcastArrived && broadcastRemaining <= BroadcastPaceTime && broadcastRemaining > 0,
            "the guest receives the separate five-second pacing phase from the host")) yield break;

        roomProbeConfirm = false;
        yield return UntilRoom(() => energy == PulseEnergy && Near(cargoHunter.Position, new Vector2(34.6f, 17), .25f));
        if (!RoomCheck(energy == PulseEnergy, "camera pulse test has enough energy")) yield break;
        HandleConsole(3);
        FireCameraPulse(new Vector2(34.6f, 17));
        yield return UntilRoom(() => cameraPulseNumber == 1);
        if (!RoomCheck(cameraPulseNumber == 1 && cameraPulseHit && energy == 0 && CameraPulseRemaining > 0
            && CameraPulseStunRemaining > 0 && cameraPulseShock.enabled && Near(cameraPulseTarget, new Vector2(34.6f, 17), .25f),
            "the operator receives the confirmed hit, stun effect and authoritative cooldown")) yield break;
        HandleConsole(3);
        yield return UntilRoom(() => FieldAtModule);
        if (!RoomCheck(FieldAtModule, "the operator sees that the field crew has reached the cabinet")) yield break;
        bool testedBurst = false;
        for (int leg = 0; leg <= ModuleStopCount; leg++)
        {
            float target = (leg + 1) * ModuleSlideLegTime;
            while (modulePickupProgress < target)
            {
                yield return UntilRoom(() => moduleRailJammed || modulePickupProgress >= target);
                if (modulePickupProgress >= target) break;
                if (!RoomCheck(moduleRailJammed && !puzzlePassed && puzzleResultStep == Step.Cargo,
                    "the operator sees the rail jam and its failure result")) yield break;
                float offset = moduleRailOffset;
                if (!RoomCheck(Mathf.Abs(offset) >= ModuleRailJamLimit,
                    $"the operator receives the signed rail offset ({offset:+0.000;-0.000}) for the live diagram")) yield break;
                int direction = offset < 0 ? 1 : -1;
                if (!testedBurst)
                {
                    for (int click = 0; click < 4; click++) AdjustModuleRail(direction);
                    yield return UntilRoom(() => !moduleRailJammed, 2);
                    if (!RoomCheck(!moduleRailJammed, "four rapid guest taps are applied without dropping corrections")) yield break;
                    testedBurst = true;
                }
                else
                {
                    for (int click = 0; click < 6 && moduleRailJammed; click++)
                    {
                        AdjustModuleRail(direction);
                        yield return new WaitForSecondsRealtime(.16f);
                    }
                }
                if (!RoomCheck(!moduleRailJammed && Mathf.Abs(moduleRailOffset) <= ModuleRailCentered + .15f,
                    "fine operator adjustments bring the rail back into the center zone")) yield break;
            }
            if (!RoomCheck(puzzlePassed && puzzleResultStep == Step.Cargo && playedPuzzleResult == puzzleResultNumber
                && puzzleResultDetail.Contains(leg == ModuleStopCount ? "D 区" : "止退点"),
                $"the operator receives the rail checkpoint result and cue for section {leg + 1}")) yield break;
        }
        yield return UntilRoom(() => step == Step.Power && powerRequested);
        if (!RoomCheck(step == Step.Power && moduleInstalled && powerRequested && busAmps[5] == 14 && targetAmps == -93 && powerAnswer == -94,
            "operator receives public circuit values without field requirements or the solution mask")) yield break;
        AdjustPuzzle(1);
        AdjustPuzzle(5);
        SendConfiguration();
        roomProbeConfirm = true;
        yield return UntilRoom(() => jointProgress > 0);
        if (!RoomCheck(jointProgress > 0, "both clients see partial confirmation progress")) yield break;
        nextPacket = Time.realtimeSinceStartup + 1.1f;
        yield return UntilRoom(() => step == Step.Authorization);
        if (!RoomCheck(step == Step.Authorization && puzzlePassed && puzzleResultStep == Step.Power
            && clock < puzzleResultUntil, "both clients see power restored and the pass result after input resumes")) yield break;

        roomProbeConfirm = false;
        yield return UntilRoom(() => AtCaptainPanel);
        SendConfiguration();
        yield return UntilRoom(() => AuthorizationArmed && authorizationProgress > 0);
        if (!RoomCheck(AuthorizationArmed && authorizationProgress > 0, "the operator sees the authorization deadline and field transfer progress")) yield break;
        yield return UntilRoom(() => step == Step.Isolation && labRequested);
        if (!RoomCheck(step == Step.Isolation && labRequested && isolationEchoThreshold == 52 && labEcho[0] == -92
            && labActive == -95 && labLeak == -96, "operator receives thresholds without sample readings or solution channels")) yield break;
        ChooseLabChannel(0, 0);
        ChooseLabChannel(1, 5);
        SendConfiguration();
        roomProbeConfirm = true;
        yield return UntilRoom(() => step == Step.Evacuation);
        if (!RoomCheck(step == Step.Evacuation && !doors["A-F"].Open && puzzlePassed && puzzleResultStep == Step.Isolation
            && clock < puzzleResultUntil, "both clients see isolation pass and the escape interlock clear")) yield break;
        roomProbeConfirm = false;
        yield return UntilRoom(() => CanRepairBridgeGate && bridgeGateIntegrity == 64);
        if (!RoomCheck(CanRepairBridgeGate && bridgeGateIntegrity == 64, "guest sees the damaged gate and the repair point")) yield break;
        roomProbeRepair = true;
        yield return UntilRoom(() => gateRepairProgress > .3f);
        if (!RoomCheck(gateRepairProgress > .3f, "guest sees repair progress from the host")) yield break;
        roomProbeRepair = false;
        yield return UntilRoom(() => gateRepairProgress == 0);
        if (!RoomCheck(gateRepairProgress == 0 && bridgeGateIntegrity == 64, "guest release cancels a partial repair")) yield break;
        roomProbeRepair = true;
        yield return UntilRoom(() => bridgeGateIntegrity == 88);
        roomProbeRepair = false;
        if (!RoomCheck(bridgeGateIntegrity == 88, "guest sees the restored gate integrity")) yield break;
        ToggleBridgeGate();
        yield return UntilRoom(() => doors[BridgeGate].Open);
        if (!RoomCheck(doors[BridgeGate].Open, "the guest can open the bridge gate while off the console")) yield break;
        ToggleBridgeGate();
        yield return UntilRoom(() => !doors[BridgeGate].Open && energy == 1);
        if (!RoomCheck(!doors[BridgeGate].Open && energy == 1, "the guest can close the cleared bridge gate while off the console")) yield break;
        Debug.Log("ECHO LAN GUEST PASS");
        Application.Quit(0);
    }
}
