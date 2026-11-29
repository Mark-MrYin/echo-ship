using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed partial class EchoPrototype
{
    private const int CircuitCount = 6, ChannelCount = 6;
    private readonly int[] cableBasePorts = new int[4];
    private readonly int[] busAmps = new int[CircuitCount], busTypes = new int[CircuitCount];
    private static readonly string[] busTypeNames = { "辅助", "稳压", "旁路" };
    private int powerAnswer, targetCircuits, targetAmps, targetBusType, targetBusCount;
    private int activeEchoThreshold, isolationEchoThreshold, leakPressureThreshold;
    private bool labLeakHighEcho;
    private bool puzzleHistoryWritable = true;
    private readonly System.Random puzzleRandom = new System.Random();

    private readonly AnswerCycle cableCycle = new AnswerCycle("cable", Enumerable.Range(0, 256).ToArray());
    private readonly AnswerCycle powerCycle = new AnswerCycle("power", Enumerable.Range(0, 1 << CircuitCount)
        .Where(mask => CountBits(mask) >= 2 && CountBits(mask) <= 4).ToArray());
    private readonly AnswerCycle labCycle = new AnswerCycle("lab", Enumerable.Range(0, ChannelCount * ChannelCount)
        .Where(pair => pair / ChannelCount != pair % ChannelCount).ToArray());

    private sealed class AnswerCycle
    {
        private readonly string key;
        private readonly int[] options;
        private readonly List<int> used = new List<int>();
        private bool loaded;

        internal AnswerCycle(string puzzle, int[] options)
        {
            key = "Echo.Answers.v1." + puzzle;
            this.options = options;
        }

        internal int Draw(bool persist, System.Random random)
        {
            if (persist && !loaded)
            {
                foreach (string entry in PlayerPrefs.GetString(key, "").Split(','))
                    if (int.TryParse(entry, out int value) && options.Contains(value) && !used.Contains(value)) used.Add(value);
                loaded = true;
            }
            int[] available = options.Where(value => !used.Contains(value)).ToArray();
            if (available.Length == 0)
            {
                int last = used[used.Count - 1];
                used.Clear();
                available = options.Where(value => value != last).ToArray();
            }
            int answer = available[random.Next(available.Length)];
            used.Add(answer);
            return answer;
        }

        internal void Save() => PlayerPrefs.SetString(key, string.Join(",", used));
    }

    private void GeneratePuzzles(bool persist)
    {
        persist &= puzzleHistoryWritable;
        int wiringAnswer = cableCycle.Draw(persist, puzzleRandom);
        int orangeMask = puzzleRandom.Next(1, 15);
        for (int i = 0; i < cableSymbols.Length; i++) cableSymbols[i] = i;
        Shuffle(cableSymbols);
        for (int i = 0; i < cableSymbols.Length; i++)
        {
            int port = ((wiringAnswer >> (2 * i)) & 3) + 1;
            cableReversed[i] = (orangeMask & 1 << i) != 0;
            cableBasePorts[cableSymbols[i]] = cableReversed[i] ? ReverseCablePort(port) : port;
        }

        powerAnswer = powerCycle.Draw(persist, puzzleRandom);
        for (int i = 0; i < CircuitCount; i++) busTypes[i] = i / 2;
        Shuffle(busTypes);
        int category = puzzleRandom.Next(busTypeNames.Length);
        int[] currents = Enumerable.Range(2, 13).ToArray();
        for (int attempt = 0; attempt < 140; attempt++)
        {
            Shuffle(currents);
            Array.Copy(currents, busAmps, CircuitCount);
            SetPowerRequirements(powerAnswer, category);
            if (Enumerable.Range(1, (1 << CircuitCount) - 1).Count(mask => ValidatePower(mask) == 0) == 1) break;
            if (attempt == 139)
            {
                for (int i = 0; i < CircuitCount; i++) busAmps[i] = 1 << i;
                Shuffle(busAmps);
                SetPowerRequirements(powerAnswer, category);
            }
        }

        int sample = labCycle.Draw(persist, puzzleRandom);
        labActive = sample / ChannelCount;
        labLeak = sample % ChannelCount;
        activeEchoThreshold = puzzleRandom.Next(32, 57);
        isolationEchoThreshold = puzzleRandom.Next(28, 61);
        leakPressureThreshold = puzzleRandom.Next(15, 29);
        labLeakHighEcho = puzzleRandom.Next(2) == 1;
        GenerateSampleReadings();
        if (persist)
        {
            try
            {
                cableCycle.Save();
                powerCycle.Save();
                labCycle.Save();
                PlayerPrefs.Save();
            }
            catch (PlayerPrefsException e)
            {
                puzzleHistoryWritable = false;
                Debug.LogWarning($"Puzzle history could not be saved. It will remain available in memory. {e.Message}");
            }
        }
    }

    private void GenerateSampleReadings()
    {
        int highPressureDecoys = puzzleRandom.Next(1, ChannelCount - 2);
        var decoys = new int[ChannelCount - 2];
        for (int i = 0; i < highPressureDecoys; i++) decoys[i] = 1;
        Shuffle(decoys);
        int next = 0;
        for (int i = 0; i < ChannelCount; i++)
        {
            bool dangerous = i == labLeak;
            if (i != labActive && i != labLeak) dangerous = decoys[next++] == 1;
            int echoCutoff = dangerous ? isolationEchoThreshold : activeEchoThreshold;
            bool highEcho = dangerous ? (i == labLeak) == labLeakHighEcho : i == labActive;
            labEcho[i] = highEcho ? puzzleRandom.Next(echoCutoff, 76) : puzzleRandom.Next(12, echoCutoff);
            labPressure[i] = dangerous ? puzzleRandom.Next(leakPressureThreshold, 41) : puzzleRandom.Next(4, leakPressureThreshold);
        }
    }

    private void SetPowerRequirements(int mask, int category)
    {
        targetBusType = category;
        (targetCircuits, targetAmps, targetBusCount) = GetPowerLoad(mask);
    }

    private static int CountBits(int mask)
    {
        int count = 0;
        for (; mask != 0; mask &= mask - 1) count++;
        return count;
    }

    private void Shuffle(int[] values)
    {
        for (int i = values.Length - 1; i > 0; i--)
        {
            int j = puzzleRandom.Next(i + 1);
            (values[i], values[j]) = (values[j], values[i]);
        }
    }
}
