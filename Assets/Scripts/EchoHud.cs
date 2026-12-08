using UnityEngine;

public sealed partial class EchoPrototype
{
    private Font hudFont;
    private GUIStyle textStyle;
    private readonly Color plate = new Color(.048f, .076f, .083f, .98f);
    private readonly Color inset = new Color(.082f, .120f, .128f);
    private readonly Color well = new Color(.027f, .046f, .051f);
    private readonly Color soft = new Color(.69f, .77f, .78f);
    private readonly Color white = new Color(.93f, .97f, .97f);
    private readonly Color line = new Color(.22f, .32f, .35f);
    private static readonly Color DefenseDoorAccent = new Color(1f, .68f, .31f);
    private static readonly Color SideDoorAccent = new Color(.80f, .69f, 1f);
    private Color RoleAccent => role == 0 ? amber : cyan;
    private static float HudScale => Mathf.Min(Screen.width / 1366f, Screen.height / 768f);
    private static readonly string[] Headings = { "北", "东北", "东", "东南", "南", "西南", "西", "西北" };
    private const float HudMargin = 22;
    private const float MissionHudHeight = 144, VitalsHudHeight = 66;
    private const float BelowMissionHud = HudMargin + MissionHudHeight + 6;
    private readonly string[] titles = { "让舰桥上线", "接入货舱设备", "取回动力模块", "恢复应急供电",
        "取得舰长授权", "解除逃生舱联锁", "配置撤离门禁", "双人登舱", "逃生成功" };
    private readonly string[] details = { "中控前往 B 舰桥登录。", "外勤到 C 货舱接线台，按 E 读取线索。",
        "外勤到取件柜旁，长按 E 抽拉模块。", "外勤到 D 动力区终端，按 E 安装模块。",
        "经北侧走廊前往 G 实验区。", "外勤到实验区隔离台，按 E 读取样品。",
        "中控在舰桥按 4 解锁逃生舱。", "两人进入 F 逃生舱，靠近发射台按 E。", "" };
    private readonly Rect[] roomBounds = { Rect.MinMaxRect(3,13,13,23), Rect.MinMaxRect(3,2,15,9),
        Rect.MinMaxRect(19,11,41,25), Rect.MinMaxRect(37,2,50,8), Rect.MinMaxRect(37,28,50,35),
        Rect.MinMaxRect(3,27,13,34), Rect.MinMaxRect(54,13,66,23) };
    private readonly string[] roomNames = { "A 休息区", "B 舰桥", "C 货舱", "D 动力区", "E 后勤区", "F 逃生舱", "G 实验区" };

    private void OnGUI()
    {
        if (field == null || NeedsLobby || paused || failed || step == Step.Escaped) return;
        if (textStyle == null)
        {
            hudFont = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Arial" }, 18);
            textStyle = new GUIStyle(GUI.skin.label)
            {
                font = hudFont, clipping = TextClipping.Clip, padding = new RectOffset()
            };
        }
        float scale = HudScale;
        float width = Screen.width / scale, height = Screen.height / scale;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
        if (mapOpen)
        {
            Fill(new Rect(0, 0, width, height), new Color(.015f, .027f, .027f, .90f));
            DrawMap(new Rect((width - 930) / 2, (height - 554) / 2, 930, 554), true);
            if (step == Step.Launch) DrawEvacuationTimer(width);
            DrawPuzzleResult(width);
            DrawVitals(height);
            return;
        }

        DrawMissionHud();
        DrawVitals(height);
        var miniMap = new Rect(width - 250, HudMargin, 228, 150);
        DrawMap(miniMap, false);
        if (Tactical) DrawConsole(new Rect(width - 388, miniMap.yMax + 12, 366, 513));
        if (step == Step.Launch) DrawEvacuationTimer(width);
        if (BridgeAlarm) DrawBridgeAlarm();
        DrawPuzzleResult(width);
        DrawCoordinationPanel(width, height);
        DrawModuleRails(width, height);

        if (MonitorView)
        {
            DrawMonitorFrame(width, height);
            if (Event.current.type == EventType.Repaint) DrawMonitorTargets(MonitorFrame(width, height));
            if (cameraPulseAiming && monitor == PulseMonitor) DrawCameraPulseAim(width, height);
            else DrawMonitorBroadcast(width, height);
        }
        else if (CanLook)
        {
            int locker = Selected.HidingLocker >= 0 ? Selected.HidingLocker : NearbyHidingLocker();
            var equipment = locker < 0 ? NearbyEquipment() : ((Vector2 point, float height, string label)?)null;
            DrawWorldMarker(width, height, equipment);
            DrawFirstPersonReticle(width, height, equipment);
            if (locker >= 0)
            {
                string action = Selected.HidingLocker >= 0 ? "E  离开柜子" : hidingLockers[locker].Open ? "E  躲进柜子" : "E  打开柜门";
                Label(new Rect(width / 2 - 135, height / 2 + 22, 270, 32), action, 17, white, true, TextAnchor.MiddleCenter);
            }
        }
        DrawHatchRepair(width, height);
        DrawNotice(height);
    }

    private void DrawMonitorFrame(float width, float height)
    {
        Rect frame = MonitorFrame(width, height);
        Fill(new Rect(frame.x - 1, frame.y - 1, frame.width + 2, 1), line);
        Fill(new Rect(frame.x - 1, frame.yMax, frame.width + 2, 1), line);
        Fill(new Rect(frame.x - 1, frame.y, 1, frame.height), line);
        Fill(new Rect(frame.xMax, frame.y, 1, frame.height), line);
        bool cargo = monitor == 1 || monitor == PulseMonitor;
        bool bridgeFeed = monitor == 3 || monitor == 4;
        bool escapeFeed = monitor == 7;
        bool hasDoors = cargo || bridgeFeed || escapeFeed;
        Label(new Rect(frame.x, frame.y - (cargo ? 73 : hasDoors ? 59 : 31), 180, 25), $"{feeds[monitor].Button} · {feeds[monitor].Name}", 15, cyan, true);
        if (cargo)
        {
            float column = (frame.width - 6) / 2;
            DrawMonitorDoor(frame, new Rect(frame.x, frame.y - 46, column, 42), "C-Main", "C1", "主隔离门", cyan);
            DrawMonitorDoor(frame, new Rect(frame.x + column + 6, frame.y - 46, column, 42), "C-Side", "C2", "应急侧门", SideDoorAccent);
        }
        if (bridgeFeed)
            DrawMonitorDoor(frame, new Rect(frame.x, frame.y - 32, Mathf.Min(frame.width, 310), 28),
                BridgeGate, "B1", "舰桥防御闸", DefenseDoorAccent);
        if (escapeFeed)
            DrawMonitorDoor(frame, new Rect(frame.x, frame.y - 32, Mathf.Min(frame.width, 225), 28), "A-F", "F1", "逃生舱门", cyan);
    }

    private void DrawMonitorDoor(Rect frame, Rect badge, string id, string code, string name, Color accent)
    {
        Door door = doors[id];
        string state = DoorStatus(id);
        Panel(badge, accent);
        bool stacked = badge.height > 30;
        var text = new Rect(badge.x + 8, badge.y + (stacked ? 2 : 0), badge.width - 16, stacked ? 18 : badge.height);
        Label(text, $"{code}  {name}", 13, accent, true);
        if (stacked) text.y += 18;
        Label(text, state, 13, id == BridgeGate && (BridgeAlarm || BridgeGateBroken) ? red : white,
            true, stacked ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight);
        Vector2 point = MonitorScreenPoint(World(door.Center), frame);
        point.x += monitor == 1 ? -29 : 29;
        point.x = Mathf.Clamp(point.x, frame.xMin + 15, frame.xMax - 15);
        point.y = Mathf.Clamp(point.y, frame.yMin + 12, frame.yMax - 12);
        var tag = new Rect(point.x - 14, point.y - 10, 28, 20);
        Rounded(tag, plate, 3);
        Fill(new Rect(tag.x + 2, tag.y + 2, 2, tag.height - 4), accent);
        Label(tag, code, 11, accent, true, TextAnchor.MiddleCenter);
    }

    private string DoorStatus(string id)
    {
        Door door = doors[id];
        if (id == BridgeGate && BridgeGateBroken) return "损毁";
        if (door.Open && door.Progress < .99f) return "开启中";
        if (!door.Open && door.Progress > .01f) return "关闭中";
        if (id == "C-Main")
        {
            if (!door.Open && cargoSealUntil > clock) return $"封锁 {Mathf.CeilToInt(cargoSealUntil - clock)}秒";
            if (door.Open && cargoSealReadyAt > clock) return $"开启 · 复位 {Mathf.CeilToInt(cargoSealReadyAt - clock)}秒";
        }
        if (id == "C-Side" && door.Open) return "常开";
        if (id == BridgeGate) return $"{(door.Open ? "开启" : "锁定")} · {bridgeGateIntegrity}%";
        return door.Open ? "开启" : "关闭";
    }

    private void DrawMissionHud()
    {
        string detail = MissionDetail();
        var box = new Rect(HudMargin, HudMargin, 366, MissionHudHeight);
        float x = box.x + 13, y = box.y + 6;
        Panel(box, RoleAccent);
        Label(new Rect(x, y, 110, 24), role == 0 ? "P1  外勤" : "P2  中控", 15, RoleAccent, true);
        Label(new Rect(x + 110, y, 230, 24), CurrentZone(Selected.Position), 14, soft, false, TextAnchor.MiddleRight);
        Fill(new Rect(x, y + 27, 340, 1), line);
        Label(new Rect(x, y + 31, 340, 20), "总目标 · 两人从 F 逃生舱发射撤离", 14, white, true);
        int objective = step < Step.Power ? 0 : step < Step.Authorization ? 1 : step < Step.Evacuation ? 2 : 3;
        DrawObjectiveStep(x, y + 55, "C 取模块", objective, 0);
        DrawObjectiveStep(x + 85, y + 55, "D 恢复供电", objective, 1);
        DrawObjectiveStep(x + 170, y + 55, "G 解联锁", objective, 2);
        DrawObjectiveStep(x + 255, y + 55, "F 双人撤离", objective, 3);
        Label(new Rect(x, y + 82, 340, 27), titles[(int)step], 21, white, true);
        if (detail.Length > 0) Label(new Rect(x, y + 110, 340, 20), detail, 14, soft);
    }

    private void DrawVitals(float height)
    {
        var box = new Rect(HudMargin, height - HudMargin - VitalsHudHeight, 366, VitalsHudHeight);
        float x = box.x + 13, vitalsY = box.y + 10;
        Panel(box, RoleAccent);
        int life = role == 0 ? health : controlHp;
        Label(new Rect(x, vitalsY, 36, 20), "生命", 13, soft);
        DrawSegments(new Rect(x + 36, vitalsY + 6, 57, 8), life, role == 0 ? FieldMaxHealth : 3, life <= 1 ? red : RoleAccent);
        Label(new Rect(x + 106, vitalsY, 82, 20), $"防身  {(role == 0 ? charges : controlStunCharges)}", 13, white);
        if (role == 0)
            Label(new Rect(x + 177, vitalsY, 79, 20), LogisticsAvailable ? $"克隆电力 {energy}/{LogisticsCloneCost}" : "克隆舱离线",
                13, LogisticsAvailable && energy >= LogisticsCloneCost ? white : soft);
        if (Practice) Label(new Rect(x + 248, vitalsY, 92, 20), "TAB 换岗", 13, soft, false, TextAnchor.MiddleRight);
        Label(new Rect(x, vitalsY + 23, 36, 20), "体力", 13, soft);
        DrawMeter(new Rect(x + 36, vitalsY + 30, 132, 8), Selected.Stamina, Selected.Exhausted ? amber : RoleAccent);
        if (Selected.Exhausted) Label(new Rect(x + 177, vitalsY + 23, 103, 20), "体力恢复中", 13, amber);
    }

    private void DrawObjectiveStep(float x, float y, string label, int current, int index)
    {
        var box = new Rect(x, y, 80, 22);
        Color accent = index <= current ? RoleAccent : soft;
        Rounded(box, index == current ? Color.Lerp(inset, RoleAccent, .22f) : well, 4);
        Label(box, label, 12, accent, index == current, TextAnchor.MiddleCenter);
    }

    private void DrawEvacuationTimer(float width)
    {
        int seconds = Mathf.Max(0, Mathf.CeilToInt(countdown));
        var box = new Rect((width - 180) / 2, HudMargin, 180, 48);
        Panel(box, red);
        Label(box, $"撤离  {seconds / 60:00}:{seconds % 60:00}", 22, red, true, TextAnchor.MiddleCenter);
    }

    private void DrawNotice(float height)
    {
        bool threat = cargoHunter.Target == Selected;
        bool hasMessage = clock < toneTime && !string.IsNullOrEmpty(tone);
        string message = hasMessage ? tone : threat ? "实验体正在追踪你 · 脱离视线后停步" : "";
        if (message.Length == 0) return;
        textStyle.fontSize = 15;
        textStyle.fontStyle = FontStyle.Normal;
        float width = Mathf.Clamp(textStyle.CalcSize(new GUIContent(message)).x + 40, 140, 690);
        var box = new Rect(HudMargin, height - HudMargin - VitalsHudHeight - 48, width, 40);
        Panel(box, threat ? red : RoleAccent);
        Label(new Rect(box.x + 13, box.y, box.width - 26, box.height), message, 15, white);
    }

    private string CurrentZone(Vector2 pos)
    {
        for (int i = 0; i < roomBounds.Length; i++) if (roomBounds[i].Contains(pos)) return roomNames[i];
        return "连接通道";
    }

    private string MissionDetail()
    {
        if (role == 1) return ControlMissionDetail();
        if (step == Step.Boot) return "中控上线后，外勤可接入 C 货舱接线台。";
        if (AtCargoSideRelease) return "侧门通往前区 · 开启后实验体也能通过。";
        if (step == Step.Cargo && FieldAtModule)
        {
            string progress = $"抽取 {Mathf.FloorToInt(100 * modulePickupProgress / ModuleSlideTime)}% · 止退 {ModuleStopsPassed}/{ModuleStopCount}";
            return progress + " · 长按 E 拉向终点";
        }
        if (step == Step.Authorization && AtCaptainPanel)
            return AuthorizationArmed ? $"授权剩 {Mathf.CeilToInt(authorizationUntil - clock)} 秒 · 对准终端长按 E"
                : "等待中控发起授权。终端握手声会引来实验体。";
        if (step == Step.Power && moduleInstalled && !powerRequested) return "模块已安装，外勤按 E 接入配电终端。";
        if (ActivePuzzleMarker < 0) return details[(int)step];
        if (PuzzlePanelVisible) return "";
        return "返回现场终端，按 E 接入。";
    }

    private string ControlMissionDetail()
    {
        if (step == Step.Launch) return "经 A 休息区前往 F 逃生舱，与外勤会合。";
        if (!Tactical) return "到 B 舰桥，对准青灯刷卡器按 E 登录。";
        if (ActivePuzzleMarker >= 0)
        {
            if (!PuzzleSent) return "向外勤索取线索，配置后按 F 下发。";
            if (Practice) return "已下发，按 TAB 切回外勤验收。";
            return AtPuzzleTerminal ? "长按 F，外勤同时长按 E。" : "已下发，等待外勤返回终端。";
        }

        return step switch
        {
            Step.Wiring => "看 C 前监控，等外勤接入货舱接线台。",
            Step.Cargo => FieldAtModule ? "用 ← / → 校正滑轨，协助外勤抽取模块。" : "看 C 后监控，等外勤到取件柜。",
            Step.Power => moduleInstalled ? "等外勤接入 D 配电终端，准备配电。" : "看 D 监控，等外勤安装动力模块。",
            Step.Authorization => AuthorizationArmed ? $"授权剩 {Mathf.CeilToInt(authorizationUntil - clock)} 秒 · 监控外勤周围"
                : AtCaptainPanel ? "外勤已就位 · 按 F 开启授权窗口。" : "看 G 监控，引导外勤到舰长授权终端。",
            Step.Isolation => "等外勤接入 G 隔离终端，准备分配通道。",
            Step.Evacuation => doors[BridgeGate].Open ? "按 4 解锁 F 逃生舱并启动撤离。" : "先按 Z 打开防御闸，再按 4 启动撤离。",
            _ => ""
        };
    }

    private void DrawFirstPersonReticle(float width, float height, (Vector2 point, float height, string label)? target)
    {
        float x = width * .5f, y = height * .5f;
        bool ready = target.HasValue && FacingEquipment(target.Value.point, target.Value.height);
        Color color = ready ? cyan : white;
        Rounded(new Rect(x - 5, y - 5, 10, 10), new Color(.018f, .035f, .037f, .52f), 5);
        Fill(new Rect(x - 4, y - 1, 8, 2), color);
        Fill(new Rect(x - 1, y - 4, 2, 8), color);
        if (!target.HasValue) return;
        var area = new Rect(x - 116, y + 22, 232, 31);
        Panel(area, ready ? cyan : line);
        bool atCargoModule = ready && step == Step.Cargo && target.Value.point == Equipment[2];
        bool atCaptain = ready && step == Step.Authorization && target.Value.point == Equipment[4];
        string key = atCaptain ? AuthorizationArmed ? "长按 E   " : "" : atCargoModule ? moduleRailJammed ? "" : "长按 E   " : "E   ";
        string hint = ready ? key + target.Value.label : "准星移向设备";
        Label(area, hint, 16, ready ? white : soft, true, TextAnchor.MiddleCenter);
        if (atCaptain && AuthorizationArmed)
            DrawMeter(new Rect(area.x, area.yMax + 5, area.width, 6), authorizationProgress / AuthorizationHoldTime, cyan);
        if (atCargoModule)
        {
            Color state = moduleRailJammed ? red : Mathf.Abs(moduleRailOffset) <= ModuleRailCentered ? cyan : amber;
            var gauge = new Rect(area.x, area.yMax + 4, area.width, 32);
            InsetPanel(gauge, state);
            string alignment = Mathf.Abs(moduleRailOffset) <= ModuleRailCentered ? "滑轨居中" : moduleRailOffset < 0 ? "左偏 · 请中控向右校正" : "右偏 · 请中控向左校正";
            Label(new Rect(gauge.x, gauge.y, gauge.width, 20), alignment, 13, state, true, TextAnchor.MiddleCenter);
            float center = gauge.center.x;
            Fill(new Rect(gauge.x + 12, gauge.y + 25, gauge.width - 24, 2), line);
            Fill(new Rect(center - 1, gauge.y + 21, 2, 9), soft);
            Rounded(new Rect(center + moduleRailOffset * (gauge.width / 2 - 14) - 3, gauge.y + 21, 6, 9), state, 2);
            DrawMeter(new Rect(area.x, gauge.yMax + 5, area.width, 5), modulePickupProgress / ModuleSlideTime, cyan);
            string cover = $"主隔离门 {DoorStatus("C-Main")} · {(SideOpen ? "侧门可通行" : "后区可释放侧门")}";
            Label(new Rect(area.x - 65, gauge.yMax + 13, area.width + 130, 22), cover, 13, white, true, TextAnchor.MiddleCenter);
        }
    }

    private void DrawWorldMarker(float width, float height, (Vector2 point, float height, string label)? nearby)
    {
        var marker = (int)step < markers.Count ? markers[(int)step] : null;
        if (marker == null || (role == 1 && nearby.HasValue)) return;
        bool hasObjective = role == 1 || (step != Step.Boot && step != Step.Evacuation);
        if (!hasObjective && !nearby.HasValue) return;

        var task = role == 0 ? FieldTaskEquipment((int)step) : (point: marker.Position, height: .85f, label: marker.Label);
        bool isTask = hasObjective && (!nearby.HasValue || nearby.Value.point == task.point);
        var (targetPoint, targetHeight, caption) = nearby ?? task;
        Vector2 sightPoint = isTask ? marker.Position : Vector2.MoveTowards(targetPoint, Selected.Position, .35f);
        bool ready = nearby.HasValue && FacingEquipment(nearby.Value.point, nearby.Value.height);
        if (!Near(Selected.Position, sightPoint, 15) || !ClearRay(Selected.Position, sightPoint)) return;

        Vector3 point = camera3D.WorldToScreenPoint(World(targetPoint, targetHeight));
        float scale = GUI.matrix.m00;
        float x = point.x / scale, y = (Screen.height - point.y) / scale;
        if (point.z <= 0 || x < 105 || x > width - 105 || y < 20 || y > height - 102) return;
        if ((x - 104 < HudMargin + (BridgeAlarm ? 434 : 366) && y < WorkPanelTop)
            || (x + 104 > width - 250 && y < HudMargin + 150)) return;

        Color accent = isTask ? RoleAccent : cyan;
        if (role == 0)
        {
            float radius = ready ? 18 : 12;
            for (int dx = -1; dx <= 1; dx += 2)
            for (int dy = -1; dy <= 1; dy += 2)
            {
                float cornerX = x + dx * radius, cornerY = y + dy * radius;
                Fill(new Rect(cornerX - (dx > 0 ? 8 : 0), cornerY - 1, 9, 2), accent);
                Fill(new Rect(cornerX - 1, cornerY - (dy > 0 ? 8 : 0), 2, 9), accent);
            }
        }
        if (ready) return;

        var area = new Rect(x - 104, y + 16, 208, 26);
        InsetPanel(area, accent);
        string label = isTask ? $"{caption}  ·  {Vector2.Distance(Selected.Position, sightPoint):0} m" : caption;
        Label(area, label, 14, white, true, TextAnchor.MiddleCenter);
    }

    private void DrawConsole(Rect box)
    {
        Panel(box, cyan);
        float x = box.x + 15, y = box.y + 12;
        const float full = 336, column = 164;
        Label(new Rect(x, y, 230, 31), "舰桥控制台", 23, white, true);
        if (CommandButton(new Rect(x + 248, y, 88, 31), "离台")) LeaveDevice();
        InsetPanel(new Rect(x, y + 43, full, 53), line);
        Label(new Rect(x + 8, y + 46, 116, 27), $"蓄电  {energy} / 8", 17, energy <= 1 ? amber : cyan, true);
        string load = energy > 0 ? $"{Mathf.CeilToInt(powerDrainRemaining):00} 秒后耗电 1 格" : "蓄电耗尽";
        Label(new Rect(x + 120, y + 46, 208, 27), load, 14, energy <= 1 ? amber : soft, false, TextAnchor.MiddleRight);
        DrawSegments(new Rect(x + 8, y + 76, full - 16, 10), energy, 8, energy <= 1 ? amber : cyan);
        float generatorLockout = GeneratorLockoutRemaining;
        if (generatorLockout > 0)
        {
            DrawMeter(new Rect(x, y + 104, full, 7), generatorLockout / GeneratorLockoutSeconds, amber);
            Label(new Rect(x, y + 117, full, 19), $"发电机锁定 · {Mathf.CeilToInt(generatorLockout)} 秒后可重试", 13, amber);
        }
        else if (generatorStart >= 0)
        {
            Rounded(new Rect(x, y + 104, full, 7), well, 3);
            Rounded(new Rect(x + full * generatorZoneStart, y + 104, full * GeneratorZoneWidth, 7), cyan, 3);
            Rounded(new Rect(x + full * GeneratorNeedle - 2, y + 100, 4, 15), white, 2);
            Label(new Rect(x, y + 117, full, 19), "指针进入青色区时再按 5", 13, cyan);
        }
        else
            Label(new Rect(x, y + 106, full, 22), "舰载设备", 15, soft, true);

        if (CommandButton(new Rect(x, y + 144, column, 33), "切换监控", "1")) HandleConsole(1);
        bool commandsEnabled = GUI.enabled;
        GUI.enabled = commandsEnabled && generatorLockout <= 0;
        if (CommandButton(new Rect(x + 172, y + 144, column, 33), generatorLockout > 0 ? "发电机锁定" : "手摇发电", "5")) HandleConsole(5);
        GUI.enabled = commandsEnabled;
        if (CommandButton(new Rect(x, y + 183, column, 33), doors["C-Main"].Open ? "主隔离门 · 封锁" : "主隔离门 · 开启", "2")) HandleConsole(2);
        string pulseLabel = cameraPulseAiming ? "退出瞄准" : "脉冲摄像头";
        if (CommandButton(new Rect(x + 172, y + 183, column, 33), pulseLabel, "3")) HandleConsole(3);
        GUI.enabled = step >= Step.Cargo;
        string gate = doors[BridgeGate].Open ? "关防御闸 · 1 格" : "开防御闸";
        if (CommandButton(new Rect(x, y + 222, column, 33), gate, "Z")) ToggleBridgeGate();
        if (CommandButton(new Rect(x + 172, y + 222, column, 33), "声诱广播 · 2 格", "X")) StartRoomBroadcast(monitor);
        GUI.enabled = true;

        Color gateColor = BridgeGateBroken || BridgeAlarm ? red : bridgeGateIntegrity < 50 ? amber : cyan;
        Label(new Rect(x, y + 263, full, 24), $"B1  舰桥防御闸 · {DoorStatus(BridgeGate)}", 14, DefenseDoorAccent);
        DrawMeter(new Rect(x, y + 289, full, 5), bridgeGateIntegrity / 100f, gateColor);

        Fill(new Rect(x, y + 302, full, 1), line);
        Label(new Rect(x, y + 307, 204, 23), monitor == 0 ? "舱室监控" : "监控画面  /  " + feeds[monitor].Name, 16, white, true);
        int taskFeed = step switch
        {
            Step.Wiring => 1, Step.Cargo => 2, Step.Power => 5, Step.Authorization or Step.Isolation => 8, Step.Evacuation => 7, _ => 0
        };
        if (taskFeed != 0)
            Label(new Rect(x + 204, y + 307, 132, 23), $"任务舱室 · {feeds[taskFeed].Button}", 13, amber, true, TextAnchor.MiddleRight);
        for (int i = 1; i < feeds.Length; i++)
        {
            int slot = i - 1;
            var button = new Rect(x + (slot % 4) * 85, y + 338 + (slot / 4) * 36, 81, 30);
            if (PuzzleButton(button, feeds[i].Button, monitor == i)) SelectMonitor(i);
            if (i == taskFeed) Rounded(new Rect(button.x + 6, button.yMax - 4, button.width - 12, 2), amber, 1);
        }
        if (broadcastFeed != 0)
            Label(new Rect(x, y + 414, full, 22), $"{feeds[broadcastFeed].Name} · {BroadcastPhaseLabel} · {Mathf.CeilToInt(broadcastRemaining)} 秒", 14, cyan);
        else if (step >= Step.Cargo && MonitorView)
            Label(new Rect(x, y + 414, full, 22), "按 X 或点击声诱广播按钮", 14, soft);
        if (step == Step.Evacuation)
        {
            if (CommandButton(new Rect(x, y + 449, full, 36), "解锁逃生舱并启动倒计时", "4", true)) HandleConsole(4);
        }
        else if (step == Step.Authorization)
        {
            if (AuthorizationArmed)
            {
                Label(new Rect(x, y + 447, full, 24), $"授权传输 · {authorizationProgress:F1} / {AuthorizationHoldTime:F0} 秒", 15, cyan, true);
                DrawMeter(new Rect(x, y + 474, full, 6), authorizationProgress / AuthorizationHoldTime, cyan);
            }
            else if (CommandButton(new Rect(x, y + 449, full, 36), "发起舰长授权", "F", AtCaptainPanel)) SendConfiguration();
        }
        else Label(new Rect(x, y + 456, full, 22), "M 全舰地图     ESC / 右键 离台", 13, soft);
    }

    private void DrawSegments(Rect rect, int value, int total, Color color)
    {
        const float gap = 4;
        float unit = (rect.width + gap) / total;
        for (int i = 0; i < total; i++)
        {
            var segment = new Rect(rect.x + unit * i, rect.y, unit - gap, rect.height);
            Rounded(segment, i < value ? color : line, 2);
            if (i < value) Fill(new Rect(segment.x + 2, segment.y + 1, segment.width - 4, 1), Color.Lerp(color, white, .30f));
        }
    }

    private void DrawMap(Rect box, bool expanded)
    {
        Panel(box, line);
        float x = box.x + 13, y = box.y + 8;
        Label(new Rect(x, y, 240, 24), expanded ? "回声号甲板图" : "甲板图", expanded ? 21 : 14, white, true);
        float angle = Selected.Yaw;
        string heading = $"{Headings[Mathf.RoundToInt(angle / 45f) % 8]} {Mathf.RoundToInt(angle) % 360:000}°";
        if (expanded)
        {
            if (CommandButton(new Rect(box.xMax - 104, y, 90, 30), "关闭", "M")) mapOpen = false;
        }
        else
        {
            Label(new Rect(box.xMax - 142, y, 99, 24), heading, 13, soft, false, TextAnchor.MiddleRight);
            DrawKey(new Rect(box.xMax - 34, y + 2, 20, 20), "M", soft);
        }
        Fill(new Rect(x, y + (expanded ? 34 : 25), box.width - 26, 1), line);
        float ratio = Mathf.Min((box.width - 28) / 66, (box.height - (expanded ? 111 : 45)) / 33);
        float planTop = box.y + (expanded ? 56 : 37);
        Vector2 origin = new Vector2(box.center.x - 35 * ratio, planTop - 2 * ratio);
        Rect grid = new Rect(x, planTop, box.width - 26, box.height - (expanded ? 90 : 44));
        Rounded(new Rect(grid.x - 3, grid.y - 4, grid.width + 6, grid.height + 7), well, 5);
        float pitch = ratio * 6;
        for (float gx = grid.x; gx < grid.xMax; gx += pitch) Fill(new Rect(gx, grid.y, 1, grid.height), inset);
        for (float gy = grid.y; gy < grid.yMax; gy += pitch) Fill(new Rect(grid.x, gy, grid.width, 1), inset);
        foreach (Rect floor in floors) Fill(Plot(floor, origin, ratio), new Color(.14f, .23f, .25f));
        Rect? monitored = !expanded && MonitorView ? MonitoredRoom : (Rect?)null;
        for (int i = 0; i < roomBounds.Length; i++)
        {
            Rect room = Plot(roomBounds[i], origin, ratio);
            bool local = roomBounds[i].Contains(Selected.Position);
            Color border = local ? Color.Lerp(line, RoleAccent, .65f) : new Color(.30f, .40f, .44f);
            Rounded(room, border, expanded ? 3 : 1);
            Rounded(new Rect(room.x + 1, room.y + 1, room.width - 2, room.height - 2),
                local ? Color.Lerp(inset, RoleAccent, .23f) : new Color(.155f, .245f, .27f), expanded ? 2 : 1);
            if (monitored is Rect view && roomBounds[i].Overlaps(view))
            {
                Rect highlight = Plot(view, origin, ratio);
                Rounded(highlight, cyan, 2);
                Rounded(new Rect(highlight.x + 2, highlight.y + 2, highlight.width - 4, highlight.height - 4),
                    Color.Lerp(inset, cyan, .31f), 1);
            }
            Label(new Rect(room.x + (expanded ? 8 : 4), room.y + 2, room.width - 8, expanded ? 22 : 13),
                expanded ? roomNames[i] : roomNames[i].Substring(0, 1), expanded ? 16 : 11, white, true);
        }
        foreach (Door door in doors.Values)
            Dot(origin + door.Center * ratio, expanded ? 7 : 4, door.Open ? soft : new Color(.81f, .49f, .29f));
        foreach (Marker marker in markers)
            if (marker.Step == step) MapTarget(origin + marker.Position * ratio, expanded ? 12 : 8);
        MapCrew(origin + field.Position * ratio, expanded ? 9 : 6, amber);
        MapCrew(origin + control.Position * ratio, expanded ? 9 : 6, cyan);
        var playerPoint = origin + Selected.Position * ratio;
        var facing = CameraRelativeMove(0, 1, Selected.Yaw);
        Dot(playerPoint + facing * (expanded ? 13 : 7), expanded ? 6 : 4, role == 0 ? amber : cyan);
        bool hunterOnMap = Tactical && (!MonitorView || MonitoredRoom.Contains(cargoHunter.Position));
        bool alarmOnMap = !hunterOnMap && BridgeAlarm;
        if (hunterOnMap || alarmOnMap)
            Dot(origin + (hunterOnMap ? cargoHunter.Position : BridgeHatch) * ratio, expanded ? 11 : 6, red);
        if (broadcastFeed != 0)
            Dot(origin + feeds[broadcastFeed].Mount * ratio, expanded ? 11 : 7, new Color(.78f, .64f, 1));
        if (expanded)
        {
            float legendY = box.yMax - 29;
            MapCrew(new Vector2(x + 6, legendY + 10), 7, amber);
            Label(new Rect(x + 17, legendY, 51, 20), "外勤", 14, soft);
            MapCrew(new Vector2(x + 78, legendY + 10), 7, cyan);
            Label(new Rect(x + 89, legendY, 56, 20), "中控", 14, soft);
            MapTarget(new Vector2(x + 151, legendY + 10), 9);
            Label(new Rect(x + 164, legendY, 110, 20), "任务目标", 14, soft);
            if (hunterOnMap || alarmOnMap)
            {
                Dot(new Vector2(x + 250, legendY + 10), 7, red);
                Label(new Rect(x + 263, legendY, 140, 20), hunterOnMap ? "实验体" : "舰桥预警", 14, soft);
            }
        }
    }

    private static Rect Plot(Rect rect, Vector2 origin, float scale) => new Rect(origin + rect.position * scale, rect.size * scale);

    private void Dot(Vector2 point, float size, Color color) => Fill(new Rect(point.x - size / 2, point.y - size / 2, size, size), color);

    private void MapCrew(Vector2 point, float size, Color color)
    {
        Rounded(new Rect(point.x - size / 2 - 1, point.y - size / 2 - 1, size + 2, size + 2), well, (size + 2) / 2);
        Rounded(new Rect(point.x - size / 2, point.y - size / 2, size, size), color, size / 2);
    }

    private void MapTarget(Vector2 point, float size)
    {
        Matrix4x4 matrix = GUI.matrix;
        Vector3 pivot = new Vector3(point.x, point.y, 0);
        GUI.matrix = matrix * Matrix4x4.TRS(pivot, Quaternion.Euler(0, 0, 45), Vector3.one)
            * Matrix4x4.Translate(-pivot);
        Dot(point, size, white);
        Dot(point, size - 3, plate);
        GUI.matrix = matrix;
    }

    private bool CommandButton(Rect rect, string caption, string key = null, bool primary = false) =>
        UiButton(rect, caption, primary, primary ? cyan : soft, key);

    private bool UiButton(Rect rect, string caption, bool selected, Color accent, string key = null, bool choice = false)
    {
        bool hover = GUI.enabled && rect.Contains(Event.current.mousePosition);
        bool pressed = hover && Input.GetMouseButton(0);
        Color background = selected ? Color.Lerp(inset, accent, .24f) : inset;
        if (hover) background = Color.Lerp(background, accent, pressed ? .30f : .13f);
        if (!GUI.enabled) background = Color.Lerp(inset, well, .45f);
        Color edge = hover || selected ? Color.Lerp(line, accent, .72f) : line;
        Rounded(rect, edge, 5);
        Rounded(new Rect(rect.x + 1, rect.y + 1, rect.width - 2, rect.height - 2), background, 4);
        if (selected)
            Rounded(new Rect(rect.x + 2, rect.y + 6, 2, rect.height - 12), accent, 1);
        Color foreground = GUI.enabled ? (selected || hover ? white : soft) : Color.Lerp(soft, inset, .40f);
        if (key == null) Label(rect, caption, 15, foreground, selected, TextAnchor.MiddleCenter);
        else
        {
            float keyWidth = key.Length * 8 + 13;
            DrawKey(new Rect(rect.x + 8, rect.center.y - 10, keyWidth, 20), key, foreground);
            float offset = keyWidth + 16;
            Label(new Rect(rect.x + offset, rect.y, rect.width - offset - 4, rect.height), caption, 14, foreground, selected);
        }
        return ClickHudButton(rect, choice);
    }

    private bool ClickHudButton(Rect rect, bool choice = false)
    {
        if (!GUI.Button(rect, GUIContent.none, GUIStyle.none)) return false;
        PlayHudButton(choice);
        return true;
    }

    private void DrawKey(Rect rect, string key, Color accent)
    {
        InsetPanel(rect, line);
        Label(rect, key, 12, accent, true, TextAnchor.MiddleCenter);
    }

    private void Panel(Rect rect, Color accent)
    {
        Rounded(new Rect(rect.x + 2, rect.y + 4, rect.width, rect.height + 1), new Color(0, 0, 0, .27f), 9);
        Rounded(rect, line, 8);
        Rounded(new Rect(rect.x + 1, rect.y + 1, rect.width - 2, rect.height - 2), plate, 7);
        Rounded(new Rect(rect.x + 6, rect.y + 1, Mathf.Min(rect.width - 12, 49), 2), accent, 1);
    }

    private void InsetPanel(Rect rect, Color edge)
    {
        Rounded(rect, edge, 5);
        Rounded(new Rect(rect.x + 1, rect.y + 1, rect.width - 2, rect.height - 2), well, 4);
    }

    private void DrawMeter(Rect rect, float ratio, Color accent)
    {
        Rounded(rect, line, rect.height / 2);
        rect.width *= Mathf.Clamp01(ratio);
        Rounded(rect, accent, rect.height / 2);
    }

    private static void Rounded(Rect rect, Color color, float radius)
    {
        if (rect.width <= 0 || rect.height <= 0) return;
        GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, color, 0,
            Mathf.Min(radius, Mathf.Min(rect.width, rect.height) / 2));
    }

    private static void Fill(Rect rect, Color color)
    {
        var previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = previous;
    }

    private void Label(Rect box, string value, int size, Color color, bool bold = false, TextAnchor align = TextAnchor.MiddleLeft)
    {
        textStyle.normal.textColor = color;
        textStyle.fontSize = size;
        textStyle.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        textStyle.alignment = align;
        GUI.Label(box, value, textStyle);
    }
}
