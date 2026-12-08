using System.Collections.Generic;
using UnityEngine;

public sealed partial class EchoPrototype
{
    public TextAsset hidingLockerShell, hidingLockerFrame, hidingLockerFace, hidingLockerDoor;
    public TextAsset hidingLockerRightFace, hidingLockerRightDoor;
    private readonly List<HidingLocker> hidingLockers = new List<HidingLocker>();
    private Mesh lockerShellMesh, lockerFrameMesh, lockerFaceMesh, lockerDoorMesh, lockerRightFaceMesh, lockerRightDoorMesh;
    private Material lockerInterior;

    private sealed class HidingLocker
    {
        public Vector2 Center, Front;
        public float Depth, Angle, AutoClose;
        public Transform LeftHinge, RightHinge;
        public bool Open;
        public Vector2 Exit => Center + Front * (Depth * .5f + PlayerRadius + .17f);
        public Vector2 Peek => Center + Front * (Depth * .15f);

        public void ApplyDoorAngle()
        {
            LeftHinge.localRotation = Quaternion.Euler(0, -Angle, 0);
            RightHinge.localRotation = Quaternion.Euler(0, Angle, 0);
        }
    }

    private void AddHidingLocker(Rect footprint, string label, float yaw)
    {
        if (lockerShellMesh == null)
        {
            lockerShellMesh = ReadArtworkMesh(hidingLockerShell);
            lockerFrameMesh = ReadArtworkMesh(hidingLockerFrame);
            lockerFaceMesh = ReadArtworkMesh(hidingLockerFace);
            lockerDoorMesh = ReadArtworkMesh(hidingLockerDoor);
            lockerRightFaceMesh = ReadArtworkMesh(hidingLockerRightFace);
            lockerRightDoorMesh = ReadArtworkMesh(hidingLockerRightDoor);
            lockerInterior = MaterialFor("Locker interior", new Color(.19f, .23f, .24f));
        }
        var cabinet = new GameObject(label).transform;
        cabinet.SetParent(deckProps, false);
        cabinet.SetLocalPositionAndRotation(World(footprint.center), Quaternion.Euler(0, yaw, 0));
        Vector3 scale = new Vector3(footprint.width / .74177f, 2.1f, footprint.height / .43878f);
        LockerPart(cabinet, "柜体", lockerShellMesh, lockerInterior, scale, Vector3.zero);
        LockerPart(cabinet, "固定门框", lockerFrameMesh, crewLockerMaterial, scale, Vector3.zero);
        Transform left = AddLockerLeaf(cabinet, "左柜门铰链", -.29f, scale, lockerFaceMesh, lockerDoorMesh);
        Transform right = AddLockerLeaf(cabinet, "右柜门铰链", .29f, scale, lockerRightFaceMesh, lockerRightDoorMesh);
        hidingLockers.Add(new HidingLocker { Center = footprint.center, Depth = footprint.height,
            Front = yaw == 0 ? Vector2.down : Vector2.up, LeftHinge = left, RightHinge = right });
    }

    private Transform AddLockerLeaf(Transform cabinet, string name, float hingeX, Vector3 scale, Mesh face, Mesh lining)
    {
        var hinge = new GameObject(name).transform;
        hinge.SetParent(cabinet, false);
        Vector3 pivot = Vector3.Scale(new Vector3(hingeX, 0, .157f), scale);
        hinge.localPosition = pivot;
        LockerPart(hinge, "柜门原饰面", face, crewLockerMaterial, scale, -pivot);
        LockerPart(hinge, "柜门内侧", lining, lockerInterior, scale, -pivot);
        return hinge;
    }

    private static void LockerPart(Transform parent, string name, Mesh mesh, Material material, Vector3 scale, Vector3 offset)
    {
        var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        part.transform.SetParent(parent, false);
        part.transform.localPosition = offset;
        part.transform.localScale = scale;
        part.GetComponent<MeshFilter>().sharedMesh = mesh;
        part.GetComponent<MeshRenderer>().sharedMaterial = material;
    }

    private void ResetHidingLockers()
    {
        field.HidingLocker = control.HidingLocker = -1;
        field.LockerLook = control.LockerLook = Vector2.zero;
        foreach (HidingLocker locker in hidingLockers)
        {
            locker.Open = false;
            locker.Angle = locker.AutoClose = 0;
            locker.ApplyDoorAngle();
        }
    }

    private void UpdateHidingLockers(float dt)
    {
        foreach (HidingLocker locker in hidingLockers)
        {
            if (!Guest && locker.AutoClose > 0 && Playing)
            {
                locker.AutoClose = Mathf.Max(0, locker.AutoClose - dt);
                if (locker.AutoClose == 0) locker.Open = false;
            }
            locker.Angle = Mathf.MoveTowards(locker.Angle, locker.Open ? 94 : 0, 330 * dt);
            locker.ApplyDoorAngle();
        }
    }

    private int NearbyHidingLocker()
    {
        for (int i = 0; i < hidingLockers.Count; i++)
        {
            HidingLocker locker = hidingLockers[i];
            Vector2 offset = Selected.Position - locker.Center;
            if (offset.sqrMagnitude <= 1.65f * 1.65f && Vector2.Dot(offset, locker.Front) > locker.Depth * .38f
                && ClearRay(Selected.Position, locker.Exit) && FacingEquipment(locker.Center, 1.45f)) return i;
        }
        return -1;
    }

    private bool TryUseHidingLocker()
    {
        Actor actor = Selected;
        int index = actor.HidingLocker >= 0 ? actor.HidingLocker : NearbyHidingLocker();
        if (index < 0) return false;
        HidingLocker locker = hidingLockers[index];
        Actor teammate = actor == field ? control : field;
        if (teammate.HidingLocker == index)
        {
            Tell("这个柜子已有人。", 2);
            return true;
        }
        if (actor.HidingLocker == index)
        {
            if (!CanStand(locker.Exit, PlayerRadius) || Near(locker.Exit, teammate.Position, PlayerRadius * 2)
                || Near(locker.Exit, cargoHunter.Position, HunterContactRadius))
            {
                Tell("柜门外有阻挡。", 2);
                return true;
            }
            actor.HidingLocker = -1;
            actor.Position = locker.Exit;
            locker.Open = true;
            locker.AutoClose = 1.15f;
        }
        else if (!locker.Open)
        {
            locker.Open = true;
            locker.AutoClose = 0;
            return true;
        }
        else
        {
            if (locker.Angle < 70) return true;
            if (cargoHunter.Stun <= 0 && cargoHunter.Target == actor
                && (HunterSees(cargoHunter, actor) || Near(cargoHunter.Position, actor.Position, 2.3f)))
            {
                Tell("实验体盯着你，先甩开它。", 2);
                return true;
            }
            actor.HidingLocker = index;
            actor.LockerLook = Vector2.zero;
            actor.Position = locker.Center;
            locker.Open = false;
            locker.AutoClose = 0;
        }
        actor.FootstepRange = actor.SprintBlend = 0;
        PlaceActor(actor, Vector2.zero, 0);
        return true;
    }
}
