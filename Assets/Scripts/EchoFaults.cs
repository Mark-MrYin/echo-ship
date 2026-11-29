using UnityEngine;

public sealed partial class EchoPrototype
{
    private enum FaultSite : byte { Generator, BridgeTerminal, FieldTerminal }
    private const float GeneratorZoneWidth = .24f;
    private const int GeneratorLockoutSeconds = 8;
    private static readonly float[] GeneratorZones = { .27f, .37f, .47f, .58f, .70f };
    private static readonly float[] GeneratorSpeeds = { .70f, .86f, 1.02f, 1.18f, 1.34f };
    private int lastGeneratorZone = -1, lastGeneratorSpeed = -1;
    private float generatorZoneStart, generatorSpeed, generatorPhase;
    private float generatorLockedUntil;
    private float GeneratorLockoutRemaining => Mathf.Max(0, generatorLockedUntil - (Guest ? roomSnapshotClock : clock));
    private float GeneratorNeedle => Mathf.PingPong(generatorPhase + (clock - generatorStart) * generatorSpeed, 1);

    private FaultSite faultSite;
    private Vector2 faultPosition;
    private float faultSearchRemaining;
    private bool faultArrived;
    private byte faultNumber, playedFault;
    private AudioSource faultSpeaker;
    private AudioClip generatorFaultSound, puzzleFaultSound;

    private static int DrawDifferentIndex(int count, int previous)
    {
        int next = UnityEngine.Random.Range(0, previous < 0 ? count : count - 1);
        return previous >= 0 && next >= previous ? next + 1 : next;
    }

    private void StartGenerator()
    {
        lastGeneratorZone = DrawDifferentIndex(GeneratorZones.Length, lastGeneratorZone);
        lastGeneratorSpeed = DrawDifferentIndex(GeneratorSpeeds.Length, lastGeneratorSpeed);
        generatorZoneStart = GeneratorZones[lastGeneratorZone];
        generatorSpeed = GeneratorSpeeds[lastGeneratorSpeed];
        generatorPhase = UnityEngine.Random.Range(.015f, .15f);
        generatorStart = clock;
    }

    private void ReportPuzzleFault(string result)
    {
        RecordPuzzleResult(false, result);
        bool atBridge = UnityEngine.Random.Range(0, 2) == 0;
        EmitFault(atBridge ? FaultSite.BridgeTerminal : FaultSite.FieldTerminal, atBridge ? control.Position : field.Position);
        Tell(atBridge ? "舰桥终端已发出故障声。" : "外勤终端已发出故障声。", 4);
    }

    private void EmitFault(FaultSite site, Vector2 source)
    {
        faultSite = site;
        faultPosition = source;
        faultNumber = unchecked((byte)(faultNumber + 1));
        if (broadcastFeed != 0 || incursion == Incursion.AtHatch && site != FaultSite.FieldTerminal
            && Near(cargoHunter.Position, hatchApproach, .6f))
        {
            faultSearchRemaining = 0;
            return;
        }
        if (cargoHunter.AttackAge >= AttackDuration || cargoHunter.SwingTarget == null) ClearHunterPursuit();
        faultSearchRemaining = 26f;
        faultArrived = false;
    }

    private bool InvestigateFault(float dt)
    {
        if (faultSearchRemaining <= 0) return false;
        faultSearchRemaining = Mathf.Max(0, faultSearchRemaining - dt);
        if (faultSearchRemaining == 0)
        {
            cargoHunter.Repath = 0;
            cargoHunter.Path.Clear();
            if (incursion == Incursion.AtHatch && !Near(cargoHunter.Position, hatchApproach, .6f))
            {
                incursion = Incursion.Corridor;
                corridorIndex = bridgeRoute.Length - 2;
            }
            if (incursion == Incursion.Hunt && !roomBounds[1].Contains(cargoHunter.Position))
            {
                incursion = Incursion.Corridor;
                corridorIndex = 0;
            }
            return false;
        }

        bool bridgeFault = faultSite != FaultSite.FieldTerminal && step >= Step.Cargo;
        if (bridgeFault && incursion != Incursion.Hunt && roomBounds[1].Contains(cargoHunter.Position))
        {
            faultSearchRemaining = 0;
            EnterBridgeHunt();
            return true;
        }

        if (cargoHunter.Stun > 0 || HunterSees(cargoHunter, field) || HunterSees(cargoHunter, control)
            || cargoHunter.AttackAge < AttackDuration && cargoHunter.SwingTarget != null)
        {
            EngageHunter(cargoHunter, dt, 4.35f, 1.8f, incursion == Incursion.Hunt);
            return true;
        }

        bool blockedAtBridge = bridgeFault && !doors[BridgeGate].Open
            && cargoHunter.Position.y > BridgeHatch.y;
        if (blockedAtBridge && Near(cargoHunter.Position, hatchApproach, .3f))
        {
            faultSearchRemaining = 0;
            EnterHatchAssault();
            return true;
        }

        Vector2 destination = blockedAtBridge ? hatchApproach : faultPosition;
        if (!Near(cargoHunter.Position, destination, blockedAtBridge ? .3f : .82f))
        {
            DriveHunter(cargoHunter, destination, 3.4f, dt);
            return true;
        }

        if (!faultArrived)
        {
            faultArrived = true;
            faultSearchRemaining = Mathf.Min(faultSearchRemaining, 4f);
        }
        TurnHunter(cargoHunter, new Vector2(-cargoHunter.Facing.y, cargoHunter.Facing.x), dt * .28f);
        return true;
    }

    private void UpdateFaultAudio()
    {
        if (playedFault == faultNumber) return;
        playedFault = faultNumber;
        faultSpeaker.Stop();
        bool generator = faultSite == FaultSite.Generator;
        faultSpeaker.transform.position = World(generator ? Equipment[0] : faultPosition, 1.15f);
        faultSpeaker.PlayOneShot(generator ? generatorFaultSound : puzzleFaultSound, generator ? .73f : .62f);
    }
}
