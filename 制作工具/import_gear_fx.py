"""Pack Calinou's CC0 lightning frames and trim faxcorp's CC0 shield hit."""
from pathlib import Path
import struct
import sys
import wave

from PIL import Image


def endpoint_y(frame, x):
    band = frame.crop((x, 0, x + 4, frame.height)).convert('L')
    rows = [sum(pixel * pixel for pixel in band.crop((0, i, 4, i + 1)).getdata())
            for i in range(band.height)]
    return sum(y * weight for y, weight in enumerate(rows)) / sum(rows)


def pack_lightning(source, target):
    width, height = 256, 128
    atlas = Image.new('RGB', (4 * width, 4 * height))
    for i in range(11):
        frame = Image.open(source / f'{i}.png').convert('RGB').resize((width, height), Image.Resampling.LANCZOS)
        left = endpoint_y(frame, 0)
        right = endpoint_y(frame, width - 4)
        slope = (right - left) / (width - 1)
        # Center both bolt endpoints on the muzzle-to-target axis.
        aligned = frame.transform(frame.size, Image.Transform.AFFINE,
                                  (1, 0, 0, slope, 1, left - height / 2), Image.Resampling.BICUBIC)
        atlas.paste(aligned, (i % 4 * width, i // 4 * height))
    atlas.save(target)


def trim_zap(source, target):
    with wave.open(str(source), 'rb') as clip:
        if clip.getnchannels() != 1 or clip.getsampwidth() != 2:
            raise ValueError('Expected the original mono 16-bit shield hit.')
        rate = clip.getframerate()
        count = round(.31 * rate)
        samples = struct.unpack(f'<{count}h', clip.readframes(count))

    attack, release = .003 * rate, .073 * rate
    gain = 25500 / max(map(abs, samples))
    faded = [round(value * gain * min(1, i / attack, (count - 1 - i) / release))
             for i, value in enumerate(samples)]
    with wave.open(str(target), 'wb') as clip:
        clip.setparams((1, 2, rate, count, 'NONE', 'not compressed'))
        clip.writeframes(struct.pack(f'<{count}h', *faded))


if __name__ == '__main__':
    frames, zap = map(Path, sys.argv[1:])
    assets = Path(__file__).resolve().parents[1] / 'Assets'
    pack_lightning(frames, assets / 'Art' / 'StunArc.png')
    trim_zap(zap, assets / 'Resources' / 'EchoSounds' / 'StunZap.wav')
