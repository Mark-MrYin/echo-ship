using System.Collections.Generic;
using UnityEngine;

public sealed partial class EchoPrototype
{
    private const float HunterRadius = .61f;
    private const float HunterNavRadius = .68f;
    private const int HunterGridScale = 4;
    private const float HunterBodyOffset = .70f;
    private const float HunterBodyRadius = .48f;
    private const float HunterSight = 9f;
    private const float HunterViewCosine = .50f;
    private const float HunterContactRadius = HunterRadius + PlayerRadius;
    private const float AttackReach = 1.50f;
    private const float AttackStartReach = 1.74f;
    private const float AttackStandOff = 1.02f;
    private const float AttackMoveSpeed = 2.20f;
    private const float AttackContact = .38f;
    private const float AttackDuration = .86f;

    private enum HunterForm : byte { Faceless, Quadruped }

    private sealed class HunterVisual
    {
        public SkinnedMeshRenderer Skin;
        public Transform[] Bones;
        public Transform Head;
    }

    private sealed class Hunter
    {
        public Transform Root;
        public HunterForm Form;
        public HunterVisual Faceless, Quadruped;
        public HunterVisual Visual => Form == HunterForm.Quadruped ? Quadruped : Faceless;
        public Transform[] Bones => Visual.Bones;
        public AudioSource Speaker, Footsteps;
        public int LastFootstep = -1;
        public Vector2 Position, Facing, LastContact;
        public Vector2 PathGoal, Backstep, PatrolAnchor, PatrolOffset;
        public int PatrolVisit;
        public Actor Target, SwingTarget;
        public float Memory, Repath, Cooldown, AttackAge, Stun, Speed, Gait, Motion;
        public bool WasPursuing;
        public bool DirectPath, BackingUp, Recovering, HasGridEntry;
        public float BlockedTime;
        public int PathDoorMask;
        public float LastSoundAttackAge, NextRoarTime;
        public readonly Queue<Vector2> Path = new Queue<Vector2>();
    }

    private static void SelectHunterForm(Hunter hunter, HunterForm form)
    {
        if (hunter.Form == form) return;
        hunter.Visual.Skin.gameObject.SetActive(false);
        hunter.Form = form;
        hunter.Gait = hunter.Motion = 0;
        hunter.Footsteps.Stop();
        hunter.Visual.Skin.gameObject.SetActive(true);
        hunter.Speaker.Stop();
        hunter.Speaker.transform.SetParent(hunter.Visual.Head, false);
        hunter.Speaker.transform.localPosition = Vector3.zero;
    }

    private HunterForm NewRoundHunter()
    {
        if (automatedReview || roomProbe || !(Host || Practice)) return HunterForm.Faceless;
        return Random.Range(0, 2) == 0 ? HunterForm.Faceless : HunterForm.Quadruped;
    }

    private static void ResetHunter(Hunter hunter, Vector2 position, Vector2 facing)
    {
        hunter.Position = position;
        hunter.Facing = facing;
        hunter.Target = hunter.SwingTarget = null;
        hunter.Path.Clear();
        hunter.PatrolAnchor = hunter.PatrolOffset = Vector2.zero;
        hunter.PatrolVisit = 0;
        hunter.Memory = hunter.Repath = hunter.Cooldown = hunter.Stun = hunter.Speed = hunter.Gait = hunter.Motion = hunter.BlockedTime = 0;
        hunter.DirectPath = hunter.BackingUp = hunter.Recovering = hunter.HasGridEntry = false;
        hunter.AttackAge = AttackDuration;
        hunter.Root.rotation = Quaternion.LookRotation(World(facing));
    }

    private static void RecordMovementNoise(Actor actor, float distance, bool running)
    {
        actor.HearingStepDistance += distance;
        if (distance <= .001f) return;

        float hearingSpacing = running ? .95f : .54f;
        if (actor.HearingStepDistance >= hearingSpacing)
        {
            actor.HearingStepDistance %= hearingSpacing;
            actor.FootstepRange = running ? 7.5f : 3.5f;
        }
    }

    private bool HunterSees(Hunter hunter, Actor actor, bool includeContact = false)
    {
        Vector2 offset = actor.Position - hunter.Position;
        if (offset.sqrMagnitude > HunterSight * HunterSight) return false;
        Vector2 direction = offset.normalized;
        // At the open hatch the hunter can watch through the opening while its body is still lining up.
        bool lookingThroughHatch = doors[BridgeGate].Open && Near(hunter.Position, BridgeHatch, 1.65f)
            && OnBridgeSide(actor.Position) && Vector2.Dot(Vector2.down, direction) >= HunterViewCosine;
        return (offset.sqrMagnitude < .001f || includeContact && offset.sqrMagnitude <= HunterContactRadius * HunterContactRadius
            || Vector2.Dot(hunter.Facing, direction) >= HunterViewCosine || lookingThroughHatch)
            && ClearRay(hunter.Position, actor.Position);
    }

    private bool HunterHears(Hunter hunter, Actor actor)
    {
        float range = actor.FootstepRange;
        if (range <= 0 || !Near(hunter.Position, actor.Position, range)) return false;
        Vector2 previous = hunter.Position;
        if (ClearRay(previous, actor.Position)) return true;
        foreach (Vector2 point in FindPath(previous, actor.Position, budget: 450).Points)
        {
            range -= Vector2.Distance(previous, point);
            if (range <= 0) return false;
            previous = point;
        }
        return Near(previous, actor.Position, range) && ClearRay(previous, actor.Position, PlayerRadius);
    }

    private bool EngageHunter(Hunter hunter, float dt, float speed, float cooldown, bool prioritizeOperator = false,
        bool broadcastApproach = false)
    {
        hunter.Speed = 0;
        if (hunter.Stun > 0)
        {
            hunter.Stun = Mathf.Max(0, hunter.Stun - dt);
            return true;
        }

        hunter.Cooldown = Mathf.Max(0, hunter.Cooldown - dt);
        bool seesField = HunterSees(hunter, field, broadcastApproach), seesControl = HunterSees(hunter, control, broadcastApproach);
        bool listen = !broadcastApproach || hunter.Target != null;
        bool hearsField = listen && !seesField && HunterHears(hunter, field);
        bool hearsControl = listen && !seesControl && HunterHears(hunter, control);
        int fieldSignal = seesField ? 2 : hearsField ? 1 : 0;
        int controlSignal = seesControl ? 2 : hearsControl ? 1 : 0;
        if (fieldSignal > 0 || controlSignal > 0)
        {
            bool closerField = !prioritizeOperator
                && (field.Position - hunter.Position).sqrMagnitude < (control.Position - hunter.Position).sqrMagnitude;
            Actor detected = fieldSignal == controlSignal ? (closerField ? field : control) : fieldSignal > controlSignal ? field : control;
            if (hunter.Target != detected)
            {
                hunter.Repath = 0;
                hunter.Recovering = false;
            }
            hunter.Target = detected;
            hunter.LastContact = detected.Position;
            hunter.Memory = 4;
        }
        else if ((hunter.Memory -= dt) <= 0)
        {
            if (hunter.Target != null)
            {
                hunter.Repath = 0;
                hunter.Recovering = false;
            }
            hunter.Target = null;
            hunter.Memory = 0;
        }

        if (hunter.AttackAge < AttackDuration)
        {
            AdvanceHunterAttack(hunter, dt, speed, broadcastApproach);
            return true;
        }
        if (hunter.Target == null) return false;

        bool seesTarget = hunter.Target == field ? seesField : seesControl;
        if (seesTarget && hunter.Cooldown <= 0 && Near(hunter.Position, hunter.Target.Position, AttackStartReach))
        {
            hunter.SwingTarget = hunter.Target;
            hunter.AttackAge = 0;
            hunter.Cooldown = cooldown;
            AdvanceHunterAttack(hunter, dt, speed, broadcastApproach);
        }
        else if (seesTarget && Near(hunter.Position, hunter.Target.Position, AttackReach - .12f))
            TurnHunter(hunter, hunter.Target.Position - hunter.Position, dt);
        else if (Near(hunter.Position, hunter.LastContact, .25f))
        {
            // Sweep the last contact point instead of following a silent target behind cover.
            Vector2 side = new Vector2(-hunter.Facing.y, hunter.Facing.x);
            TurnHunter(hunter, side, dt * .30f);
        }
        else DriveHunter(hunter, hunter.LastContact, speed, dt);
        return true;
    }

    private void AdvanceHunterAttack(Hunter hunter, float dt, float speed, bool includeContact)
    {
        Actor victim = hunter.SwingTarget;
        if (victim != null && HunterSees(hunter, victim, includeContact))
        {
            Vector2 offset = victim.Position - hunter.Position;
            if (offset.sqrMagnitude > AttackStandOff * AttackStandOff)
                DriveHunter(hunter, victim.Position - offset.normalized * AttackStandOff, Mathf.Min(speed, AttackMoveSpeed), dt);
            else
                TurnHunter(hunter, offset, dt);
        }

        float previousAge = hunter.AttackAge;
        hunter.AttackAge = Mathf.Min(AttackDuration, previousAge + dt);
        if (previousAge < AttackContact && hunter.AttackAge >= AttackContact && victim != null
            && Near(hunter.Position, victim.Position, AttackReach) && HunterSees(hunter, victim, includeContact))
            DamageActor(victim);
        if (hunter.AttackAge >= AttackDuration) hunter.SwingTarget = null;
    }

    private bool HunterFits(Vector2 position, Vector2 facing, bool ignoreDoors = false)
    {
        Vector2 body = facing * HunterBodyOffset;
        return CanStand(position, HunterRadius, ignoreDoors)
            && CanStand(position + body, HunterBodyRadius, true)
            && CanStand(position - body, HunterBodyRadius, true);
    }

    private bool HunterRouteClear(Vector2 start, Vector2 goal)
    {
        Vector2 facing = (goal - start).normalized;
        int samples = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(start, goal) / .24f));
        for (int i = 1; i <= samples; i++)
            if (!HunterFits(Vector2.Lerp(start, goal, (float)i / samples), facing)) return false;
        return true;
    }

    private void TurnHunter(Hunter hunter, Vector2 direction, float dt)
    {
        if (direction.sqrMagnitude <= .00001f) return;
        float angle = Mathf.Clamp(Vector2.SignedAngle(hunter.Facing, direction), -440 * dt, 440 * dt);
        Vector2 halfway = RotateDirection(hunter.Facing, angle * .5f);
        if (!HunterFits(hunter.Position, halfway)) return;
        Vector2 facing = RotateDirection(hunter.Facing, angle);
        hunter.Facing = HunterFits(hunter.Position, facing) ? facing : halfway;
        hunter.Root.rotation = Quaternion.LookRotation(World(hunter.Facing));
    }

    private bool HunterTurnClear(Vector2 position, Vector2 facing, float angle, bool ignoreDoors = false)
    {
        // Sample the same bearings as the hunter advances through a turn.
        const float spacing = 5f;
        float start = Mathf.Atan2(facing.y, facing.x) * Mathf.Rad2Deg;
        float end = start + angle;
        float first = Mathf.Ceil(Mathf.Min(start, end) / spacing) * spacing;
        for (float bearing = first; bearing < Mathf.Max(start, end); bearing += spacing)
            if (!HunterFits(position, RotateDirection(Vector2.right, bearing), ignoreDoors)) return false;
        return HunterFits(position, RotateDirection(facing, angle), ignoreDoors);
    }

    private bool TryHunterHeading(Vector2 position, Vector2 facing, Vector2 offset, out Vector2 heading)
    {
        heading = offset.normalized;
        if (Vector2.Dot(facing, heading) < 0 && !CanStand(position, HunterBodyOffset + HunterBodyRadius))
            heading = -heading;
        if (HunterTurnClear(position, facing, Vector2.SignedAngle(facing, heading))) return true;
        heading = -heading;
        return HunterTurnClear(position, facing, Vector2.SignedAngle(facing, heading));
    }

    private static Vector2 RotateDirection(Vector2 direction, float angle)
    {
        float radians = angle * Mathf.Deg2Rad;
        float sine = Mathf.Sin(radians), cosine = Mathf.Cos(radians);
        return new Vector2(direction.x * cosine - direction.y * sine, direction.x * sine + direction.y * cosine);
    }

    private void MoveHunterStep(Hunter hunter, Vector2 delta)
    {
        Vector2 point = hunter.Position;
        if (HunterFits(point + delta, hunter.Facing))
        {
            hunter.Position += delta;
            return;
        }
        var x = new Vector2(delta.x, 0);
        var y = new Vector2(0, delta.y);
        Vector2 xFirst = SlideHunter(point, hunter.Facing, x, y);
        Vector2 yFirst = SlideHunter(point, hunter.Facing, y, x);
        hunter.Position = (xFirst - point).sqrMagnitude >= (yFirst - point).sqrMagnitude ? xFirst : yFirst;
    }

    private Vector2 SlideHunter(Vector2 point, Vector2 facing, Vector2 first, Vector2 second)
    {
        if (HunterFits(point + first, facing)) point += first;
        if (HunterFits(point + second, facing)) point += second;
        return point;
    }

    private static readonly float[] HunterEscapeDistances = { 1.45f, .9f, .58f, .31f };

    private bool FindHunterBackstep(Hunter hunter, Vector2 target)
    {
        float best = float.PositiveInfinity;
        foreach (float length in HunterEscapeDistances)
        {
            for (int i = 0; i < 16; i++)
            {
                Vector2 offset = RotateDirection(hunter.Facing, i * 22.5f) * length;
                Vector2 point = hunter.Position + offset;
                if (!HunterFits(point, hunter.Facing) || !HunterFits(hunter.Position + offset * .25f, hunter.Facing)
                    || !HunterFits(hunter.Position + offset * .5f, hunter.Facing)
                    || !HunterFits(hunter.Position + offset * .75f, hunter.Facing)) continue;
                Vector2 travel = (target - point).normalized;
                if (Vector2.Dot(hunter.Facing, travel) < 0) travel = -travel;
                bool canFaceTarget = HunterTurnClear(point, hunter.Facing, Vector2.SignedAngle(hunter.Facing, travel));
                bool canTurn = HunterTurnClear(point, hunter.Facing, 180f);
                if (!canFaceTarget && !canTurn) continue;
                // Give the body room to turn before asking navigation for another path.
                float score = Vector2.Distance(target, point) + (canFaceTarget ? 0 : .5f) + (canTurn ? 0 : 1.75f) - length * .35f;
                if (score >= best) continue;
                best = score;
                hunter.Backstep = point;
            }
        }
        return !float.IsPositiveInfinity(best);
    }

    private void DriveHunter(Hunter hunter, Vector2 destination, float speed, float dt)
    {
        Vector2 start = hunter.Position;
        destination = AlignBridgePassage(start, destination);
        hunter.Speed = 0;
        hunter.BackingUp = false;
        if ((destination == hatchApproach || destination == hatchInterior)
            && Mathf.Abs(start.x - hatchApproach.x) <= .35f
            && start.y >= hatchInterior.y - .45f && start.y <= hatchApproach.y + .85f)
        {
            // A long body facing the wrong way can back through the throat and turn once it is clear.
            Vector2 previousFacing = hunter.Facing;
            Vector2 heading = hunter.Facing.y < 0 ? Vector2.down : Vector2.up;
            TurnHunter(hunter, heading, dt);
            if (hunter.Facing == previousFacing && Mathf.Abs(previousFacing.y) < .9f)
                TurnHunter(hunter, -heading, dt);
            MoveHunterStep(hunter, Vector2.ClampMagnitude(destination - start, speed * dt));
            if (hunter.Position != start || hunter.Facing != previousFacing)
            {
                hunter.Speed = Vector2.Distance(start, hunter.Position) / dt;
                hunter.Recovering = false;
                hunter.BackingUp = Vector2.Dot(hunter.Position - start, hunter.Facing) < 0;
                hunter.Repath = hunter.BlockedTime = 0;
                return;
            }
        }
        if (hunter.Recovering)
        {
            MoveHunterStep(hunter, Vector2.ClampMagnitude(hunter.Backstep - start, 1.7f * dt));
            hunter.Speed = Vector2.Distance(start, hunter.Position) / dt;
            hunter.BackingUp = Vector2.Dot(hunter.Position - start, hunter.Facing) < 0;
            if (hunter.Speed < .05f || Near(hunter.Position, hunter.Backstep, .075f))
            {
                hunter.Recovering = false;
                hunter.Repath = 0;
            }
            return;
        }

        int closedDoors = ClosedNavigationDoors();
        bool routeInvalidated = hunter.Repath == 0 || hunter.PathDoorMask != closedDoors;
        bool targetChanged = !Near(hunter.PathGoal, destination, .45f);
        hunter.Repath -= dt;
        if (routeInvalidated || hunter.Repath <= 0 && (targetChanged || !hunter.DirectPath && hunter.Path.Count == 0))
        {
            hunter.PathGoal = destination;
            hunter.PathDoorMask = closedDoors;
            hunter.Path.Clear();
            hunter.DirectPath = HunterRouteClear(start, destination)
                && TryHunterHeading(start, hunter.Facing, destination - start, out _);
            if (!hunter.DirectPath)
            {
                var path = FindPath(start, destination, HunterRadius, 6500, hunter.Facing);
                hunter.HasGridEntry = path.HasEntry;
                QueueHunterRoute(hunter, path.Points, destination == hatchApproach || destination == hatchInterior);
            }
            hunter.Repath = !hunter.DirectPath && hunter.Path.Count == 0 ? .65f : .22f;
        }

        while (hunter.Path.Count > 0 && Near(start, hunter.Path.Peek(), .008f)) hunter.Path.Dequeue();
        if (!hunter.DirectPath && hunter.Path.Count == 0)
        {
            // At the end of a partial route, wait for a replan rather than backing away from a closed door in a loop.
            if (hunter.HasGridEntry || Near(start, destination, .25f)) hunter.BlockedTime = 0;
            else RecoverBlockedHunter(hunter, destination, dt);
            return;
        }
        Vector2 target = hunter.DirectPath ? destination : hunter.Path.Peek();
        Vector2 offset = target - start;
        if (offset.sqrMagnitude <= .000064f) return;
        if (!TryHunterHeading(start, hunter.Facing, offset, out Vector2 headingAlongPath))
        {
            RecoverBlockedHunter(hunter, destination, dt);
            return;
        }
        Vector2 facingBeforeTurn = hunter.Facing;
        TurnHunter(hunter, headingAlongPath, dt);
        if (Vector2.Dot(hunter.Facing, headingAlongPath) < .9998f)
        {
            // Keep stepping into the turn if the full body can still reach the new bearing afterward.
            Vector2 travel = offset.normalized;
            Vector2 forward = Vector2.Dot(headingAlongPath, travel) < 0 ? -hunter.Facing : hunter.Facing;
            float alignment = Vector2.Dot(forward, travel);
            if (alignment > .40f && offset.sqrMagnitude > .0256f)
            {
                Vector2 arc = forward * Mathf.Min(speed * dt * alignment, offset.magnitude * .45f);
                Vector2 next = start + arc;
                if (HunterFits(next, hunter.Facing)
                    && HunterTurnClear(next, hunter.Facing, Vector2.SignedAngle(hunter.Facing, headingAlongPath)))
                {
                    hunter.Position += arc;
                    hunter.Speed = arc.magnitude / dt;
                    hunter.BackingUp = Vector2.Dot(arc, hunter.Facing) < 0;
                    hunter.BlockedTime = 0;
                    return;
                }
            }
            if (hunter.Facing == facingBeforeTurn) RecoverBlockedHunter(hunter, destination, dt);
            return;
        }
        Vector2 delta = Vector2.ClampMagnitude(offset, speed * dt);
        if (!HunterFits(start + delta, hunter.Facing))
        {
            RecoverBlockedHunter(hunter, destination, dt);
            return;
        }
        hunter.Position += delta;
        hunter.Speed = delta.magnitude / dt;
        hunter.BackingUp = Vector2.Dot(delta, hunter.Facing) < 0;
        hunter.BlockedTime = 0;
    }

    private void QueueHunterRoute(Hunter hunter, Stack<Vector2> gridRoute, bool alignHatch)
    {
        var points = gridRoute.GetEnumerator();
        if (!points.MoveNext()) return;
        Vector2 previous = hunter.Position, corner = points.Current;
        while (points.MoveNext())
        {
            Vector2 next = points.Current;
            if (alignHatch || !QueueHunterBend(hunter.Path, previous, corner, next)) hunter.Path.Enqueue(corner);
            previous = corner;
            corner = next;
        }
        hunter.Path.Enqueue(corner);
    }

    private bool QueueHunterBend(Queue<Vector2> path, Vector2 previous, Vector2 corner, Vector2 next)
    {
        Vector2 entry = corner - previous, exit = next - corner;
        float reach = Mathf.Min(1.45f, .44f * Mathf.Min(entry.magnitude, exit.magnitude));
        Vector2 incoming = entry.normalized, outgoing = exit.normalized;
        if (Mathf.Abs(Vector2.Dot(incoming, outgoing)) > .94f) return false;

        for (; reach >= .30f; reach *= .6f)
        {
            Vector2 start = corner - incoming * reach, end = corner + outgoing * reach;
            // Quadratic corner with the original grid junction as its control point.
            Vector2 first = (4 * start + 4 * corner + end) / 9;
            Vector2 second = (start + 4 * corner + 4 * end) / 9;
            Vector2 a = first - start, b = second - first, c = end - second;
            if (!HunterRouteClear(start, first) || !HunterRouteClear(first, second) || !HunterRouteClear(second, end)
                || !HunterTurnClear(start, incoming, Vector2.SignedAngle(incoming, a))
                || !HunterTurnClear(first, a.normalized, Vector2.SignedAngle(a, b))
                || !HunterTurnClear(second, b.normalized, Vector2.SignedAngle(b, c))
                || !HunterTurnClear(end, c.normalized, Vector2.SignedAngle(c, outgoing))) continue;

            path.Enqueue(start);
            path.Enqueue(first);
            path.Enqueue(second);
            path.Enqueue(end);
            return true;
        }
        return false;
    }

    private bool CanLeadHunterPatrolTurn(Hunter hunter, Vector2 corner, Vector2 next)
    {
        Vector2 approach = corner - hunter.Position, exit = next - corner;
        if (approach.sqrMagnitude > 1.1f * 1.1f || exit.sqrMagnitude < 1.44f) return false;
        float angle = Vector2.Dot(approach.normalized, exit.normalized);
        if (angle < -.40f || angle > .92f || Vector2.Dot(hunter.Facing, approach.normalized) < .60f) return false;
        Vector2 lead = corner + exit.normalized * 1.2f;
        return HunterRouteClear(hunter.Position, lead)
            && TryHunterHeading(hunter.Position, hunter.Facing, lead - hunter.Position, out _);
    }

    private Vector2 HunterPatrolDestination(Hunter hunter, Vector2[] route, int index)
    {
        Vector2 anchor = route[index];
        if (hunter.PatrolAnchor != anchor)
        {
            hunter.PatrolAnchor = anchor;
            hunter.PatrolOffset = Vector2.zero;
            // Sample around each open landmark so a second circuit uses a different line.
            float bearing = ++hunter.PatrolVisit * 137.5f;
            Vector2 offset = RotateDirection(Vector2.right, bearing) * .82f;
            if (CanStand(anchor, 1.6f) && CanStand(anchor + offset, 1.35f) && HunterRouteClear(anchor, anchor + offset))
                hunter.PatrolOffset = offset;
        }

        Vector2 destination = anchor + hunter.PatrolOffset;
        return CanStand(destination, HunterRadius) ? destination : anchor;
    }

    private void RecoverBlockedHunter(Hunter hunter, Vector2 target, float dt)
    {
        hunter.BlockedTime += dt;
        if (hunter.BlockedTime < .28f) return;
        hunter.BlockedTime = 0;
        hunter.Repath = 0;
        hunter.Recovering = FindHunterBackstep(hunter, target);
    }

    private Vector2 AlignBridgePassage(Vector2 start, Vector2 destination)
    {
        if (!doors[BridgeGate].Open) return destination;
        const float arrival = .075f;
        bool aligned = Mathf.Abs(start.x - hatchApproach.x) <= .13f;
        bool toBridge = OnBridgeSide(destination);
        bool fromBridge = OnBridgeSide(start);

        // Keep both ends of the body in the same lane until the entire hunter has cleared the jambs.
        if (toBridge && start.y > hatchInterior.y + arrival)
            return fromBridge || aligned && start.y <= hatchApproach.y + arrival ? hatchInterior : hatchApproach;
        if (!toBridge && start.y < hatchApproach.y - arrival && (fromBridge || aligned && start.y >= BridgeHatch.y))
            return !fromBridge || aligned && start.y >= hatchInterior.y - arrival ? hatchApproach : hatchInterior;
        return destination;
    }

    private float LimitHunterLunge(Hunter hunter, float amount)
    {
        // Keep the head and leading shoulder out of the wall while playing the strike in place.
        while (amount > 0 && !CanStand(hunter.Position + hunter.Facing * (HunterBodyOffset + .38f * amount), HunterBodyRadius, true))
            amount = Mathf.Max(0, amount - .25f);
        return amount;
    }

    private bool CanRepel(Hunter hunter, Actor actor) =>
        Near(hunter.Position, actor.Position, 2.5f) && ClearRay(hunter.Position, actor.Position);

    private static void StunHunter(Hunter hunter, float seconds)
    {
        hunter.Stun = seconds;
        hunter.Speed = 0;
        hunter.AttackAge = AttackDuration;
        hunter.SwingTarget = null;
    }
}
