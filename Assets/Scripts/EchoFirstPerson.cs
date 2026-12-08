using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class EchoPrototype
{
    private const float EyeHeight = 1.64f;
    private const float DefaultMouseSensitivity = 1.65f;
    private const float MinMouseSensitivity = .75f;
    private const float MaxMouseSensitivity = 3f;
    private const float DefaultFieldOfView = 60f;
    private const float MinFieldOfView = 55f;
    private const float MaxFieldOfView = 68f;
    private const string MouseSensitivityKey = "Echo.MouseSensitivity";
    private const string FieldOfViewKey = "Echo.VerticalFieldOfView";
    private float mouseSensitivity, playerFieldOfView;
    private Vector2 guestCameraPosition, guestCameraVelocity, guestCameraTarget;
    private Actor guestCameraActor;
    private bool fieldTerminalOpen;
    private GameObject deckCeiling;
    private Camera monitorBackdrop;
    private Light monitorFill;
    private bool UsingFieldTerminal => role == 0 && fieldTerminalOpen && AtPuzzleTerminal;
    private bool DeviceOpen => Tactical || UsingFieldTerminal;
    private bool MonitorView => Tactical && monitor != 0;
    private bool CanLook => Playing && !NeedsLobby && !mapOpen && !Tactical && !UsingFieldTerminal;

    private static readonly Vector2[] Equipment = {
        new Vector2(9.2f, 4.45f), new Vector2(20.15f, 16.25f), new Vector2(37.6f, 20.5f),
        new Vector2(47.8f, 6.5f), new Vector2(63.1f, 15.4f), new Vector2(63.1f, 20.8f),
        new Vector2(9.2f, 4.45f), new Vector2(8, 32.15f)
    };

    private void Look(float horizontal, float vertical)
    {
        Actor actor = Selected;
        if (actor.HidingLocker >= 0)
        {
            actor.LockerLook.x = Mathf.Clamp(actor.LockerLook.x + horizontal * mouseSensitivity, -26f, 26f);
            actor.LockerLook.y = Mathf.Clamp(actor.LockerLook.y - vertical * mouseSensitivity, -4f, 4f);
            return;
        }
        actor.Yaw = Mathf.Repeat(actor.Yaw + horizontal * mouseSensitivity, 360);
        actor.Pitch = Mathf.Clamp(actor.Pitch - vertical * mouseSensitivity, -78f, 78f);
    }

    private static Vector2 CameraRelativeMove(float horizontal, float vertical, float yaw)
    {
        Vector2 input = Vector2.ClampMagnitude(new Vector2(horizontal, vertical), 1);
        float angle = yaw * Mathf.Deg2Rad;
        Vector2 forward = new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle));
        Vector2 right = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        return forward * input.y + right * input.x;
    }

    private void SyncCursor()
    {
        bool capture = field != null && Application.isFocused && CanLook;
        CursorLockMode desired = capture ? CursorLockMode.Locked : CursorLockMode.None;
        if (Cursor.lockState != desired) Cursor.lockState = desired;
        Cursor.visible = !capture;
    }

    private void OnApplicationFocus(bool focused)
    {
        if (focused) SyncCursor();
        else ReleaseCursor();
    }

    private void OnDisable()
    {
        ReleaseCursor();
        OnDemandRendering.renderFrameInterval = 1;
    }

    private static void ReleaseCursor()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void FrameCamera(float dt = 0)
    {
        Actor actor = Selected;
        bool monitorView = MonitorView;
        Vector2 viewPosition = monitorView ? actor.Position : FirstPersonViewPosition(actor, dt);
        Quaternion viewAim = ViewAim(actor);
        shipAudioListener.SetPositionAndRotation(World(viewPosition, EyeHeight),
            actor.HidingLocker >= 0 ? viewAim : Quaternion.Euler(0, actor.Yaw, 0));
        UpdateRenderCost(monitorView);
        monitorFill.enabled = monitorView;
        monitorBackdrop.enabled = monitorView;
        deckCeiling.SetActive(!monitorView);
        UpdateBroadcastTerminalLights(monitorView);
        AimShoulderLamp(actor, viewPosition, viewAim);
        Actor teammate = actor == field ? control : field;
        AimShoulderLamp(teammate, teammate.Position, ViewAim(teammate));
        camera3D.orthographic = monitorView;
        foreach (Renderer part in field.Body) part.forceRenderingOff = !monitorView && role == 0;
        foreach (Renderer part in control.Body) part.forceRenderingOff = !monitorView && role == 1;
        if (monitorView)
        {
            guestCameraActor = null;
            Rect bounds = MonitorCoverage;
            float scale = HudScale;
            float width = Screen.width / scale, height = Screen.height / scale;
            Rect frame = MonitorFrame(width, height);
            camera3D.rect = new Rect(frame.x / width, 1 - frame.yMax / height, frame.width / width, frame.height / height);
            camera3D.aspect = bounds.width / bounds.height;
            camera3D.orthographicSize = bounds.height * .5f;
            camera3D.transform.SetPositionAndRotation(World(bounds.center, 16), Quaternion.Euler(90, 0, 0));
            return;
        }
        if (camera3D.rect != new Rect(0, 0, 1, 1))
        {
            camera3D.rect = new Rect(0, 0, 1, 1);
            camera3D.ResetAspect();
        }
        camera3D.fieldOfView = playerFieldOfView;
        camera3D.transform.SetPositionAndRotation(World(viewPosition, EyeHeight), viewAim);
    }

    private Vector2 FirstPersonViewPosition(Actor actor, float dt)
    {
        if (actor.HidingLocker >= 0)
        {
            guestCameraActor = null;
            return hidingLockers[actor.HidingLocker].Peek;
        }
        if (!Guest || !roomReady)
        {
            guestCameraActor = null;
            return actor.Position;
        }

        // An immediate redraw must use the same interpolated pose as the rendered frame.
        if (guestCameraActor != actor || (guestCameraTarget - actor.Position).sqrMagnitude >= 4f)
        {
            guestCameraPosition = actor.Position;
            guestCameraVelocity = Vector2.zero;
        }
        else if (dt > 0)
            guestCameraPosition = Vector2.SmoothDamp(guestCameraPosition, actor.Position,
                ref guestCameraVelocity, .06f, Mathf.Infinity, dt);

        guestCameraActor = actor;
        guestCameraTarget = actor.Position;
        return guestCameraPosition;
    }

    private void UpdateRenderCost(bool monitorView)
    {
        // Throttle presentation only. The host still runs simulation and packet sync at full speed.
        int interval = automatedReview || measuringFrames ? 1 : !Application.isFocused ? 4 : NeedsLobby || paused ? 2 : 1;
        if (OnDemandRendering.renderFrameInterval != interval) OnDemandRendering.renderFrameInterval = interval;

        bool sceneShadows = !monitorView && !NeedsLobby;
        LightShadows main = sceneShadows ? LightShadows.Soft : LightShadows.None;
        LightShadows fieldLamp = sceneShadows && role == 0 ? LightShadows.Hard : LightShadows.None;
        LightShadows controlLamp = sceneShadows && role == 1 ? LightShadows.Hard : LightShadows.None;
        if (deckLight.shadows != main) deckLight.shadows = main;
        if (field.ShoulderLamp.shadows != fieldLamp) field.ShoulderLamp.shadows = fieldLamp;
        if (control.ShoulderLamp.shadows != controlLamp) control.ShoulderLamp.shadows = controlLamp;
    }

    private Light MakeShoulderLamp(string actorName)
    {
        var lamp = new GameObject(actorName + " / 右肩手电筒").AddComponent<Light>();
        lamp.transform.SetParent(transform, false);
        lamp.type = LightType.Spot;
        lamp.color = new Color(.94f, .97f, 1);
        lamp.intensity = 2.65f;
        lamp.range = 17;
        lamp.spotAngle = 56;
        lamp.renderMode = LightRenderMode.ForcePixel;
        lamp.shadows = LightShadows.Hard;
        lamp.shadowResolution = LightShadowResolution.Low;
        var housing = MaterialFor("Lamp housing", new Color(.17f, .19f, .22f));
        var lens = MaterialFor("Lamp lens electronics", new Color(.62f, .78f, .92f));
        Part("灯身", lamp.transform, PrimitiveType.Cube, new Vector3(0, 0, -.073f), new Vector3(.106f, .09f, .16f), housing)
            .GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        Part("灯罩", lamp.transform, PrimitiveType.Cube, new Vector3(0, 0, .005f), new Vector3(.077f, .066f, .012f), lens)
            .GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        return lamp;
    }

    private Quaternion ViewAim(Actor actor)
    {
        if (actor.HidingLocker < 0) return Quaternion.Euler(actor.Pitch, actor.Yaw, 0);
        Vector2 front = hidingLockers[actor.HidingLocker].Front;
        return Quaternion.LookRotation(World(front)) * Quaternion.Euler(actor.LockerLook.y, actor.LockerLook.x, 0);
    }

    private static void AimShoulderLamp(Actor actor, Vector2 position, Quaternion aim)
    {
        bool visible = actor.HidingLocker < 0;
        GameObject lamp = actor.ShoulderLamp.gameObject;
        if (lamp.activeSelf != visible) lamp.SetActive(visible);
        if (!visible) return;
        Quaternion heading = Quaternion.Euler(0, actor.Yaw, 0);
        Vector3 shoulder = World(position, 1.41f) + heading * new Vector3(.25f, 0, .12f);
        actor.ShoulderLamp.transform.SetPositionAndRotation(shoulder, aim);
    }

    private (Vector2 point, float height, string label)? NearbyEquipment()
    {
        Vector2 pos = Selected.Position;
        if (role == 1 && AtBridge && step < Step.Launch) return (ReaderPosition, ReaderHeight, "刷卡登录主控台");
        if (step == Step.Launch && Near(pos, markers[7].Position, 2)) return FieldTaskEquipment(7);
        if (role != 0) return null;
        if (AtCargoSideRelease)
            return (doors["C-Side"].Center, 1.30f, "释放应急侧门");
        if (AtLogisticsClonePod)
            return (LogisticsClonePod, ClonePodInteractHeight, "查看克隆舱状态");
        if (AtLogisticsCharger)
            return (LogisticsCharger, 1.20f, charges == FieldMaxCharges ? "电击枪充能已满" : $"给电击枪充电 · {LogisticsRechargeCost} 格蓄电");
        int index = (int)step;
        if (index >= 1 && index <= 5 && Near(pos, markers[index].Position, index == 1 ? 1.85f : 1.65f))
            return FieldTaskEquipment(index);
        return null;
    }

    private (Vector2 point, float height, string label) FieldTaskEquipment(int index)
    {
        string label = step switch
        {
            Step.Wiring => "接入货舱接线台",
            Step.Cargo => moduleRailJammed ? "滑轨卡住" : "抽拉动力模块",
            Step.Power => moduleInstalled ? "接入配电终端" : "安装动力模块",
            Step.Authorization => AuthorizationArmed ? "保持授权传输" : "等待中控发起授权",
            Step.Isolation => "接入样品隔离台",
            Step.Launch => "操作发射台",
            _ => markers[index].Label
        };
        float height = step == Step.Isolation ? SampleIsolationAimHeight : step == Step.Cargo ? .82f : 1.05f;
        return (Equipment[index], height, label);
    }

    private bool FacingEquipment(Vector2 point, float height)
    {
        Vector3 offset = World(point, height) - World(Selected.Position, EyeHeight);
        if (new Vector2(offset.x, offset.z).sqrMagnitude < .12f) return true;
        Vector3 forward = Quaternion.Euler(Selected.Pitch, Selected.Yaw, 0) * Vector3.forward;
        return Vector3.Dot(forward, offset.normalized) >= .72f;
    }

    private void InteractFromView()
    {
        if (Tactical || (UsingFieldTerminal && !PuzzleSent)) { LeaveDevice(); return; }
        if (UsingFieldTerminal)
        {
            if (Practice) ValidateConfiguration();
            return;
        }
        if (RouteGuest(ControlAction.Interact)) return;
        if (TryUseHidingLocker()) return;
        if (UsingFieldTerminal) return;
        var target = NearbyEquipment();
        if (!target.HasValue) { Tell("靠近设备后，用准星对准并按 E。", 2); return; }
        var equipment = target.Value;
        if (FacingEquipment(equipment.point, equipment.height)) Interact();
        else Tell("转向设备，把准星对准它再按 E。", 2);
    }

    private void LeaveDevice()
    {
        if (RouteGuest(ControlAction.LeaveDevice)) return;
        if (Tactical) { panel = false; monitor = 0; generatorStart = -1; cameraPulseAiming = false; }
        else if (UsingFieldTerminal) fieldTerminalOpen = false;
    }

    private void BuildFirstPersonCeiling()
    {
        deckCeiling = new GameObject("第一人称舱顶");
        deckCeiling.transform.SetParent(transform, false);
        Material panelMaterial = MaterialFor("Ceiling liner", new Color(.32f, .35f, .37f));
        panelMaterial.EnableKeyword("_EMISSION");
        panelMaterial.SetColor("_EmissionColor", new Color(.043f, .051f, .057f));
        Material beamMaterial = MaterialFor("Ceiling conduit", new Color(.15f, .19f, .22f));
        Material lampMaterial = MaterialFor("Ceiling fixture", new Color(.78f, .76f, .68f));
        foreach (Rect floor in floors)
        {
            AddCeilingPiece("顶板", World(floor.center, 3.17f), new Vector3(floor.width, .20f, floor.height), panelMaterial);
            bool alongX = floor.width >= floor.height;
            float depth = alongX ? floor.height : floor.width;
            float length = alongX ? floor.width : floor.height;
            int count = Mathf.Max(1, Mathf.RoundToInt(length / 4.5f));
            for (int i = 0; i < count; i++)
            {
                float offset = (i + .5f) * length / count - length / 2;
                Vector2 point = floor.center + (alongX ? Vector2.right : Vector2.up) * offset;
                Vector3 beam = alongX ? new Vector3(.18f, .16f, depth) : new Vector3(depth, .16f, .18f);
                AddCeilingPiece("加强筋", World(point, 3.01f), beam, beamMaterial);
                if (floor == roomBounds[0] && AddRestKitLamp(point, alongX)) continue;
                Vector3 lamp = alongX ? new Vector3(.13f, .046f, Mathf.Min(depth * .6f, 3f))
                    : new Vector3(Mathf.Min(depth * .6f, 3f), .046f, .13f);
                AddCeilingPiece("灯带", World(point, 2.91f), lamp, lampMaterial);
            }
        }
    }

    private void AddCeilingPiece(string label, Vector3 pos, Vector3 size, Material material)
    {
        GameObject piece = Part(label, deckCeiling.transform, PrimitiveType.Cube, pos, size, material);
        piece.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
    }
}
