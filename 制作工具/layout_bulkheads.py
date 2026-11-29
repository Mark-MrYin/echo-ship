"""Fit the shared art kit to the deck's existing floor and bulkhead footprints."""

from collections import defaultdict
from dataclasses import dataclass
from math import atan2, degrees


CORNER_TRIM = .903
CORNER_OFFSET = .075
WALL_END_GAP = .008


@dataclass
class Span:
    center: tuple
    axis: int
    start: tuple
    end: tuple
    normals: tuple
    start_trim: float = WALL_END_GAP
    end_trim: float = WALL_END_GAP


def make_span(x, z, width, depth, walkable):
    center = (x, z)
    axis = 0 if width > depth else 1
    half = max(width, depth) / 2 + WALL_END_GAP
    endpoints = []
    for sign in (-1, 1):
        point = list(center)
        point[axis] = round(point[axis] + sign * half, 4)
        endpoints.append(tuple(point))
    normals = ((0, -1), (0, 1)) if axis == 0 else ((-1, 0), (1, 0))
    inside = tuple((dx, dz) for dx, dz in normals if walkable(x + .35 * dx, z + .35 * dz))
    return Span(center, axis, *endpoints, inside or normals)


def into_span(span, at_start):
    step = 1 if at_start else -1
    return (step, 0) if span.axis == 0 else (0, step)


def corner_yaw(dx, dz):
    # The kit extends along Unity's local +X and +Z, which point east and north at yaw zero.
    return {(1, -1): 0, (1, 1): 90, (-1, 1): 180, (-1, -1): 270}[dx, dz]


def can_trim_corner(span, at_start):
    other_trim = span.end_trim if at_start else span.start_trim
    return span.end[span.axis] - span.start[span.axis] - other_trim - CORNER_TRIM >= .34


def layout_bulkheads(rects):
    floors = [(x, z, width / 2, depth / 2) for _, floor, x, z, width, depth in rects if floor]

    def walkable(x, z):
        return any(abs(x - fx) < hw and abs(z - fz) < hd for fx, fz, hw, hd in floors)

    spans = [make_span(x, z, width, depth, walkable)
             for name, _, x, z, width, depth in rects if name == 'Bulkhead panel']
    joints = defaultdict(list)
    for span in spans:
        joints[span.start].append((span, True))
        joints[span.end].append((span, False))

    for (x, z), pair in sorted(joints.items()):
        if len(pair) != 2:
            continue
        (a, a_start), (b, b_start) = pair
        a_dir, b_dir = into_span(a, a_start), into_span(b, b_start)
        if a.axis == b.axis or a.normals != (b_dir,) or b.normals != (a_dir,):
            continue
        if not (can_trim_corner(a, a_start) and can_trim_corner(b, b_start)):
            continue
        for span, at_start in pair:
            if at_start:
                span.start_trim = CORNER_TRIM
            else:
                span.end_trim = CORNER_TRIM
        dx, dz = a_dir[0] + b_dir[0], a_dir[1] + b_dir[1]
        yield 1, x + CORNER_OFFSET * dx, z + CORNER_OFFSET * dz, corner_yaw(dx, dz), 1., 1.

    for span in spans:
        begin = span.start[span.axis] + span.start_trim
        end = span.end[span.axis] - span.end_trim
        center = list(span.center)
        center[span.axis] = (begin + end) / 2
        two_sided = len(span.normals) == 2
        for dx, dz in span.normals:
            # Interior partitions use two half-depth faces inside the same collision footprint.
            offset = .0575 if two_sided else 0
            yield (0, center[0] + offset * dx, center[1] + offset * dz,
                   degrees(atan2(dx, -dz)), (end - begin) / 2, .5 if two_sided else 1.)
