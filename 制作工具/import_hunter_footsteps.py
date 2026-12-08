"""Layer CC0 metal-grate footsteps and Thud2 into positional hunter footsteps."""
from math import exp, tau
from pathlib import Path
from sys import argv

from import_cc0_foley import read_mono, write_clip


def shaped_layer(samples, source_rate, rate, start, duration, speed, high, low):
    remove_dc = 1 - exp(-tau * high / rate)
    smooth = 1 - exp(-tau * low / rate)
    baseline = filtered = resonant = 0
    output = []
    for index in range(round(duration * rate)):
        frame = (start + index * speed / rate) * source_rate
        first = int(frame)
        blend = frame - first
        value = samples[first] * (1 - blend) + samples[first + 1] * blend
        baseline += remove_dc * (value - baseline)
        filtered += smooth * (value - baseline - filtered)
        resonant += smooth * (filtered - resonant)
        output.append(resonant)

    peak = max(map(abs, output))
    if peak < .001:
        raise ValueError(f"No usable contact around {start:.3f} seconds")
    return [value / peak for value in output]


def import_steps(metal_path, thud_path):
    metal_rate, metal = read_mono(metal_path)
    thud_rate, thud = read_mono(thud_path)
    rate = 44100
    variants = (
        ("HunterStep", (64.135, 64.693, 65.305, 68.905), (.84, .88, .81, .86), .235, .86),
        ("ClawStep", (3.105, 16.694, 30.877, 57.614), (1.03, .97, 1.06, 1.00), .174, .75),
    )

    for prefix, contacts, speeds, duration, peak in variants:
        heavy = prefix == "HunterStep"
        for index, (onset, speed) in enumerate(zip(contacts, speeds), 1):
            deck = shaped_layer(metal, metal_rate, rate, onset, duration, speed, 65, 3200 if heavy else 5100)
            impact = shaped_layer(thud, thud_rate, rate, .025, duration, speed * .83, 38, 180 if heavy else 385)
            deck_weight, impact_weight = (.52, 1.0) if heavy else (.82, .53)
            ring = .15 if heavy else .072
            step = [
                foot * deck_weight * exp(-frame / (rate * ring))
                + thump * impact_weight * exp(-frame / (rate * .14))
                for frame, (foot, thump) in enumerate(zip(deck, impact))
            ]
            write_clip(f"{prefix}{index}", rate, step, peak, fade_in=.003, fade_out=.038)


if __name__ == "__main__":
    if len(argv) != 3:
        raise SystemExit("Usage: import_hunter_footsteps.py <Metal Footsteps WAV> <Thud2 WAV>")
    import_steps(Path(argv[1]), Path(argv[2]))
