"""Generate the prototype's original mono sound effects as Unity-ready WAV files."""
from array import array
from math import exp, pi, sin
from pathlib import Path
from random import Random
from sys import byteorder
import wave


RATE = 24000
TAU = 2 * pi
OUTPUT = Path(__file__).resolve().parents[1] / "Assets" / "Resources" / "EchoSounds"


def attack_decay(t, attack, decay):
    if t < 0:
        return 0
    return min(1, t / attack) * exp(-t / decay)


def fade(t, duration):
    return min(1, t / .008, (duration - t) / .025)


def write_clip(name, duration, synthesize, peak):
    samples = [synthesize(i / RATE) * fade(i / RATE, duration) for i in range(round(duration * RATE))]
    gain = peak / max(map(abs, samples))
    pcm = array("h", (round(sample * gain * 32767) for sample in samples))
    if byteorder != "little":
        pcm.byteswap()
    with wave.open(str(OUTPUT / (name + ".wav")), "wb") as clip:
        clip.setparams((1, 2, RATE, 0, "NONE", "not compressed"))
        clip.writeframes(pcm.tobytes())


def gate(opening):
    random = Random(16 if opening else 39)
    rumble = 0
    stop = .276

    def sample(t):
        nonlocal rumble
        noise = random.uniform(-1, 1)
        rumble += .085 * (noise - rumble)
        slide = min(1, max(0, (t - .020) / .028), max(0, (stop - t) / .065))
        phase = 108 * t + (185 if opening else 125) * t * t
        motor = (.24 * sin(TAU * phase) + .075 * sin(TAU * phase * 2.97) + .63 * rumble) * slide
        latch = (.55 * sin(TAU * 128 * t) + noise * .55) * attack_decay(t, .002, .024)
        end = t - stop
        slam = (.78 * sin(TAU * (68 if opening else 54) * end) + .37 * noise) * attack_decay(end, .002, .034)
        return motor + latch + slam * (.61 if opening else .95)

    return sample


def equipment_fault(generator):
    random = Random(84 if generator else 209)
    offsets = (0, .066, .151) if generator else (0, .143)

    def sample(t):
        noise = random.uniform(-1, 1)
        signal = 0
        for index, offset in enumerate(offsets):
            age = t - offset
            if age < 0:
                continue
            if generator:
                strike = sin(TAU * (119 - 18 * index) * age) + .47 * sin(TAU * 700 * age)
                signal += (strike * .62 + .65 * noise) * attack_decay(age, .003, .033)
            else:
                phase = (780 - 150 * index) * age - 735 * age * age
                buzzer = sin(TAU * phase) + .28 * sin(TAU * 2.01 * phase)
                signal += (buzzer + .40 * noise) * attack_decay(age, .006, .058)
        return signal

    return sample


if __name__ == "__main__":
    OUTPUT.mkdir(parents=True, exist_ok=True)
    write_clip("GateOpen", .39, gate(True), .71)
    write_clip("GateClose", .41, gate(False), .77)
    write_clip("GeneratorMiss", .42, equipment_fault(True), .82)
    write_clip("PuzzleFault", .41, equipment_fault(False), .73)
