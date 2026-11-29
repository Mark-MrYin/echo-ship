using System;
using System.Collections;
using System.Diagnostics;
using UnityEngine;
using Debug = UnityEngine.Debug;

public sealed partial class EchoPrototype
{
    private IEnumerator VerifyFramePerformance()
    {
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;
        Debug.Log($"ECHO DEVICE {SystemInfo.graphicsDeviceName}, {Screen.width}x{Screen.height}");
        yield return SampleFrameWindow("lobby");
        automatedReview = true;
        roomMode = RoomMode.Practice;
        Restart();
        yield return SampleFrameWindow("opening");

        SwitchRole();
        control.Position = bridge;
        PlaceActor(control, Vector2.zero, 0);
        panel = true;
        SelectMonitor(1);
        yield return SampleFrameWindow("monitor");
        QualitySettings.shadows = ShadowQuality.Disable;
        yield return SampleFrameWindow("monitor/no shadows");
        camera3D.cullingMask = 0;
        yield return SampleFrameWindow("monitor/no scene");
        Application.Quit(0);
    }

    private static IEnumerator SampleFrameWindow(string name)
    {
        for (int i = 0; i < 30; i++) yield return null;
        var samples = new float[100];
        for (int i = 0; i < samples.Length; i++)
        {
            yield return null;
            samples[i] = Time.unscaledDeltaTime * 1000;
        }
        Array.Sort(samples);
        Debug.Log($"ECHO FRAME {name}: p50={samples[49]:F2} ms p95={samples[94]:F2} ms max={samples[99]:F2} ms");
    }

    private IEnumerator VerifyNavigationPerformance()
    {
        yield return null;
        foreach (Door door in doors.Values) door.Open = true;
        UpdateWorld(.4f);
        var routeTimes = new double[96];
        var probeTimes = new double[96];
        int routePoints = 0, clearProbes = 0;
        var timer = new Stopwatch();
        for (int i = -12; i < routeTimes.Length; i++)
        {
            bool gateOpen = i % 3 != 0;
            doors[BridgeGate].Open = gateOpen;
            Vector2 start = i % 2 == 0 ? new Vector2(60, 18) : new Vector2(9, 6.9f);
            Vector2 goal = i % 2 == 0 ? new Vector2(27, 13) : new Vector2(21.1f, 18.1f);
            timer.Restart();
            foreach (Vector2 waypoint in FindPath(start, goal, HunterRadius, 4800).Points)
                if (i >= 0) routePoints++;
            timer.Stop();
            double routeTime = timer.Elapsed.TotalMilliseconds;

            timer.Restart();
            for (int j = 0; j < 16; j++)
            {
                Vector2 probe = new Vector2(33.1f + j * .12f, 17.2f);
                bool clear = HunterRouteClear(probe, probe + Vector2.right * 4.5f);
                if (i >= 0 && clear) clearProbes++;
            }
            timer.Stop();
            if (i < 0) continue;
            routeTimes[i] = routeTime;
            probeTimes[i] = timer.Elapsed.TotalMilliseconds;
        }
        Array.Sort(routeTimes);
        Array.Sort(probeTimes);
        Debug.Log($"ECHO NAV PERF p95 route={routeTimes[91]:F3} ms, " +
            $"clearance={probeTimes[91]:F3} ms; {routePoints} waypoints and {clearProbes} clear probes");
        Application.Quit(0);
    }
}
