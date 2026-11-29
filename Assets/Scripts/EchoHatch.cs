using UnityEngine;

public sealed partial class EchoPrototype
{
    private const int GateFullIntegrity = 100;
    private const int GateImpactDamage = 16;
    private const float GateStrikeInterval = 3.4f;
    private const float GateRepairDuration = 1.6f;
    private const int GateRepairAmount = 24;
    private int bridgeGateIntegrity;
    private float gateStrikeCooldown, gateRepairProgress;
    private byte gateImpactNumber, heardGateImpact;
    private float gateImpactMotion;
    private AudioClip gateImpactSound;

    private bool BridgeGateBroken => bridgeGateIntegrity == 0;
    private bool CanOperateBridgeGate => role == 1 && step >= Step.Cargo && step < Step.Launch
        && (Tactical || OnBridgeSide(control.Position));
    private bool CanRepairBridgeGate => !BridgeGateBroken && bridgeGateIntegrity < GateFullIntegrity
        && !(panel && AtBridge) && control.Position.y < BridgeHatch.y - .36f
        && Near(control.Position, BridgeHatch, 2.25f);

    private bool OnBridgeSide(Vector2 pos) => roomBounds[1].Contains(pos)
        || pos.y >= roomBounds[1].yMax && pos.y < BridgeHatch.y && Mathf.Abs(pos.x - BridgeHatch.x) < 2f;

    private static bool OverlapsDoorOpening(Door gate, Vector2 center, float radius)
    {
        Rect opening = gate.Opening;
        var nearest = new Vector2(Mathf.Clamp(center.x, opening.xMin, opening.xMax),
            Mathf.Clamp(center.y, opening.yMin, opening.yMax));
        return (nearest - center).sqrMagnitude < radius * radius;
    }

    private bool BridgeGateOccupied(Door gate)
    {
        Vector2 body = cargoHunter.Facing * HunterBodyOffset;
        return OverlapsDoorOpening(gate, field.Position, PlayerRadius)
            || OverlapsDoorOpening(gate, control.Position, PlayerRadius)
            || OverlapsDoorOpening(gate, cargoHunter.Position, HunterRadius)
            || OverlapsDoorOpening(gate, cargoHunter.Position + body, HunterBodyRadius)
            || OverlapsDoorOpening(gate, cargoHunter.Position - body, HunterBodyRadius);
    }

    private void ResetBridgeHatch()
    {
        bridgeGateIntegrity = GateFullIntegrity;
        gateStrikeCooldown = gateRepairProgress = 0;
        gateImpactNumber = 0;
    }

    private void TickBridgeGateRepair(float dt, bool held)
    {
        if (!held || !CanRepairBridgeGate)
        {
            gateRepairProgress = 0;
            return;
        }

        gateRepairProgress += dt;
        if (gateRepairProgress < GateRepairDuration) return;
        gateRepairProgress -= GateRepairDuration;
        bridgeGateIntegrity = Mathf.Min(GateFullIntegrity, bridgeGateIntegrity + GateRepairAmount);
        if (bridgeGateIntegrity == GateFullIntegrity) gateRepairProgress = 0;
    }

    private void AssaultBridgeHatch(float dt)
    {
        if (cargoHunter.Stun > 0)
        {
            cargoHunter.Stun = Mathf.Max(0, cargoHunter.Stun - dt);
            return;
        }

        TurnHunter(cargoHunter, BridgeHatch - cargoHunter.Position, dt);
        gateStrikeCooldown = Mathf.Max(0, gateStrikeCooldown - dt);
        if (cargoHunter.AttackAge < AttackDuration)
        {
            float previousAge = cargoHunter.AttackAge;
            cargoHunter.AttackAge += dt;
            if (previousAge >= AttackContact || cargoHunter.AttackAge < AttackContact) return;
            bridgeGateIntegrity = Mathf.Max(0, bridgeGateIntegrity - GateImpactDamage);
            gateImpactNumber = unchecked((byte)(gateImpactNumber + 1));
            if (BridgeGateBroken)
            {
                doors[BridgeGate].Open = true;
                gateRepairProgress = 0;
            }
            return;
        }

        if (gateStrikeCooldown > 0) return;
        cargoHunter.AttackAge = 0;
        gateStrikeCooldown = GateStrikeInterval;
    }

    private void UpdateGateImpactSound()
    {
        if (heardGateImpact == gateImpactNumber) return;
        heardGateImpact = gateImpactNumber;
        gateImpactMotion = .22f;
        doors[BridgeGate].Speaker.PlayOneShot(gateImpactSound, .68f);
    }

    private void DrawHatchRepair(float width, float height)
    {
        if (!CanLook || !CanOperateBridgeGate) return;
        if (!CanRepairBridgeGate)
        {
            Door gate = doors[BridgeGate];
            string state = BridgeGateBroken ? "防御闸已损毁" : !gate.Open ? "Z  开启防御闸"
                : BridgeGateOccupied(gate) ? "防御闸门洞有占用" : energy == 0 ? "关闭防御闸需要 1 格蓄电" : "Z  关闭防御闸 · 1 格蓄电";
            var prompt = new Rect(width / 2 - 151, height - 130, 302, 33);
            Panel(prompt, BridgeGateBroken ? red : cyan);
            Label(prompt, state, 15, white, true, TextAnchor.MiddleCenter);
            return;
        }
        var box = new Rect(width / 2 - 158, height - 163, 316, 52);
        Panel(box, amber);
        Label(new Rect(box.x + 14, box.y + 5, 288, 26), $"长按 R 修补防御闸   {bridgeGateIntegrity}%", 16, white, true);
        DrawMeter(new Rect(box.x + 14, box.y + 36, 288, 5), gateRepairProgress / GateRepairDuration, amber);
    }
}
