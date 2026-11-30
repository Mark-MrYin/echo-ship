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


def write_clip(name, duration, synthesize, peak, loop=False):
    samples = [synthesize(i / RATE) for i in range(round(duration * RATE))]
    if not loop:
        samples = [sample * fade(i / RATE, duration) for i, sample in enumerate(samples)]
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
        rail = (.58 + .42 * sin(TAU * 33 * t) ** 2) * (noise - rumble)
        motor = (.30 * sin(TAU * phase) + .11 * sin(TAU * phase * 2.97) + .67 * rumble + .13 * rail) * slide
        latch = (.55 * sin(TAU * 128 * t) + noise * .46) * attack_decay(t, .002, .020)
        release = t - .031
        if opening:
            latch += (.46 * sin(TAU * 710 * release) + .27 * noise) * attack_decay(release, .001, .013)
        end = t - stop
        slam = (.78 * sin(TAU * (68 if opening else 54) * end) + .37 * noise) * attack_decay(end, .002, .034)
        if not opening:
            bolt = end - .047
            slam += (.57 * sin(TAU * 465 * bolt) + .26 * noise) * attack_decay(bolt, .001, .021)
        return motor + latch + slam * (.61 if opening else .95)

    return sample


def hunter_step(clawed, variant):
    random = Random(1963 + variant + 300 * clawed)
    body = random.uniform(62, 86) if clawed else random.uniform(46, 65)
    panel = random.uniform(164, 216)
    claw_frequency = random.uniform(1150, 1700)
    low = 0

    def sample(t):
        nonlocal low
        noise = random.uniform(-1, 1)
        low += .14 * (noise - low)
        thump = sin(TAU * (body * t - 70 * t * t)) * attack_decay(t, .003, .043)
        deck = (.32 * sin(TAU * panel * t) + .58 * low) * attack_decay(t, .002, .037)
        edge = t - (.011 if clawed else .018)
        scrape = .45 * (noise - low) * attack_decay(edge, .002, .016)
        if clawed:
            scrape += .36 * sin(TAU * claw_frequency * edge) * attack_decay(edge, .001, .010)
        return thump * (.64 if clawed else 1) + deck + scrape

    return sample


def module_rail(duration):
    random = Random(1178)
    size = round(duration * RATE)
    grit = [random.uniform(-1, 1) for _ in range(size)]

    def sample(t):
        index = round(t * RATE)
        phase = TAU * t / duration
        texture = sum(grit[index - tap] for tap in range(9)) / 9
        scrape = .53 * texture + .07 * grit[index]
        rollers = .19 * sin(127 * phase) + .07 * sin(313 * phase + .33 * sin(7 * phase))
        rattle = sin(28 * phase) ** 8
        return (scrape + rollers) * (.71 + .16 * sin(3 * phase) + .13 * rattle)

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
    write_clip("GateOpen", .39, gate(True), .80)
    write_clip("GateClose", .41, gate(False), .91)
    for variant in range(1, 5):
        write_clip(f"HunterStep{variant}", .19, hunter_step(False, variant), .83)
        write_clip(f"ClawStep{variant}", .16, hunter_step(True, variant), .70)
    write_clip("ModuleRail", 1.25, module_rail(1.25), .72, loop=True)
    write_clip("GeneratorMiss", .42, equipment_fault(True), .82)
    write_clip("PuzzleFault", .41, equipment_fault(False), .73)
