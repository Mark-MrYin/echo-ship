"""Create the original pursuit cue used by Echo Ship as a seamless stereo loop."""
from pathlib import Path
import sys
import wave

import numpy as np


RATE = 48000
LENGTH = 16
TIME = np.arange(RATE * LENGTH) / RATE
TAU = 2 * np.pi


def osc(hz, phase=0):
    # Every oscillator lands on the same phase at the loop seam.
    return np.sin(TAU * (round(hz * LENGTH) / LENGTH) * TIME + phase)


def hit(at, hz, decay):
    elapsed = (TIME - at) % LENGTH
    envelope = (1 - np.exp(-88 * elapsed)) * np.exp(-decay * elapsed)
    bend = 2.15 * (1 - np.exp(-21 * elapsed))
    return envelope * np.sin(TAU * hz * elapsed + bend)


def track():
    tension = .52 + .32 * osc(.125, -.6) + .14 * osc(.25, 1.5)
    bass = (.13 * osc(43.65) + .063 * osc(87.31, .35) + .025 * osc(130.81, .6)) * (.71 + .22 * osc(.25))
    dissonance = tension * (.053 * osc(61.74, 1.4) + .036 * osc(92.50) + .021 * osc(123.47, .6))
    pulse = sum(.175 * hit(beat, 48, 6.8) + .067 * hit(beat + .23, 43, 8)
                for beat in (0, 1.79, 4, 5.79, 8, 9.79, 12, 13.79))
    harmonics = .33 + .29 * osc(.1875, .7) + .14 * osc(.3125, 1.6)
    scrape = .018 * harmonics * (osc(192.2) + .52 * osc(306.6, 1.0) + .24 * osc(462.9, .4))
    center = bass + dissonance + pulse
    sides = .020 * tension * osc(184.7, .65) + .012 * osc(248.5, 1.7)
    stereo = np.column_stack((center + scrape + sides, center + scrape - sides))
    stereo = .56 * np.tanh(2.35 * stereo) / np.tanh(2.35)
    assert np.max(np.abs(stereo[0] - stereo[-1])) < .018
    return np.rint(stereo * 32767).astype('<i2')


if __name__ == '__main__':
    output = Path(sys.argv[1])
    with wave.open(str(output), 'wb') as audio:
        audio.setparams((2, 2, RATE, 0, 'NONE', 'not compressed'))
        audio.writeframes(track().tobytes())

