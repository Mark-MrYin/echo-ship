"""Prepare the hunter's positional cues from colorsCrimsonTears' CC0 Monster roar."""
from math import exp, tau, tanh
from pathlib import Path
from sys import argv

from import_cc0_foley import read_mono, write_clip


def voice_segment(samples, rate, start, duration, speed, attack=False):
    bass = filtered = body = 0
    result = []
    high_pass = 1 - exp(-tau * 58 / rate)
    low_pass = 1 - exp(-tau * 3600 / rate)
    body_pass = 1 - exp(-tau * 215 / rate)
    for index in range(round(duration * rate)):
        time = index / rate
        frame = (start + time * speed) * rate
        first = int(frame)
        fraction = frame - first
        sample = samples[first] * (1 - fraction) + samples[first + 1] * fraction
        bass += high_pass * (sample - bass)
        filtered += low_pass * (sample - bass - filtered)
        body += body_pass * (filtered - body)
        voice = tanh(2.7 * (filtered + .68 * body))
        if attack:
            # Keep a low breath in the wind-up, then open up as the paw swings.
            release = max(0, time - .19)
            voice *= .26 + .74 * min(1, release / .13) * exp(-max(0, release - .17) / .19)
        result.append(voice)
    return result


if __name__ == "__main__":
    rate, source = read_mono(Path(argv[1]))
    roar = voice_segment(source, rate, .045, 1.72, .97)
    strike = voice_segment(source, rate, .53, .64, 1.13, attack=True)
    write_clip("CreatureRoar", rate, roar, .81, fade_in=.056, fade_out=.24)
    write_clip("CreatureAttack", rate, strike, .85, fade_in=.024, fade_out=.12)
