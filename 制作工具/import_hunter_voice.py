"""Prepare the hunter's positional cues from trazzz123's CC0 Deep Monster Roar."""
from math import exp, tau, tanh
from pathlib import Path
from sys import argv

from import_cc0_foley import read_mono, write_clip


def voice_segment(samples, rate, start, duration, speed, attack=False):
    bass = filtered = 0
    result = []
    high_pass = 1 - exp(-tau * 58 / rate)
    low_pass = 1 - exp(-tau * 3600 / rate)
    for index in range(round(duration * rate)):
        time = index / rate
        frame = (start + time * speed) * rate
        first = int(frame)
        fraction = frame - first
        sample = samples[first] * (1 - fraction) + samples[first + 1] * fraction
        bass += high_pass * (sample - bass)
        filtered += low_pass * (sample - bass - filtered)
        voice = tanh(2.7 * filtered)
        if attack:
            # Keep a low breath in the wind-up, then open up as the paw swings.
            release = max(0, time - .19)
            voice *= .26 + .74 * min(1, release / .13) * exp(-max(0, release - .17) / .19)
        result.append(voice)
    return result


if __name__ == "__main__":
    rate, source = read_mono(Path(argv[1]))
    roar = voice_segment(source, rate, .09, 1.62, 1.10)
    strike = voice_segment(source, rate, .13, .64, 1.23, attack=True)
    write_clip("CreatureRoar", rate, roar, .79, fade_in=.075, fade_out=.28)
    write_clip("CreatureAttack", rate, strike, .83, fade_in=.038, fade_out=.13)
