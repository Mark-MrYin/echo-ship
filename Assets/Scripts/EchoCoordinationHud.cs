using UnityEngine;

public sealed partial class EchoPrototype
{
    private const float PuzzleWidth = 650;
    private const float PuzzleInner = PuzzleWidth - 32;
    private const float ModuleRailsWidth = 366;
    private const float ModuleRailsHeight = 260;
    private const float ModuleRailsScale = 1.30f;
    private readonly Color puzzleTile = new Color(.081f, .120f, .132f);
    private readonly Color puzzleInk = new Color(.12f, .175f, .19f);
    private int ActivePuzzleMarker => wiring ? 1 : step == Step.Power && powerRequested ? 3 : step == Step.Isolation && labRequested ? 5 : -1;
    private bool PuzzleSent => wiring ? wiringSent : step == Step.Power ? powerSent : labSent;
    private bool AtPuzzleTerminal => ActivePuzzleMarker >= 0 && Near(field.Position, markers[ActivePuzzleMarker].Position, wiring ? 1.85f : 1.65f);
    private bool PuzzlePanelVisible => ActivePuzzleMarker >= 0 && (UsingFieldTerminal || Tactical);
    private bool ModuleRailsVisible => Tactical && step == Step.Cargo;
    private float WorkPanelTop => BelowMissionHud + (BridgeAlarm ? 65 : 0);
    private float PuzzleFooterOffset => step == Step.Isolation ? 317 : wiring ? (Tactical ? 286 : 244) : Tactical ? 258 : 164;

    private Rect CoordinationPanelBounds(float width, float height)
    {
        float panelHeight = PuzzleFooterOffset + 68;
        if (!Tactical) return new Rect(HudMargin, WorkPanelTop, PuzzleWidth, panelHeight);

        float top = WorkPanelTop + 10;
        float maxWidth = width - MonitorRightGutter - HudMargin - 14 - (MonitorView ? 190 : 0);
        float scale = Mathf.Min(MonitorView ? 1.12f : 1.25f,
            Mathf.Min(maxWidth / PuzzleWidth, (height - top - 65) / panelHeight));
        float left = MonitorView ? HudMargin : Mathf.Lerp(HudMargin, (width - MonitorRightGutter - PuzzleWidth * scale) / 2, .8f);
        return new Rect(left, top, PuzzleWidth * scale, panelHeight * scale);
    }

    private void DrawCoordinationPanel(float width, float height)
    {
        if (!PuzzlePanelVisible) return;
        Rect bounds = CoordinationPanelBounds(width, height);
        float scale = bounds.width / PuzzleWidth;
        Matrix4x4 matrix = GUI.matrix;
        GUI.matrix = matrix * Matrix4x4.TRS(bounds.position, Quaternion.identity, new Vector3(scale, scale, 1));
        var box = new Rect(0, 0, PuzzleWidth, PuzzleFooterOffset + 68);
        Panel(box, Tactical ? cyan : amber);
        if (Tactical) Rounded(new Rect(6, 1, PuzzleWidth - 12, 2), cyan, 1);
        float x = box.x + 16, y = box.y + 12;
        string title = wiring ? "货舱接线" : step == Step.Power ? "动力配电" : "样品隔离";
        Label(new Rect(x, y, 400, 30), title, 24, white, true);
        if (Tactical)
        {
            string status = PuzzleSent ? (Practice ? "待外勤验收" : "待双人确认") : "待配置下发";
            Badge(new Rect(x + 458, y, 160, 28), status, cyan, true);
        }
        else if (CommandButton(new Rect(x + 478, y, 140, 30), "离开终端", "ESC")) LeaveDevice();
        Fill(new Rect(x, y + 37, PuzzleInner, 1), line);

        if (wiring) DrawCableBoard(x, y);
        else if (step == Step.Power) DrawPowerBoard(x, y);
        else DrawSampleBoard(x, y);
        DrawPuzzleFooter(x, y + PuzzleFooterOffset);
        GUI.matrix = matrix;
    }

    private void DrawPuzzleFooter(float x, float y)
    {
        Fill(new Rect(x, y - 10, PuzzleInner, 1), line);
        if (!PuzzleSent)
        {
            if (Tactical)
            {
                string report = wiring ? "请外勤按顺序报四条线的图标和灯色。" : step == Step.Power
                    ? "请外勤报回路数、总电流和线路限制。" : "请外勤按通道报回波和压差。";
                Label(new Rect(x, y, 410, 34), report, 16, white);
                if (PuzzleButton(new Rect(x + 422, y, 196, 34), "F   下发配置", true)) SendConfiguration();
            }
            else
            {
                string report = Practice ? "记下线索，按 TAB 切到中控配置。" : wiring ? "向中控报符号和灯色" :
                    step == Step.Power ? "向中控报用电要求" : "向中控报样品读数";
                Label(new Rect(x, y, 360, 34), report, 16, soft);
            }
            return;
        }

        if (Practice)
        {
            string next = Tactical ? "已下发。按 TAB 切回外勤验收。" : "中控已下发配置。";
            Label(new Rect(x, y, 410, 34), next, 16, soft);
            if (UsingFieldTerminal && PuzzleButton(new Rect(x + 422, y, 196, 34), "E   验收配置", true))
                ValidateConfiguration();
            return;
        }

        Badge(new Rect(x, y, 298, 32), jointField ? "外勤  E 已按住" : AtPuzzleTerminal ? "外勤  长按 E" : "等待外勤返回终端", amber, jointField);
        Badge(new Rect(x + 320, y, 298, 32), jointControl ? "中控  F 已按住" : "中控  长按 F", cyan, jointControl);
        DrawMeter(new Rect(x, y + 39, PuzzleInner, 5), jointProgress / JointHoldTime, cyan);
    }

    private void DrawCableBoard(float x, float y)
    {
        if (Tactical)
        {
            for (int i = 0; i < symbols.Length; i++)
            {
                var cell = new Rect(x + 155 * i, y + 46, 149, 31);
                Rounded(cell, puzzleTile, 5);
                Label(new Rect(cell.x + 34, cell.y, 47, 31), symbols[i], 14, white, true);
                var port = new Rect(cell.x + 82, cell.y + 4, 27, 23);
                InsetPanel(port, line);
                Label(port, cableBasePorts[i].ToString(), 16, white, true, TextAnchor.MiddleCenter);
            }
            Label(new Rect(x, y + 79, 119, 25), "青灯直连", 15, cyan, true);
            Label(new Rect(x + 120, y + 79, 280, 25), "橙灯反接（1 ↔ 4、2 ↔ 3）", 15, amber, true);
            Label(new Rect(x + 407, y + 79, 211, 25), "逐行核对外勤报来的图标与灯色", 14, soft, false, TextAnchor.MiddleRight);
        }

        for (int i = 0; i < cableSymbols.Length; i++)
        {
            float row = y + (Tactical ? 110 : 65) + 42 * i;
            Rounded(new Rect(x, row, PuzzleInner, 37), puzzleTile, 5);
            bool wrong = (cableIssueMask & 1 << i) != 0;
            Badge(new Rect(x + 7, row + 4, 56, 29), $"线 {i + 1}", wrong ? amber : soft, wrong);
            if (Tactical)
            {
                for (int output = 1; output <= 4; output++)
                {
                    bool selected = cableOutputs[i] == output;
                    if (PuzzleButton(new Rect(x + 86 + (output - 1) * 108, row + 3, 96, 31), output.ToString(), selected, selected && wrong))
                        ChooseCablePort(i, output);
                }
                if (wrong) Label(new Rect(x + 524, row, 85, 37), "重选", 15, amber, true);
            }
            else
            {
                bool reversed = cableReversed[i];
                Label(new Rect(x + 84, row, 142, 37), symbols[cableSymbols[i]], 18, white, true);
                Badge(new Rect(x + 242, row + 4, 101, 29), reversed ? "橙灯" : "青灯", reversed ? amber : cyan, true);
                if (wrong) Label(new Rect(x + 460, row, 115, 37), "接线有误", 15, amber, true);
            }
        }
    }

    private void DrawPowerBoard(float x, float y)
    {
        if (!Tactical)
        {
            TargetCard(new Rect(x, y + 64, 202, 70), "回路数", $"{targetCircuits} 条", 1);
            TargetCard(new Rect(x + 208, y + 64, 202, 70), "总电流", $"{targetAmps} A", 2);
            TargetCard(new Rect(x + 416, y + 64, 202, 70), "限制", $"{busTypeNames[targetBusType]}恰好 {targetBusCount} 条", 4);
            return;
        }
        var load = GetPowerLoad(powerMask);
        for (int i = 0; i < CircuitCount; i++)
        {
            var cell = new Rect(x + 208 * (i % 3), y + 59 + 50 * (i / 3), 202, 43);
            bool active = IsPowerOn(i);
            if (PuzzleButton(cell, $"{(char)('A' + i)}  {busTypeNames[busTypes[i]]} · {busAmps[i]} A", active)) AdjustPuzzle(i);
        }
        Badge(new Rect(x, y + 165, PuzzleInner, 36), $"已接通 {load.count} 条    合计 {load.amps} A", cyan, load.count > 0);
        if ((powerIssueMask & 1) != 0) Badge(new Rect(x, y + 208, 195, 32), "回路数有误", amber, true);
        if ((powerIssueMask & 2) != 0) Badge(new Rect(x + 211, y + 208, 195, 32), "电流有误", amber, true);
        if ((powerIssueMask & 4) != 0) Badge(new Rect(x + 423, y + 208, 195, 32), "线路限制未满足", amber, true);
    }

    private void TargetCard(Rect rect, string name, string goal, int flag)
    {
        bool wrong = (powerIssueMask & flag) != 0;
        Rounded(rect, puzzleTile, 6);
        Rounded(new Rect(rect.x + 2, rect.y + 8, 2, rect.height - 16), wrong ? amber : cyan, 1);
        Label(new Rect(rect.x + 11, rect.y + 7, 180, 20), name + (wrong ? " · 有误" : ""), 14, wrong ? amber : soft);
        Label(new Rect(rect.x + 11, rect.y + 29, 180, 32), goal, 18, white, true);
    }

    private void DrawSampleBoard(float x, float y)
    {
        if (Tactical)
        {
            Label(new Rect(x, y + 43, 310, 29), $"回收  回波 ≥ {activeEchoThreshold} · 压差 < {leakPressureThreshold}", 15, cyan, true);
            string echoRelation = labLeakHighEcho ? "≥" : "<";
            Label(new Rect(x + 320, y + 43, 298, 29), $"隔离  回波 {echoRelation} {isolationEchoThreshold} · 压差 ≥ {leakPressureThreshold}", 15, amber, true);
        }
        else
        {
            Label(new Rect(x + 130, y + 43, 200, 29), "回波", 15, cyan);
            Label(new Rect(x + 350, y + 43, 200, 29), "压差", 15, amber);
        }
        for (int i = 0; i < labEcho.Length; i++)
        {
            float row = y + 78 + i * 33;
            Rounded(new Rect(x, row, PuzzleInner, 29), puzzleTile, 5);
            Label(new Rect(x + 10, row, 98, 29), $"通道 {i + 1}", 16, white, true);
            if (!Tactical)
            {
                DrawReadingGauge(new Rect(x + 130, row + 3, 176, 23), labEcho[i], 75, cyan);
                DrawReadingGauge(new Rect(x + 350, row + 3, 176, 23), labPressure[i], 40, amber);
                continue;
            }
            for (int task = 0; task < labEntries.Length; task++)
            {
                bool active = labEntries[task] == i;
                bool wrong = active && (labIssueMask & 1 << task) != 0;
                string action = task == 0 ? "回收" : "隔离";
                if (PuzzleButton(new Rect(x + 134 + task * 229, row + 1, 212, 27), wrong ? action + " · 重选" : action, active, wrong))
                    ChooseLabChannel(task, i);
            }
        }
        Label(new Rect(x, y + 274, PuzzleInner, 28),
            "收容记录 07　强制回收会抹去逃逸路径记忆。上次，它先扑向下令的操作员。", 14, amber);
    }

    private void DrawReadingGauge(Rect rect, int value, int max, Color accent)
    {
        var bar = new Rect(rect.x, rect.y + 8, 134, 8);
        DrawMeter(bar, (float)value / max, accent);
        Label(new Rect(rect.x + 143, rect.y, 33, 23), value.ToString("00"), 16, white, true);
    }

    private void Badge(Rect rect, string value, Color accent, bool emphasized)
    {
        Rounded(rect, emphasized ? puzzleInk : well, 5);
        if (emphasized) Rounded(new Rect(rect.x + 2, rect.y + 5, 2, rect.height - 10), accent, 1);
        Label(rect, value, 15, accent, emphasized, TextAnchor.MiddleCenter);
    }

    private bool PuzzleButton(Rect rect, string value, bool selected, bool wrong = false) =>
        UiButton(rect, value, selected, wrong ? amber : cyan, choice: true);

    private void DrawPuzzleResult(float width)
    {
        if (clock >= puzzleResultUntil) return;
        Color accent = puzzlePassed ? cyan : red;
        string puzzle = puzzleResultStep switch
        {
            Step.Wiring => "货舱接线",
            Step.Cargo => "动力模块货柜",
            Step.Power => "动力配电",
            _ => "样品隔离"
        };
        string status = puzzlePassed ? "验收通过" : "验收失败";
        if (puzzleResultStep == Step.Cargo)
            status = !puzzlePassed ? "滑轨抽取中断" : modulePickupProgress >= ModuleSlideTime ? "动力模块已取出" : "滑轨可继续抽取";

        var box = new Rect((width - 406) / 2, HudMargin + (step == Step.Launch ? 56 : 0), 406, 77);
        Panel(box, accent);
        Label(new Rect(box.x + 14, box.y + 5, box.width - 28, 18), puzzle, 13, soft, false, TextAnchor.MiddleCenter);
        Label(new Rect(box.x + 14, box.y + 22, box.width - 28, 28), status, 20, accent, true, TextAnchor.MiddleCenter);
        Label(new Rect(box.x + 14, box.y + 50, box.width - 28, 21), puzzleResultDetail, 14, white, false, TextAnchor.MiddleCenter);
    }

    private Rect ModuleRailsBounds(float width, float height)
    {
        float panelWidth = ModuleRailsWidth * ModuleRailsScale;
        float panelHeight = ModuleRailsHeight * ModuleRailsScale;
        float space = width - MonitorRightGutter - panelWidth;
        float left = space * (MonitorView ? .30f : .50f);
        float top = Mathf.Max(WorkPanelTop + 10, (height - panelHeight) / 2 + 32);
        return new Rect(left, top, panelWidth, panelHeight);
    }

    private void DrawModuleRails(float width, float height)
    {
        if (!ModuleRailsVisible) return;

        Rect bounds = ModuleRailsBounds(width, height);
        Matrix4x4 matrix = GUI.matrix;
        GUI.matrix = matrix * Matrix4x4.TRS(bounds.position, Quaternion.identity, new Vector3(ModuleRailsScale, ModuleRailsScale, 1));
        var box = new Rect(0, 0, ModuleRailsWidth, ModuleRailsHeight);
        Panel(box, cyan);
        Rounded(new Rect(6, 1, ModuleRailsWidth - 12, 2), cyan, 1);
        float x = box.x + 13, y = box.y + 10;
        Label(new Rect(x, y, 330, 26), "动力模块滑轨", 20, white, true);
        var track = new Rect(x, y + 34, 197, 164);
        InsetPanel(track, line);
        float centerX = track.center.x, start = track.y + 19, end = track.yMax - 20;
        const float lateral = 58;
        float progress = modulePickupProgress / ModuleSlideTime;
        bool centered = Mathf.Abs(moduleRailOffset) <= ModuleRailCentered;
        Color state = moduleRailJammed ? red : centered ? cyan : amber;

        Fill(new Rect(centerX - lateral * ModuleRailCentered, start - 8, lateral * ModuleRailCentered * 2, end - start + 16),
            Color.Lerp(well, cyan, .20f));
        for (int i = -1; i <= 1; i += 2)
            Rounded(new Rect(centerX + i * 23 - 2, start - 8, 4, end - start + 16), line, 2);
        for (int i = 1; i <= ModuleStopCount; i++)
        {
            float stop = Mathf.Lerp(start, end, (float)i / (ModuleStopCount + 1));
            Fill(new Rect(centerX - 26, stop - 1, 52, 2), i <= ModuleStopsPassed ? cyan : soft);
        }
        Fill(new Rect(centerX - 32, end - 1, 64, 2), cyan);
        Label(new Rect(track.x + 7, end - 8, 42, 16), "终点", 12, cyan);
        float carriageX = centerX + moduleRailOffset * lateral, carriageY = Mathf.Lerp(start, end, progress);
        Rounded(new Rect(carriageX - 20, carriageY - 9, 40, 18), state, 4);
        Rounded(new Rect(carriageX - 14, carriageY - 5, 28, 10), plate, 2);

        float side = x + 208;
        Label(new Rect(side, y + 36, 130, 22), $"抽取进度  {Mathf.FloorToInt(progress * 100)}%", 13, white, true);
        DrawMeter(new Rect(side, y + 61, 130, 5), progress, cyan);
        Label(new Rect(side, y + 76, 130, 22), $"止退点  {ModuleStopsPassed}/{ModuleStopCount}", 14, soft);
        Label(new Rect(side, y + 104, 130, 27), !FieldAtModule ? "等待外勤就位" : moduleRailJammed ? "滑轨卡住" : centered ? "滑轨居中" : moduleRailOffset < 0 ? "模块向左偏" : "模块向右偏", 16, state, true);
        string next = !FieldAtModule ? "外勤到货柜后开始" : centered ? "外勤长按 E 抽拉" : moduleRailOffset < 0 ? "→ 向右微调" : "← 向左微调";
        Label(new Rect(side, y + 134, 130, 25), next, 14, FieldAtModule ? state : soft);
        Label(new Rect(side, y + 174, 130, 20), "青色带为居中区", 12, soft);
        bool enabled = GUI.enabled;
        GUI.enabled = enabled && FieldAtModule;
        if (CommandButton(new Rect(x, y + 207, 164, 34), "向左微调", "←", FieldAtModule && !centered && moduleRailOffset > 0)) AdjustModuleRail(-1);
        if (CommandButton(new Rect(x + 172, y + 207, 164, 34), "向右微调", "→", FieldAtModule && !centered && moduleRailOffset < 0)) AdjustModuleRail(1);
        GUI.enabled = enabled;
        GUI.matrix = matrix;
    }

    private void DrawBridgeAlarm()
    {
        var box = new Rect(HudMargin, BelowMissionHud, 434, 58);
        Panel(box, red);
        string status = incursion == Incursion.Alert ? $"强制回收信号 · 舰桥预警 {Mathf.CeilToInt(breachTimer)} 秒" :
            incursion == Incursion.AtHatch && !BridgeGateBroken ? $"实验体正在撞门 · 防御闸耐久 {bridgeGateIntegrity}%" :
            incursion == Incursion.Corridor || BridgeGateBroken && incursion == Incursion.AtHatch ? "实验体循收容信号逼近舰桥" :
            cargoHunter.Target == control ? "实验体正在追踪回收操作员" :
            cargoHunter.Target == field ? "实验体正在追踪外勤" : "实验体正在舰桥搜寻";
        string advice = role == 0 ? $"中控生命 {controlHp}/3" :
            incursion == Incursion.AtHatch && !BridgeGateBroken ? "离台到闸门内侧长按 R 修补 · 也可广播引开" :
            Tactical ? "Z 操作防御闸 · 切换监控后 X 广播" : "空格击退";
        Label(new Rect(box.x + 13, box.y + 4, 408, 25), status, 16, red, true);
        Label(new Rect(box.x + 13, box.y + 30, 408, 21), advice, 14, white);
    }
}
