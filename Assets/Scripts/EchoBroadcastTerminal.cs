using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class EchoPrototype
{
    private const float BroadcastMountHeight = 2.04f;
    private const float BroadcastWallInset = .108f;
    private const float BroadcastDishOffset = .79f;
    private const float BroadcastEmitterRise = .06f;
    private const int BroadcastLabelHalfWidth = 89;
    private const int DishSegments = 32;
    private static readonly int BroadcastEmissionColor = Shader.PropertyToID("_EmissionColor");
    private static readonly Color[] BroadcastGlow =
    {
        new Color(.08f, .34f, .46f), new Color(.10f, 1.12f, 1.30f), new Color(2.1f, .73f, .08f)
    };
    private Transform[] broadcastPods;
    private MeshRenderer[] broadcastModels;
    private int[] broadcastGlowStates;
    private MaterialPropertyBlock broadcastGlowBlock;
    private LineRenderer[] broadcastWaves;

    private void BuildBroadcastTerminals()
    {
        broadcastPods = new Transform[feeds.Length];
        broadcastModels = new MeshRenderer[feeds.Length];
        broadcastGlowStates = new int[feeds.Length];
        broadcastGlowBlock = new MaterialPropertyBlock();
        var waveMaterial = new Material(overlayShader) { color = new Color(1, .54f, .12f) };
        Mesh model = artwork["Broadcast"];

        for (int i = 1; i < feeds.Length; i++)
        {
            var device = new GameObject(feeds[i].Name + " / 壁挂声诱广播", typeof(MeshFilter), typeof(MeshRenderer));
            device.transform.SetParent(transform, false);
            device.transform.position = World(feeds[i].Mount + Vector2.up * BroadcastWallInset, BroadcastMountHeight);
            device.GetComponent<MeshFilter>().sharedMesh = model;
            broadcastModels[i] = device.GetComponent<MeshRenderer>();
            broadcastModels[i].sharedMaterial = broadcastArtMaterial;

            var emitter = new GameObject("碟面声源").transform;
            emitter.SetParent(device.transform, false);
            emitter.localPosition = new Vector3(model.bounds.center.x, BroadcastEmitterRise, BroadcastWallInset - BroadcastDishOffset);
            emitter.localRotation = Quaternion.Euler(0, 180, 0);
            broadcastPods[i] = emitter;
        }

        broadcastWaves = new LineRenderer[3];
        for (int i = 0; i < broadcastWaves.Length; i++)
        {
            broadcastWaves[i] = MakeSignalLine("声诱传播波纹", transform, waveMaterial, DishSegments, .033f, true);
            broadcastWaves[i].enabled = false;
        }
    }

    private static LineRenderer MakeSignalLine(string name, Transform parent, Material material, int points, float width, bool loop)
    {
        var signal = new GameObject(name).AddComponent<LineRenderer>();
        signal.transform.SetParent(parent, false);
        signal.useWorldSpace = false;
        signal.shadowCastingMode = ShadowCastingMode.Off;
        signal.sharedMaterial = material;
        signal.positionCount = points;
        signal.widthMultiplier = width;
        signal.loop = loop;
        return signal;
    }

    private void UpdateBroadcastTerminalLights(bool monitorView)
    {
        for (int i = 1; i < broadcastModels.Length; i++)
        {
            int state = i == broadcastFeed ? 2 : monitorView && monitor == i ? 1 : 0;
            if (broadcastGlowStates[i] == state) continue;
            broadcastGlowStates[i] = state;
            broadcastGlowBlock.SetColor(BroadcastEmissionColor, BroadcastGlow[state]);
            broadcastModels[i].SetPropertyBlock(broadcastGlowBlock);
        }
        bool showWaves = monitorView && Playing && !mapOpen && monitor == broadcastFeed;
        for (int i = 0; i < broadcastWaves.Length; i++)
        {
            LineRenderer wave = broadcastWaves[i];
            wave.enabled = showWaves;
            if (!showWaves) continue;
            Transform dish = broadcastPods[monitor];
            float phase = Mathf.Repeat(Time.time * .87f + i / (float)broadcastWaves.Length, 1);
            float radius = Mathf.Lerp(.38f, 1.40f, phase);
            wave.transform.SetPositionAndRotation(dish.position + dish.forward * (.23f + phase * .62f), dish.rotation);
            wave.widthMultiplier = Mathf.Lerp(.038f, .005f, phase);
            for (int point = 0; point < DishSegments; point++)
            {
                float angle = point * Mathf.PI * 2 / DishSegments;
                wave.SetPosition(point, new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 0));
            }
        }
    }

    private bool TryGetBroadcastHotspot(float width, float height, out Rect frame)
    {
        frame = default;
        if (!MonitorView) return false;
        Rect monitorFrame = MonitorFrame(width, height);
        Vector2 speaker = MonitorScreenPoint(broadcastPods[monitor].position, monitorFrame);
        if (!monitorFrame.Contains(speaker)) return false;
        frame = new Rect(speaker.x - 29, speaker.y - 24, 58, 48);
        float left = PuzzlePanelVisible ? HudMargin + PuzzleWidth : HudMargin + 366;
        return frame.center.x - BroadcastLabelHalfWidth > left && frame.center.x + BroadcastLabelHalfWidth < width - 388
            && frame.yMin > 120 && frame.yMax + 33 < height - 70;
    }

    private void ClickMonitoredBroadcast()
    {
        if (MonitorView && Playing && !mapOpen) StartRoomBroadcast(monitor);
    }

    private void DrawMonitorBroadcast(float width, float height)
    {
        if (!TryGetBroadcastHotspot(width, height, out Rect frame)) return;
        bool onAir = broadcastFeed == monitor;
        var label = new Rect(frame.center.x - BroadcastLabelHalfWidth, frame.yMax + 6, BroadcastLabelHalfWidth * 2, 27);
        var hit = Rect.MinMaxRect(label.xMin, frame.yMin, label.xMax, label.yMax);
        bool hover = hit.Contains(Event.current.mousePosition);
        Color accent = onAir ? amber : cyan;
        Fill(frame, new Color(accent.r, accent.g, accent.b, hover ? .29f : .10f));
        for (int side = 0; side < 2; side++)
        {
            float x = side == 0 ? frame.x : frame.xMax - 12;
            float edge = side == 0 ? frame.x : frame.xMax - 2;
            Fill(new Rect(x, frame.y, 12, 2), accent);
            Fill(new Rect(x, frame.yMax - 2, 12, 2), accent);
            Fill(new Rect(edge, frame.y, 2, 12), accent);
            Fill(new Rect(edge, frame.yMax - 12, 2, 12), accent);
        }
        Panel(label, accent);
        string caption = onAir ? $"{BroadcastPhaseLabel} · {Mathf.CeilToInt(broadcastRemaining)} 秒" :
            step < Step.Cargo ? "声诱广播 · 接线后启用" : $"声诱广播 · {BroadcastCost} 格";
        Label(label, caption, 14, accent, true, TextAnchor.MiddleCenter);
        if (GUI.Button(hit, GUIContent.none, GUIStyle.none)) ClickMonitoredBroadcast();
    }
}
