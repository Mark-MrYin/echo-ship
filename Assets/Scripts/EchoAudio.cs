using System;
using UnityEngine;

public sealed partial class EchoPrototype
{
    private const int FootstepVariants = 12;
    private const float HunterMusicVolume = .42f, HunterMusicFadeIn = .85f, HunterMusicFadeOut = 2.15f;
    private readonly System.Random footstepRandom = new System.Random();
    private Transform shipAudioListener;
    private AudioSource localFootsteps;
    private AudioClip[] walkSounds, runSounds;
    private AudioClip gateOpenSound, gateCloseSound, creatureRoar, creatureAttack;
    private AudioSource hunterMusic;
    private float hunterMusicGain;
    private AudioSource generatorCrank, generatorFeedback;
    private AudioClip chargeSound;
    private AudioSource puzzleResultSpeaker;
    private AudioClip puzzlePassSound, puzzleFailSound;
    private byte playedPuzzleResult;
    private byte generatorResultNumber, playedGeneratorResult;
    private bool generatorSucceeded, generatorWasTurning;

    private sealed class FootstepOrder
    {
        private readonly int[] available = new int[FootstepVariants];
        private int remaining, last = -1;

        public int Next(System.Random random)
        {
            int index;
            if (remaining == 0)
            {
                remaining = available.Length;
                for (int i = 0; i < remaining; i++) available[i] = i;
                // Skip the previous set's last sample on the first draw of the next set.
                index = random.Next(last < 0 ? remaining : remaining - 1);
                if (last >= 0 && index >= last) index++;
            }
            else index = random.Next(remaining);

            last = available[index];
            available[index] = available[--remaining];
            return last;
        }
    }

    private void BuildGameAudio()
    {
        var listener = new GameObject("船员听音点", typeof(AudioListener));
        listener.transform.SetParent(transform, false);
        shipAudioListener = listener.transform;
        localFootsteps = MakeSoundSource(gameObject, 0);
        puzzleResultSpeaker = MakeSoundSource(gameObject, 0);
        puzzlePassSound = MakePuzzleResultCue("验收通过", 660, 880);
        puzzleFailSound = MakePuzzleResultCue("验收失败", 330, 220);
        walkSounds = LoadFootstepSounds("Walk");
        runSounds = LoadFootstepSounds("Run");
        gateOpenSound = Sound("GateOpen");
        gateCloseSound = Sound("GateClose");
        gateImpactSound = Sound("GateImpact");
        creatureRoar = Sound("CreatureRoar");
        creatureAttack = Sound("CreatureAttack");
        hunterMusic = MakeSoundSource(gameObject, 0);
        hunterMusic.clip = Sound("HunterPursuit");
        hunterMusic.loop = true;
        hunterMusic.priority = 150;
        hunterMusic.volume = 0;

        var crank = new GameObject("手摇发电机");
        crank.transform.SetParent(transform, false);
        crank.transform.position = World(Equipment[0], 1.12f);
        generatorCrank = MakeSoundSource(crank, 11);
        generatorCrank.clip = Sound("GeneratorCrank");
        generatorCrank.loop = true;
        generatorCrank.volume = .46f;
        generatorFeedback = MakeSoundSource(crank, 11);
        chargeSound = Sound("GeneratorCharge");
        var fault = new GameObject("设备故障声源");
        fault.transform.SetParent(transform, false);
        faultSpeaker = MakeSoundSource(fault, 30);
        generatorFaultSound = Sound("GeneratorMiss");
        puzzleFaultSound = Sound("PuzzleFault");

        field.Speaker = MakeSoundSource(field.Root.gameObject, 12);
        control.Speaker = MakeSoundSource(control.Root.gameObject, 12);
        var hunterVoice = new GameObject("实验体声源");
        hunterVoice.transform.SetParent(cargoHunter.Visual.Head, false);
        cargoHunter.Speaker = MakeSoundSource(hunterVoice, 22);
        foreach (Door door in doors.Values)
        {
            var motor = new GameObject("闸门电机");
            motor.transform.SetParent(door.Left.parent, false);
            motor.transform.position = World(door.Center, 1.15f);
            door.Speaker = MakeSoundSource(motor, 17);
        }
    }

    private static AudioClip Sound(string name) =>
        Resources.Load<AudioClip>("EchoSounds/" + name)
        ?? throw new InvalidOperationException("Missing sound effect: " + name);

    private static AudioClip MakePuzzleResultCue(string name, float first, float second)
    {
        const int sampleRate = 22050, note = 2646;
        var samples = new float[note * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            float elapsed = (i % note) / (float)sampleRate;
            float envelope = Mathf.Sin((i % note) * Mathf.PI / note);
            samples[i] = .35f * envelope * Mathf.Sin(elapsed * (i < note ? first : second) * 2 * Mathf.PI);
        }
        var clip = AudioClip.Create(name, samples.Length, 1, sampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private static AudioClip[] LoadFootstepSounds(string prefix)
    {
        var clips = new AudioClip[FootstepVariants];
        for (int i = 0; i < clips.Length; i++) clips[i] = Sound(prefix + (i + 1));
        return clips;
    }

    private static AudioSource MakeSoundSource(GameObject owner, float range)
    {
        var source = owner.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = range > 0 ? 1 : 0;
        source.dopplerLevel = 0;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 1.5f;
        source.maxDistance = Mathf.Max(2f, range);
        return source;
    }

    private void ResetGameAudio()
    {
        localFootsteps.Stop();
        hunterMusic.Stop();
        hunterMusicGain = hunterMusic.volume = 0;
        puzzleResultSpeaker.Stop();
        playedPuzzleResult = puzzleResultNumber;
        heardGateImpact = gateImpactNumber;
        gateImpactMotion = 0;
        roomBroadcastSpeaker.Stop();
        audibleBroadcastFeed = 0;
        generatorCrank.Stop();
        generatorFeedback.Stop();
        generatorWasTurning = false;
        playedGeneratorResult = generatorResultNumber;
        faultSpeaker.Stop();
        playedFault = faultNumber;
        field.Speaker.Stop();
        control.Speaker.Stop();
        field.PlayedFootstep = field.FootstepNumber;
        control.PlayedFootstep = control.FootstepNumber;
        foreach (Door door in doors.Values)
        {
            door.Speaker.Stop();
            door.LastSoundOpen = door.Open;
        }
        ResetHunterAudio(cargoHunter);
    }

    private void UpdateGameAudio()
    {
        UpdateGeneratorAudio();
        UpdateBroadcastAudio();
        UpdateHunterMusic(Time.unscaledDeltaTime);
        if (NeedsLobby) return;
        if (playedPuzzleResult != puzzleResultNumber)
        {
            playedPuzzleResult = puzzleResultNumber;
            if (clock < puzzleResultUntil)
                puzzleResultSpeaker.PlayOneShot(puzzlePassed ? puzzlePassSound : puzzleFailSound, .62f);
        }
        UpdateFaultAudio();
        UpdateGateImpactSound();
        PlayFootstep(field);
        PlayFootstep(control);
        foreach (var pair in doors)
        {
            Door door = pair.Value;
            if (door.LastSoundOpen == door.Open) continue;
            door.LastSoundOpen = door.Open;
            if (pair.Key == BridgeGate && BridgeGateBroken) continue;
            door.Speaker.PlayOneShot(door.Open ? gateOpenSound : gateCloseSound, .64f);
        }
        UpdateHunterAudio(cargoHunter);
    }

    private void UpdateHunterMusic(float dt)
    {
        // Target is authoritative and synchronized. It includes the search after losing direct sight.
        bool detected = Playing && !NeedsLobby && cargoHunter.Target != null;
        float previous = hunterMusicGain;
        hunterMusicGain = Mathf.MoveTowards(hunterMusicGain, detected ? 1 : 0,
            dt / (detected ? HunterMusicFadeIn : HunterMusicFadeOut));
        float blend = hunterMusicGain;
        hunterMusic.volume = HunterMusicVolume * blend * blend * (3 - 2 * blend);
        if (previous == 0 && blend > 0) hunterMusic.Play();
        else if (previous > 0 && blend == 0) hunterMusic.Stop();
    }

    private void UpdateGeneratorAudio()
    {
        bool turning = !NeedsLobby && !failed && !paused && panel && AtBridge && generatorStart >= 0;
        if (turning != generatorWasTurning)
        {
            generatorWasTurning = turning;
            if (turning) generatorCrank.Play();
            else generatorCrank.Stop();
        }
        if (generatorResultNumber == playedGeneratorResult) return;
        playedGeneratorResult = generatorResultNumber;
        if (!NeedsLobby && generatorSucceeded) generatorFeedback.PlayOneShot(chargeSound, .58f);
    }

    private void PlayFootstep(Actor actor)
    {
        if (actor.PlayedFootstep == actor.FootstepNumber) return;
        actor.PlayedFootstep = actor.FootstepNumber;
        float runWeight = actor.FootstepRunWeight / (float)byte.MaxValue;
        bool ownFoot = actor == Selected;
        AudioSource source = ownFoot ? localFootsteps : actor.Speaker;
        float volume = ownFoot ? .43f : .55f;
        // The two samples start together at contact, blending impact weight without adding a step.
        if (runWeight < 1)
            source.PlayOneShot(walkSounds[actor.WalkFootsteps.Next(footstepRandom)], volume * (1 - runWeight));
        if (runWeight > 0)
            source.PlayOneShot(runSounds[actor.RunFootsteps.Next(footstepRandom)], volume * runWeight);
    }

    private bool HunterIsPursuing(Hunter hunter) =>
        hunter.Target != null || incursion == Incursion.Corridor || incursion == Incursion.AtHatch;

    private void ResetHunterAudio(Hunter hunter)
    {
        hunter.Speaker.Stop();
        hunter.WasPursuing = HunterIsPursuing(hunter);
        hunter.LastSoundAttackAge = hunter.AttackAge;
        hunter.NextRoarTime = 0;
    }

    private void UpdateHunterAudio(Hunter hunter)
    {
        bool pursuing = HunterIsPursuing(hunter);
        bool beganChase = pursuing && !hunter.WasPursuing;
        bool beganAttack = hunter.AttackAge < AttackContact && hunter.AttackAge < hunter.LastSoundAttackAge;
        hunter.WasPursuing = pursuing;
        hunter.LastSoundAttackAge = hunter.AttackAge;
        if (beganAttack)
        {
            hunter.Speaker.Stop();
            hunter.Speaker.PlayOneShot(creatureAttack, .71f);
            hunter.NextRoarTime = Time.unscaledTime + 2;
        }
        else if (beganChase && Time.unscaledTime >= hunter.NextRoarTime)
        {
            hunter.Speaker.PlayOneShot(creatureRoar, .65f);
            hunter.NextRoarTime = Time.unscaledTime + 2;
        }
    }
}
