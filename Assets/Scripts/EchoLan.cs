using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using UnityEngine;

public sealed partial class EchoPrototype
{
    private enum RoomMode { Lobby, Practice, Host, Guest }
    private enum ControlAction : byte { Interact, Repel, Console, Adjust, Cable, Lab, Upload, Gate, Broadcast, LeaveDevice, Rail, CameraPulse }
    private const int RoomPort = 8788;
    private const int RoomProtocol = 0x4543484f;
    private const float SyncInterval = .033f;
    private const float InputTimeout = .25f;
    private RoomMode roomMode;
    private TcpListener listener;
    private TcpClient connecting;
    private IAsyncResult connectingResult;
    private EchoLanWire wire;
    private string joinAddress = "", roomStatus = "", localAddresses = "";
    private float handshakeDeadline, lastPacket, nextPacket, lastRemoteInput, roomSnapshotClock;
    private bool roomReady, remoteRunning, remoteConfirm, remoteRepair, automatedReview;
    private Vector2 remoteAxes, guestAxes;
    private bool guestRunning, guestConfirm, guestRepair;
    private readonly Queue<int> pendingRailAdjustments = new Queue<int>();
    private bool Guest => roomMode == RoomMode.Guest;
    private bool Host => roomMode == RoomMode.Host;
    private bool Practice => roomMode == RoomMode.Practice;
    private bool NeedsLobby => !automatedReview && (roomMode == RoomMode.Lobby || (Host || Guest) && !roomReady);
    private bool RemoteInputCurrent => Time.realtimeSinceStartup - lastRemoteInput <= InputTimeout;

    private void HostRoom(int port = RoomPort)
    {
        CloseRoom();
        try
        {
            listener = new TcpListener(IPAddress.Any, port);
            listener.Start(1);
            localAddresses = string.Join("  /  ", NetworkInterface.GetAllNetworkInterfaces()
                .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up && adapter.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses)
                .Select(entry => entry.Address).Where(address => address.AddressFamily == AddressFamily.InterNetwork).Distinct());
            roomMode = RoomMode.Host;
            Restart();
            roomStatus = "等待中控加入";
        }
        catch (Exception error) when (error is SocketException || error is NetworkInformationException)
        {
            CloseRoom();
            roomStatus = "无法创建房间，请检查网络和端口。";
            Debug.LogWarning(error.Message);
        }
    }

    private void JoinRoom(string address, int port = RoomPort)
    {
        CloseRoom();
        if (!IPAddress.TryParse(address.Trim(), out IPAddress ip) || ip.AddressFamily != AddressFamily.InterNetwork)
        { roomStatus = "请输入主机的 IPv4 地址"; return; }
        try
        {
            connecting = new TcpClient(AddressFamily.InterNetwork);
            connectingResult = connecting.BeginConnect(ip, port, null, null);
            handshakeDeadline = Time.realtimeSinceStartup + 7;
            roomMode = RoomMode.Guest;
            Restart();
            role = 1;
            roomStatus = "正在连接";
        }
        catch (SocketException error) { Disconnect(error); }
    }

    private void CloseRoom()
    {
        DropLink();
        listener?.Stop();
        listener = null;
        roomMode = RoomMode.Lobby;
        roomStatus = "";
    }

    private void DropLink()
    {
        wire?.Dispose();
        wire = null;
        connecting?.Close();
        connecting = null;
        connectingResult = null;
        roomReady = remoteRunning = remoteConfirm = guestConfirm = remoteRepair = guestRepair = false;
        remoteAxes = guestAxes = Vector2.zero;
        jointField = jointControl = false;
        jointProgress = 0;
        gateRepairProgress = 0;
        pendingRailAdjustments.Clear();
        nextPacket = 0;
    }

    private void Disconnect(Exception error)
    {
        DropLink();
        if (Guest) roomMode = RoomMode.Lobby;
        roomStatus = Host ? "中控断开。再次加入可继续。" : "连接中断。请检查地址和局域网。";
        Debug.LogWarning(error.Message);
    }

    private void PollRoom()
    {
        if (!Host && !Guest) return;
        float now = Time.realtimeSinceStartup;
        try
        {
            if (Host && listener != null && listener.Pending())
            {
                TcpClient incoming = listener.AcceptTcpClient();
                if (wire == null) { wire = new EchoLanWire(incoming); lastPacket = now; }
                else incoming.Close();
            }
            if (Guest && connectingResult != null)
            {
                if (connectingResult.IsCompleted)
                {
                    connecting.EndConnect(connectingResult);
                    wire = new EchoLanWire(connecting);
                    connecting = null;
                    connectingResult = null;
                    lastPacket = now;
                }
                else if (now > handshakeDeadline) throw new IOException("LAN connection timed out.");
            }
            if (wire == null) return;
            foreach (byte[] message in wire.Read())
            {
                using var reader = new BinaryReader(new MemoryStream(message));
                if (reader.ReadInt32() != RoomProtocol)
                {
                    Disconnect(new IOException("Room version mismatch."));
                    roomStatus = "试玩版本不一致，请两端都更新后重连。";
                    return;
                }
                byte type = reader.ReadByte();
                lastPacket = now;
                if (Host && type == 1)
                {
                    ReadRemoteInput(reader);
                    lastRemoteInput = now;
                    roomReady = true;
                }
                else if (Host && type == 2 && roomReady && !failed && step != Step.Escaped) ReadRemoteAction(reader);
                else if (Guest && type == 3)
                {
                    ApplyRoomSnapshot(reader);
                    if (!roomReady) ResetGameAudio();
                    roomReady = true;
                }
                else if (!(Host && type == 2)) throw new IOException("Unexpected room packet.");
            }
            if (now - lastPacket > 4) throw new IOException("Room stopped responding.");
        }
        catch (Exception e) when (e is IOException || e is SocketException || e is ObjectDisposedException) { Disconnect(e); }
    }

    private void SendRoomState()
    {
        float now = Time.realtimeSinceStartup;
        if (wire == null || Host && !roomReady || now < nextPacket) return;
        nextPacket = now + SyncInterval;
        if (Guest) SendRoom(1, writer =>
        {
            WriteVector(writer, guestAxes);
            writer.Write(control.Yaw);
            writer.Write(control.Pitch);
            writer.Write(guestRunning);
            writer.Write(guestConfirm);
            writer.Write(guestRepair);
        });
        else if (Host) SendRoom(3, WriteRoomSnapshot);
    }

    private bool RouteGuest(ControlAction action, int a = 0, int b = 0)
    {
        if (!Guest) return false;
        if (roomReady && Playing) SendRoom(2, writer => { writer.Write((byte)action); writer.Write((byte)a); writer.Write((byte)b); });
        return true;
    }

    private void SendRoom(byte kind, Action<BinaryWriter> encode)
    {
        if (wire == null) return;
        try { wire.Send(writer => { writer.Write(RoomProtocol); writer.Write(kind); encode(writer); }); }
        catch (Exception e) when (e is IOException || e is SocketException || e is ObjectDisposedException) { Disconnect(e); }
    }

    private void ReadRemoteInput(BinaryReader reader)
    {
        Vector2 axes = ReadVector(reader);
        float yaw = reader.ReadSingle(), pitch = reader.ReadSingle();
        if (!Finite(axes.x) || !Finite(axes.y) || !Finite(yaw) || !Finite(pitch)) throw new IOException("Invalid controller input.");
        remoteAxes = Vector2.ClampMagnitude(axes, 1);
        control.Yaw = Mathf.Repeat(yaw, 360);
        control.Pitch = Mathf.Clamp(pitch, -78, 78);
        remoteRunning = reader.ReadBoolean();
        remoteConfirm = reader.ReadBoolean();
        remoteRepair = reader.ReadBoolean();
    }

    private void ReadRemoteAction(BinaryReader reader)
    {
        var action = (ControlAction)reader.ReadByte();
        int a = reader.ReadByte(), b = reader.ReadByte();
        int localRole = role;
        role = 1;
        try
        {
            switch (action)
            {
                case ControlAction.Interact: InteractFromView(); break;
                case ControlAction.LeaveDevice: LeaveDevice(); break;
                case ControlAction.Repel when !Tactical: Repel(); break;
                case ControlAction.Console when a >= 2 && a <= 5 && a != 3: HandleConsole(a); break;
                case ControlAction.Adjust when a < CircuitCount: AdjustPuzzle(a); break;
                case ControlAction.Cable when a < 4 && b >= 1 && b <= 4: ChooseCablePort(a, b); break;
                case ControlAction.Lab when a < 2 && b < ChannelCount: ChooseLabChannel(a, b); break;
                case ControlAction.Upload: SendConfiguration(); break;
                case ControlAction.Gate: ToggleBridgeGate(); break;
                case ControlAction.Broadcast: StartRoomBroadcast(a); break;
                case ControlAction.Rail when a <= 1 && CanCorrectModuleRail && pendingRailAdjustments.Count < 6:
                    pendingRailAdjustments.Enqueue(a == 0 ? -1 : 1);
                    break;
                case ControlAction.CameraPulse: FireCameraPulse(new Vector2(a / 5f, b / 5f)); break;
            }
        }
        finally { role = localRole; }
    }

    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    private static void WriteVector(BinaryWriter writer, Vector2 vector) { writer.Write(vector.x); writer.Write(vector.y); }
    private static Vector2 ReadVector(BinaryReader reader) => new Vector2(reader.ReadSingle(), reader.ReadSingle());

    private void WriteRoomSnapshot(BinaryWriter writer)
    {
        writer.Write((byte)step);
        writer.Write(clock);
        writer.Write(toneTime);
        writer.Write(tone);
        foreach (int value in new[] { energy, health, charges, controlHp, controlStunCharges, cableIssueMask,
                     powerMask, powerIssueMask, labCursor, labIssueMask }) writer.Write(value);
        foreach (float value in new[] { cameraPulseReadyAt, cameraPulseFlashUntil, countdown, generatorStart, generatorLockedUntil,
                     jointProgress }) writer.Write(value);
        foreach (bool value in new[] { panel, wiring, wiringSent, powerRequested, powerSent, labRequested, labSent,
                     failed, jointField, jointControl, moduleInstalled }) writer.Write(value);
        writer.Write((byte)incursion);
        foreach (int output in cableOutputs) writer.Write(output);
        foreach (int entry in labEntries) writer.Write(entry);
        // Only the operator's legend, circuits and thresholds cross the wire.
        foreach (int port in cableBasePorts) writer.Write((byte)port);
        for (int i = 0; i < CircuitCount; i++) { writer.Write((byte)busAmps[i]); writer.Write((byte)busTypes[i]); }
        writer.Write((byte)activeEchoThreshold);
        writer.Write((byte)isolationEchoThreshold);
        writer.Write((byte)leakPressureThreshold);
        writer.Write(labLeakHighEcho);
        WriteNetworkActor(writer, field);
        WriteNetworkActor(writer, control);
        foreach (Door door in doors.Values) { writer.Write(door.Open); writer.Write(door.Progress); }
        foreach (HidingLocker locker in hidingLockers) writer.Write(locker.Open);
        WriteNetworkHunter(writer, cargoHunter);
        writer.Write(field.FootstepNumber);
        writer.Write(field.FootstepRunWeight);
        writer.Write(control.FootstepNumber);
        writer.Write(control.FootstepRunWeight);
        writer.Write(generatorResultNumber);
        writer.Write(generatorSucceeded);
        writer.Write((byte)broadcastFeed);
        writer.Write(broadcastRemaining);
        writer.Write(broadcastArrived);
        writer.Write(powerDrainRemaining);
        writer.Write((byte)bridgeGateIntegrity);
        writer.Write(gateRepairProgress);
        writer.Write(gateImpactNumber);
        writer.Write(generatorZoneStart);
        writer.Write(generatorSpeed);
        writer.Write(generatorPhase);
        writer.Write(faultNumber);
        writer.Write((byte)faultSite);
        WriteVector(writer, faultPosition);
        writer.Write(puzzleResultNumber);
        writer.Write(puzzleResultUntil);
        writer.Write(puzzlePassed);
        writer.Write((byte)puzzleResultStep);
        writer.Write(puzzleResultDetail);
        writer.Write(modulePickupProgress);
        writer.Write(moduleRailOffset);
        writer.Write(moduleRailJammed);
        WriteVector(writer, cameraPulseTarget);
        writer.Write(cameraPulseNumber);
        writer.Write(cameraPulseHit);
        writer.Write(cargoSealUntil);
        writer.Write(cargoSealReadyAt);
        writer.Write(authorizationUntil);
        writer.Write(authorizationProgress);
        writer.Write(moduleNoisePendingUntil);
        writer.Write(moduleNoiseUntil);
    }

    private void ApplyRoomSnapshot(BinaryReader reader)
    {
        step = (Step)reader.ReadByte();
        clock = roomSnapshotClock = reader.ReadSingle();
        toneTime = reader.ReadSingle();
        tone = reader.ReadString();
        energy = reader.ReadInt32(); health = reader.ReadInt32(); charges = reader.ReadInt32();
        controlHp = reader.ReadInt32(); controlStunCharges = reader.ReadInt32(); cableIssueMask = reader.ReadInt32();
        powerMask = reader.ReadInt32(); powerIssueMask = reader.ReadInt32(); labCursor = reader.ReadInt32(); labIssueMask = reader.ReadInt32();
        cameraPulseReadyAt = reader.ReadSingle(); cameraPulseFlashUntil = reader.ReadSingle(); countdown = reader.ReadSingle();
        generatorStart = reader.ReadSingle(); generatorLockedUntil = reader.ReadSingle();
        jointProgress = reader.ReadSingle();
        panel = reader.ReadBoolean(); wiring = reader.ReadBoolean(); wiringSent = reader.ReadBoolean();
        if (!panel) { monitor = 0; cameraPulseAiming = false; }
        powerRequested = reader.ReadBoolean(); powerSent = reader.ReadBoolean(); labRequested = reader.ReadBoolean(); labSent = reader.ReadBoolean();
        failed = reader.ReadBoolean();
        jointField = reader.ReadBoolean(); jointControl = reader.ReadBoolean();
        moduleInstalled = reader.ReadBoolean(); incursion = (Incursion)reader.ReadByte();
        for (int i = 0; i < cableOutputs.Length; i++) cableOutputs[i] = reader.ReadInt32();
        for (int i = 0; i < labEntries.Length; i++) labEntries[i] = reader.ReadInt32();
        for (int i = 0; i < cableBasePorts.Length; i++) cableBasePorts[i] = reader.ReadByte();
        for (int i = 0; i < CircuitCount; i++) { busAmps[i] = reader.ReadByte(); busTypes[i] = reader.ReadByte(); }
        activeEchoThreshold = reader.ReadByte();
        isolationEchoThreshold = reader.ReadByte();
        leakPressureThreshold = reader.ReadByte();
        labLeakHighEcho = reader.ReadBoolean();
        ReadNetworkActor(reader, field);
        ReadNetworkActor(reader, control);
        foreach (Door door in doors.Values) { door.Open = reader.ReadBoolean(); door.Progress = reader.ReadSingle(); }
        foreach (HidingLocker locker in hidingLockers) locker.Open = reader.ReadBoolean();
        ReadNetworkHunter(reader, cargoHunter);
        field.FootstepNumber = reader.ReadByte();
        field.FootstepRunWeight = reader.ReadByte();
        control.FootstepNumber = reader.ReadByte();
        control.FootstepRunWeight = reader.ReadByte();
        generatorResultNumber = reader.ReadByte();
        generatorSucceeded = reader.ReadBoolean();
        broadcastFeed = reader.ReadByte();
        broadcastRemaining = reader.ReadSingle();
        broadcastArrived = reader.ReadBoolean();
        powerDrainRemaining = reader.ReadSingle();
        bridgeGateIntegrity = reader.ReadByte();
        gateRepairProgress = reader.ReadSingle();
        gateImpactNumber = reader.ReadByte();
        generatorZoneStart = reader.ReadSingle();
        generatorSpeed = reader.ReadSingle();
        generatorPhase = reader.ReadSingle();
        faultNumber = reader.ReadByte();
        faultSite = (FaultSite)reader.ReadByte();
        faultPosition = ReadVector(reader);
        puzzleResultNumber = reader.ReadByte();
        puzzleResultUntil = reader.ReadSingle();
        puzzlePassed = reader.ReadBoolean();
        puzzleResultStep = (Step)reader.ReadByte();
        puzzleResultDetail = reader.ReadString();
        modulePickupProgress = reader.ReadSingle();
        moduleRailOffset = reader.ReadSingle();
        moduleRailJammed = reader.ReadBoolean();
        cameraPulseTarget = ReadVector(reader);
        cameraPulseNumber = reader.ReadByte();
        cameraPulseHit = reader.ReadBoolean();
        cargoSealUntil = reader.ReadSingle();
        cargoSealReadyAt = reader.ReadSingle();
        authorizationUntil = reader.ReadSingle();
        authorizationProgress = reader.ReadSingle();
        moduleNoisePendingUntil = reader.ReadSingle();
        moduleNoiseUntil = reader.ReadSingle();
    }

    private static void WriteNetworkActor(BinaryWriter writer, Actor actor)
    {
        WriteVector(writer, actor.Position); writer.Write(actor.Yaw); writer.Write(actor.Pitch); writer.Write(actor.MotionPhase);
        writer.Write(actor.MotionBlend); writer.Write(actor.BodyYaw); writer.Write(actor.RunBlend);
        writer.Write(actor.Gear.Number); writer.Write((byte)actor.Gear.Move);
        writer.Write(actor.Stamina); writer.Write(actor.Exhausted); writer.Write(actor.HidingLocker);
    }

    private void ReadNetworkActor(BinaryReader reader, Actor actor)
    {
        actor.Position = ReadVector(reader);
        float yaw = reader.ReadSingle(), pitch = reader.ReadSingle();
        if (actor != control || !roomReady) { actor.Yaw = yaw; actor.Pitch = pitch; }
        actor.MotionPhase = reader.ReadSingle();
        actor.MotionBlend = reader.ReadSingle();
        actor.BodyYaw = reader.ReadSingle();
        actor.RunBlend = reader.ReadSingle();
        byte gearNumber = reader.ReadByte();
        var gearMove = (GearMove)reader.ReadByte();
        actor.Stamina = reader.ReadSingle(); actor.Exhausted = reader.ReadBoolean();
        int locker = reader.ReadInt32();
        if (actor.HidingLocker != locker) actor.LockerLook = Vector2.zero;
        actor.HidingLocker = locker;
        if (gearNumber != actor.Gear.Number)
        {
            actor.Gear.Number = gearNumber;
            if (roomReady && gearMove != GearMove.None) StartGearMove(actor, gearMove);
        }
        actor.Root.position = World(actor.Position);
        if (actor.MotionBlend > 0) ApplyCrewPose(actor);
    }

    private void WriteNetworkHunter(BinaryWriter writer, Hunter hunter)
    {
        writer.Write((byte)hunter.Form);
        WriteVector(writer, hunter.Position); WriteVector(writer, hunter.Facing);
        writer.Write(hunter.Speed); writer.Write(hunter.Stun); writer.Write(hunter.AttackAge);
        writer.Write(hunter.BackingUp);
        writer.Write((byte)(hunter.Target == field ? 1 : hunter.Target == control ? 2 : 0));
    }

    private void ReadNetworkHunter(BinaryReader reader, Hunter hunter)
    {
        var form = (HunterForm)reader.ReadByte();
        if (form != HunterForm.Faceless && form != HunterForm.Quadruped) throw new IOException("Invalid hunter form.");
        SelectHunterForm(hunter, form);
        hunter.Position = ReadVector(reader); hunter.Facing = ReadVector(reader);
        hunter.Speed = reader.ReadSingle(); hunter.Stun = reader.ReadSingle(); hunter.AttackAge = reader.ReadSingle();
        hunter.BackingUp = reader.ReadBoolean();
        hunter.Target = reader.ReadByte() switch { 1 => field, 2 => control, _ => null };
        if (hunter.Facing.sqrMagnitude > .001f) hunter.Root.rotation = Quaternion.LookRotation(World(hunter.Facing));
    }
}
