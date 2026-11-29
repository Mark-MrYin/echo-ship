"""Prepare Thimras and Brian MacIntosh's CC0 recordings for the prototype."""
from array import array
from math import exp, sin, tau
from pathlib import Path
from sys import argv, byteorder
import wave


OUTPUT = Path(__file__).resolve().parents[1] / "Assets" / "Resources" / "EchoSounds"


def read_mono(path):
    with wave.open(str(path), "rb") as clip:
        width, channels = clip.getsampwidth(), clip.getnchannels()
        rate, frames = clip.getframerate(), clip.getnframes()
        raw = clip.readframes(frames)
    frame_width = width * channels
    scale = channels * (1 << (width * 8 - 1))
    values = [
        sum(int.from_bytes(raw[pos + offset:pos + offset + width], "little", signed=True)
            for offset in range(0, frame_width, width)) / scale
        for pos in range(0, len(raw), frame_width)
    ]
    return rate, values


def write_clip(name, rate, samples, peak, fade_in=.003, fade_out=.022):
    mean = sum(samples) / len(samples)
    end = len(samples) - 1
    shaped = [
        (sample - mean) * min(1, i / (rate * fade_in), (end - i) / (rate * fade_out))
        for i, sample in enumerate(samples)
    ]
    gain = peak / max(map(abs, shaped))
    pcm = array("h", (round(sample * gain * 32767) for sample in shaped))
    if byteorder != "little":
        pcm.byteswap()
    with wave.open(str(OUTPUT / (name + ".wav")), "wb") as clip:
        clip.setparams((1, 2, rate, 0, "NONE", "not compressed"))
        clip.writeframes(pcm.tobytes())


def filter_clicks(samples, amount):
    smoothed = 0
    for sample in samples:
        smoothed += amount * (sample - smoothed)
        yield smoothed


def charge_motif(t):
    tone = 0
    for start, frequency in ((.075, 440), (.155, 659)):
        age = t - start
        if age >= 0:
            envelope = min(1, age / .012) * exp(-age / .073)
            tone += envelope * (sin(tau * frequency * age) + .16 * sin(tau * frequency * 2 * age))
    return tone


def deck_step(source_rate, sole, impact, impact_rate, attack, speed, sole_mix, running):
    sole = list(filter_clicks(sole[:round(.075 * source_rate)], .095))
    start = round(attack * impact_rate)
    impact = list(filter_clicks(impact[start:], .14))
    sole_peak = max(map(abs, sole))
    impact_peak = max(map(abs, impact))
    duration = .245 if running else .21
    mixed = []
    for index in range(round(duration * source_rate)):
        t = index / source_rate
        contact = sole[index] / sole_peak * exp(-t / .034) if index < len(sole) else 0
        position = t * impact_rate * speed
        first = int(position)
        plate = 0
        if first + 1 < len(impact):
            weight = position - first
            plate = (impact[first] * (1 - weight) + impact[first + 1] * weight) / impact_peak
        mixed.append(contact * sole_mix + plate * (1 - sole_mix))
    return mixed


def import_foley(source):
    OUTPUT.mkdir(parents=True, exist_ok=True)
    impacts = [(*read_mono(source / "thud2.wav"), .030), (*read_mono(source / "thud3.wav"), .017)]
    walk = (4, 8, 17, 1, 2, 5, 6, 13, 14, 16, 19, 21)
    run = (9, 12, 22, 3, 7, 10, 11, 18, 20, 23, 24, 25)
    speeds = (1.02, .95, .89, .99, .92, 1.07, .87, 1.04, .97, .91, 1.01, .94)
    sole_mixes = (.26, .26, .26, .42, .39, .34, .46, .36, .41, .35, .44, .38)
    for prefix, picks, running, peak in (("Walk", walk, False, .68), ("Run", run, True, .83)):
        for variant, (pick, speed, sole_mix) in enumerate(zip(picks, speeds, sole_mixes), 1):
            rate, samples = read_mono(source / "steps" / f"metal_steps_{pick:02}.wav")
            impact_rate, impact, attack = impacts[(variant - 1 + running) % len(impacts)]
            mixed = deck_step(rate, samples, impact, impact_rate, attack, speed, sole_mix, running)
            write_clip(f"{prefix}{variant}", rate, mixed, peak, fade_in=.003, fade_out=.04)

    rate, crank = read_mono(source / "mechanical1.wav")
    crank = crank[round(.07 * rate):round(.88 * rate)]
    write_clip("GeneratorCrank", rate, list(filter_clicks(crank, .35)), .65, fade_in=.015, fade_out=.027)

    rate, response = read_mono(source / "mechanical2.wav")
    contact = list(filter_clicks(response[round(.42 * rate):round(.59 * rate)], .29))
    pulse = max(map(abs, contact))
    charge = [
        (.26 * contact[i] / pulse if i < len(contact) else 0) + .13 * charge_motif(i / rate)
        for i in range(round(.38 * rate))
    ]
    write_clip("GeneratorCharge", rate, charge, .68)


if __name__ == "__main__":
    import_foley(Path(argv[1]))
