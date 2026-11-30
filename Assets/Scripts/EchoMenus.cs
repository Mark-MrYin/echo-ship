using System;
using UnityEngine;
using UnityEngine.UIElements;

public sealed partial class EchoPrototype
{
    private enum MenuScreen { Hidden, Lobby, Join, Hosting, Connecting, Pause, Success, Failure }

    private PanelSettings menuPanel;
    private VisualElement menuRoot;
    private MenuScreen menuScreen;
    private Label menuStatus;
    private Texture2D menuArtwork;
    private Texture2D menuShade;
    private AudioSource menuButtonSpeaker;
    private AudioClip menuButtonClick;
    private bool joinFormOpen;

    private void LateUpdate()
    {
        if (field == null) return;

        if (NeedsLobby && Application.isFocused && Input.GetKeyDown(KeyCode.Escape))
        {
            if (Host || Guest) CloseRoom();
            else if (joinFormOpen) CloseJoinForm();
        }

        MenuScreen next = NeedsLobby
            ? Host ? MenuScreen.Hosting : Guest ? MenuScreen.Connecting : joinFormOpen ? MenuScreen.Join : MenuScreen.Lobby
            : step == Step.Escaped ? MenuScreen.Success : failed ? MenuScreen.Failure
            : paused ? MenuScreen.Pause : MenuScreen.Hidden;

        if (next != menuScreen)
        {
            if (menuRoot == null) InitializeMenus();
            menuScreen = next;
            menuRoot.Clear();
            menuStatus = null;
            menuRoot.style.display = next == MenuScreen.Hidden ? DisplayStyle.None : DisplayStyle.Flex;

            if (next == MenuScreen.Lobby || next == MenuScreen.Join || next == MenuScreen.Hosting || next == MenuScreen.Connecting)
                BuildLobbyMenu();
            else if (next == MenuScreen.Pause)
                BuildPauseMenu();
            else if (next == MenuScreen.Success || next == MenuScreen.Failure)
                BuildResultMenu(next == MenuScreen.Success);
        }

        if (menuStatus != null)
            menuStatus.text = roomStatus;
    }

    private void InitializeMenus()
    {
        menuPanel = ScriptableObject.CreateInstance<PanelSettings>();
        menuPanel.themeStyleSheet = Resources.Load<ThemeStyleSheet>("EchoMenus/EchoMenuTheme");
        menuPanel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
        menuPanel.screenMatchMode = PanelScreenMatchMode.Expand;
        menuPanel.referenceResolution = new Vector2Int(1366, 768);

        var menus = new GameObject("回声号菜单");
        menus.transform.SetParent(transform, false);
        menuButtonSpeaker = MakeSoundSource(menus, 0);
        menuButtonClick = CreateButtonClick("菜单确认键", 820, 2480, 1320);
        menus.SetActive(false);
        var document = menus.AddComponent<UIDocument>();
        document.panelSettings = menuPanel;
        menus.SetActive(true);

        menuRoot = document.rootVisualElement;
        menuRoot.AddToClassList("echo-menu");
        menuRoot.styleSheets.Add(Resources.Load<StyleSheet>("EchoMenus/EchoMenus"));
        var menuFont = Resources.Load<Font>("EchoMenus/NotoSansCJKsc-Regular");
        menuRoot.style.unityFontDefinition = FontDefinition.FromFont(menuFont);
        menuArtwork = Resources.Load<Texture2D>("EchoMenus/EchoDeckTitle");
        if (menuArtwork == null) menuArtwork = Resources.Load<Texture2D>("EchoMenus/CargoMenu");
        menuShade = CreateMenuShade();
    }

    private void BuildLobbyMenu()
    {
        var screen = MenuElement(menuRoot, "lobby");
        screen.style.backgroundImage = new StyleBackground(menuArtwork);
        var shade = MenuElement(screen, "lobby-shade");
        shade.pickingMode = PickingMode.Ignore;
        shade.style.backgroundImage = new StyleBackground(menuShade);

        var signature = MenuElement(screen, "ship-signature");
        MenuElement(signature, "ship-indicator");
        MenuLabel(signature, "回声号", "ship-name");

        var content = MenuElement(screen, "lobby-content");
        content.AddToClassList("lobby-reveal");
        content.schedule.Execute(() => content.RemoveFromClassList("lobby-reveal")).StartingIn(25);
        if (menuScreen == MenuScreen.Lobby)
        {
            MenuLabel(content, "失控航域", "game-title");
            MenuLabel(content, "双人协作撤离", "game-intro");
            BuildRoomActions(MenuElement(content, "lobby-actions"));
            var quit = MenuButton(screen, "退出游戏", "lobby-quit", Application.Quit);
            quit.name = "quit-game";
            return;
        }

        var room = MenuElement(content, "lobby-room");
        switch (menuScreen)
        {
            case MenuScreen.Join: BuildJoinMenu(room); break;
            case MenuScreen.Hosting: BuildHostingMenu(room); break;
            case MenuScreen.Connecting: BuildConnectingMenu(room); break;
        }
    }

    private static Texture2D CreateMenuShade()
    {
        const int resolution = 64;
        var shade = new Texture2D(resolution, resolution, TextureFormat.RGBA32, false) { name = "Menu readability mask" };
        var pixels = new Color32[resolution * resolution];
        for (int y = 0; y < resolution; y++)
        for (int x = 0; x < resolution; x++)
        {
            float u = x / (resolution - 1f), v = y / (resolution - 1f);
            float left = .55f * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.20f, .55f, u)));
            float edge = .33f * Mathf.Pow(Mathf.Abs(v - .5f) * 2, 4);
            pixels[y * resolution + x] = new Color(0, 0, 0, 1 - (1 - left) * (1 - edge));
        }
        shade.SetPixels32(pixels);
        shade.wrapMode = TextureWrapMode.Clamp;
        shade.Apply(false, true);
        return shade;
    }

    private void BuildRoomActions(VisualElement actions)
    {
        LobbyCommand(actions, "host-room", "创建房间", "外勤", () => HostRoom());
        LobbyCommand(actions, "open-join", "加入房间", "中控", () => { roomStatus = ""; joinFormOpen = true; });
        LobbyCommand(actions, "start-practice", "单人测试", "", () => { roomMode = RoomMode.Practice; Restart(); });
        menuStatus = MenuLabel(actions, roomStatus, "room-error");
    }

    private void LobbyCommand(VisualElement actions, string id, string caption, string role, Action activate)
    {
        var command = MenuButton(actions, "", "lobby-command", activate);
        command.name = id;
        command.tooltip = string.IsNullOrEmpty(role) ? caption : $"{caption} · {role}";
        MenuElement(command, "command-mark").pickingMode = PickingMode.Ignore;
        MenuLabel(command, caption, "command-label").pickingMode = PickingMode.Ignore;
        if (!string.IsNullOrEmpty(role)) MenuLabel(command, role, "command-role").pickingMode = PickingMode.Ignore;
    }

    private void BuildJoinMenu(VisualElement room)
    {
        MenuLabel(room, "加入房间", "lobby-heading");
        MenuLabel(room, "作为中控加入。请和外勤接入同一局域网。", "room-hint");
        MenuLabel(room, "主机 IPv4 地址", "field-label");
        var joinRow = MenuElement(room, "join-row");
        var address = new TextField { name = "room-ip", maxLength = 39, value = joinAddress };
        address.AddToClassList("address-field");
        address.RegisterValueChangedCallback(change => joinAddress = change.newValue);
        address.RegisterCallback<KeyDownEvent>(key =>
        {
            if (key.keyCode != KeyCode.Return && key.keyCode != KeyCode.KeypadEnter) return;
            key.StopPropagation();
            menuButtonSpeaker.PlayOneShot(menuButtonClick, .55f);
            JoinRoom(joinAddress);
        }, TrickleDown.TrickleDown);
        joinRow.Add(address);
        MenuButton(joinRow, "连接", "action-primary join-button", () => JoinRoom(joinAddress)).name = "connect-room";
        menuStatus = MenuLabel(room, roomStatus, "room-error");
        MenuButton(room, "返回 · Esc", "action-quiet room-back", CloseJoinForm).name = "close-join";
        address.schedule.Execute(address.Focus);
    }

    private void CloseJoinForm()
    {
        joinFormOpen = false;
        roomStatus = "";
    }

    private void BuildHostingMenu(VisualElement room)
    {
        MenuLabel(room, "房间已创建", "lobby-heading");
        menuStatus = MenuLabel(room, roomStatus, "room-feedback");
        MenuLabel(room, "把下方任一主机地址发给中控。", "field-label");
        if (string.IsNullOrEmpty(localAddresses))
            MenuLabel(room, "未找到局域网 IPv4 地址。", "room-error");
        else
        {
            var addresses = new ScrollView();
            addresses.AddToClassList("address-list");
            room.Add(addresses);
            foreach (string address in localAddresses.Split(new[] { "  /  " }, StringSplitOptions.RemoveEmptyEntries))
            {
                var row = MenuElement(addresses, "address-row");
                MenuLabel(row, address, "address-value");
                var copy = MenuButton(row, "复制", "action-secondary", () => GUIUtility.systemCopyBuffer = address);
                copy.clicked += () => copy.text = "已复制";
            }
        }
        MenuButton(room, "关闭房间 · Esc", "action-quiet room-back", CloseRoom);
    }

    private void BuildConnectingMenu(VisualElement room)
    {
        menuStatus = MenuLabel(room, roomStatus, "lobby-heading");
        MenuLabel(room, "主机 IPv4 地址", "field-label");
        MenuLabel(room, joinAddress.Trim(), "address-value connecting-address");
        MenuButton(room, "取消连接 · Esc", "action-quiet room-back", CloseRoom);
    }

    private void BuildResultMenu(bool success)
    {
        var screen = MenuElement(menuRoot, "menu-overlay");
        var report = MenuElement(screen, success ? "report report-success" : "report report-failure");
        var header = MenuElement(report, "report-header");
        MenuLabel(header, "回声号撤离记录", "report-brand");
        MenuLabel(header, Practice ? "单人测试" : "局域网联机", "report-mode");

        MenuLabel(report, success ? "撤离成功" : "撤离失败", "report-title");
        MenuLabel(report, success ? "两名船员已登舱，逃生舱已发射。" :
            string.IsNullOrWhiteSpace(tone) ? "本轮撤离已终止。" : tone, "report-summary");

        var facts = MenuElement(report, "report-facts");
        int seconds = Mathf.FloorToInt(Mathf.Max(0, clock));
        var duration = MenuElement(facts, "report-fact report-duration");
        MenuLabel(duration, "本轮用时", "fact-label");
        MenuLabel(duration, $"{seconds / 60:00}:{seconds % 60:00}", "fact-time");
        var stage = MenuElement(facts, "report-fact report-stage");
        MenuLabel(stage, success ? "撤离地点" : "最后任务", "fact-label");
        MenuLabel(stage, success ? "F 逃生舱" : titles[(int)step], "fact-value");

        var actions = MenuElement(report, "result-actions");
        if (Practice || Host) MenuButton(actions, "重新开始", "action-primary", Restart);
        MenuButton(actions, "返回主菜单", Practice || Host ? "action-secondary" : "action-primary", ReturnToLobby);
        MenuButton(actions, "退出游戏", "action-quiet", Application.Quit);
    }

    private void BuildPauseMenu()
    {
        var screen = MenuElement(menuRoot, "menu-overlay");
        var report = MenuElement(screen, "report report-pause");
        var header = MenuElement(report, "report-header");
        MenuLabel(header, "回声号", "report-brand");
        MenuLabel(header, Practice ? "单人测试" : "局域网联机", "report-mode");
        MenuLabel(report, "游戏菜单", "report-title");
        if (!Practice) MenuLabel(report, "房间仍在运行。", "report-summary");

        MenuSlider(report, "鼠标灵敏度", MinMouseSensitivity, MaxMouseSensitivity, mouseSensitivity, false);
        MenuSlider(report, "垂直视野", MinFieldOfView, MaxFieldOfView, playerFieldOfView, true);
        MenuLabel(report, "WASD 移动    Shift 冲刺    E 交互    空格 击退    M 地图" +
            (Practice ? "    Tab 换岗" : ""), "pause-keys");

        var actions = MenuElement(report, "result-actions");
        MenuButton(actions, "继续游戏 · Esc", "action-primary", () => { PlayerPrefs.Save(); paused = false; SyncCursor(); });
        if (Practice) MenuButton(actions, "重新开始", "action-secondary", Restart);
        MenuButton(actions, "返回主菜单", "action-secondary", ReturnToLobby);
        MenuButton(actions, "退出游戏", "action-secondary", Application.Quit);
    }

    private void MenuSlider(VisualElement parent, string caption, float min, float max, float initial, bool isFov)
    {
        var row = MenuElement(parent, "setting-row");
        MenuLabel(row, caption, "setting-name");
        var slider = new Slider(min, max) { value = initial, tooltip = caption };
        slider.AddToClassList("setting-slider");
        row.Add(slider);
        var readout = MenuLabel(row, isFov ? $"{initial:F0}°" : initial.ToString("F2"), "setting-value");
        slider.RegisterValueChangedCallback(change =>
        {
            float value = isFov ? Mathf.Round(change.newValue) : Mathf.Round(change.newValue * 100) / 100;
            if (isFov)
            {
                playerFieldOfView = value;
                camera3D.fieldOfView = value;
                PlayerPrefs.SetFloat(FieldOfViewKey, value);
            }
            else
            {
                mouseSensitivity = value;
                PlayerPrefs.SetFloat(MouseSensitivityKey, value);
            }
            readout.text = isFov ? $"{value:F0}°" : value.ToString("F2");
        });
    }

    private void ReturnToLobby()
    {
        PlayerPrefs.Save();
        CloseRoom();
        joinFormOpen = false;
        Restart();
    }

    private static VisualElement MenuElement(VisualElement parent, string classes) =>
        AddMenuElement(parent, new VisualElement(), classes);

    private static Label MenuLabel(VisualElement parent, string text, string classes) =>
        AddMenuElement(parent, new Label(text), classes);

    private Button MenuButton(VisualElement parent, string text, string classes, Action clicked)
    {
        var button = AddMenuElement(parent, new Button { text = text }, "menu-action " + classes);
        var release = button.schedule.Execute(() => button.RemoveFromClassList("menu-pressed"));
        release.Pause();
        button.clicked += () =>
        {
            button.AddToClassList("menu-pressed");
            release.ExecuteLater(110);
            menuButtonSpeaker.PlayOneShot(menuButtonClick, .55f);
            clicked();
        };
        return button;
    }

    private static AudioClip CreateButtonClick(string name, float toneFrequency, float contactFrequency, int sampleCount)
    {
        const int sampleRate = 24000;
        var samples = new float[sampleCount];
        for (int i = 0; i < samples.Length; i++)
        {
            float time = i / (float)sampleRate;
            float amplitude = Mathf.Min(i / 34f, 1) * Mathf.Pow(1 - i / (float)sampleCount, 3);
            float tone = Mathf.Sin(Mathf.PI * 2 * (toneFrequency * time - 1600 * time * time));
            samples[i] = amplitude * (.24f * tone + .058f * Mathf.Sin(Mathf.PI * 2 * contactFrequency * time));
        }
        var clip = AudioClip.Create(name, sampleCount, 1, sampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private static T AddMenuElement<T>(VisualElement parent, T element, string classes) where T : VisualElement
    {
        foreach (string styleClass in classes.Split(' ')) element.AddToClassList(styleClass);
        parent.Add(element);
        return element;
    }
}
