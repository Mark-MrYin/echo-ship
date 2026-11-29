"""Build planar bulkhead panels in the kit's Unity local coordinates."""

import math
from collections import defaultdict

import numpy as np


# Linear RGB, metallic, roughness and emission for the existing kit material format.
FINISHES = {
    'WallFrame': ((.245, .267, .295), .28, .72, 0),
    'WallPaint': ((.49, .51, .53), .10, .77, 0),
    'WallTrim': ((.35, .375, .40), .24, .73, 0),
    'WallSkirt': ((.17, .185, .198), .28, .78, 0),
    'WallGasket': ((.055, .061, .070), .06, .86, 0),
    'WallFastener': ((.20, .218, .238), .44, .68, 0),
    'WallMarker': ((.64, .30, .055), .14, .68, .14),
}

WALL_PARTS = ('BulkheadPanel', 'BulkheadInsideCorner', 'MaintenanceHatchFace')


def outline(x0, x1, y0, y1, clip):
    return [(x0 + clip, y0), (x1 - clip, y0), (x1, y0 + clip),
            (x1, y1 - clip), (x1 - clip, y1), (x0 + clip, y1),
            (x0, y1 - clip), (x0, y0 + clip)]


class WallMesh:
    def __init__(self):
        self.faces = defaultdict(list)
        self.return_wall = False

    def face(self, finish, points):
        points = np.asarray(points, dtype=np.float64)
        if self.return_wall:
            # Swap X and Z and reverse winding to keep outward-facing triangles.
            points = points[::-1, (2, 1, 0)]
        normal = np.cross(points[1] - points[0], points[2] - points[0])
        normal /= np.linalg.norm(normal)
        uv_axes = [i for i in range(3) if i != np.argmax(np.abs(normal))]
        corners = [(p, normal, p[uv_axes]) for p in points]
        for i in range(1, len(corners) - 1):
            self.faces[finish].extend((corners[0], corners[i], corners[i + 1]))

    def extrusion(self, finish, back, front, z_back, z_front, bevel=0):
        shoulder = [(x, y, z_front - bevel) for x, y in back]
        rear = [(x, y, z_back) for x, y in back]
        cap = [(x, y, z_front) for x, y in front]
        self.face(finish, rear[::-1])
        for i, j in zip(range(len(back)), (*range(1, len(back)), 0)):
            self.face(finish, [rear[i], rear[j], shoulder[j], shoulder[i]])
            if bevel:
                self.face(finish, [shoulder[i], shoulder[j], cap[j], cap[i]])
        self.face(finish, cap)

    def plate(self, finish, x0, x1, y0, y1, z_back, z_front, clip=.012, bevel=.004):
        shape = outline(x0, x1, y0, y1, clip)
        cap = outline(x0 + bevel, x1 - bevel, y0 + bevel, y1 - bevel,
                      clip - bevel / 2)
        self.extrusion(finish, shape, cap, z_back, z_front, bevel)

    def fastener(self, x, y, depth, radius):
        angles = [i * math.tau / 8 for i in range(8)]

        def ring(r):
            return [(x + math.cos(a) * r, y + math.sin(a) * r) for a in angles]

        self.extrusion('WallFastener', ring(radius), ring(radius * .76),
                       depth - .002, depth + .004, .002)


def wall_face(mesh, left, right, depth=0, corner_wing=False):
    def plate(finish, x0, x1, y0, y1, z0, z1, clip=.012, bevel=.004):
        mesh.plate(finish, x0, x1, y0, y1, z0 + depth, z1 + depth, clip, bevel)

    post_width = .075 if corner_wing else .105
    panel_left = left + (.105 if corner_wing else .145)
    panel_right = right - (.111 if corner_wing else .145)
    plate('WallPaint', panel_left - .030, panel_right + .030, .315, 2.695, .055, .076, .089, .010)
    plate('WallGasket', panel_left - .008, panel_right + .008, .401, 2.606, .074, .079, .076, .002)
    plate('WallPaint', panel_left, panel_right, .410, 2.597, .077, .087, .073, .005)
    for x in (panel_left + .044, panel_right - .044):
        for y in (.507, 2.503):
            mesh.fastener(x, y, .087 + depth, .012 if corner_wing else .014)

    plate('WallTrim', left + .013, right - .013, 2.675, 2.982, .055, .111, .040, .010)
    plate('WallSkirt', left + .012, right - .012, .025, .327, .055, .109, .037, .009)
    for x in (left + .007, right - post_width - .007):
        plate('WallFrame', x, x + post_width, .305, 2.717, .049, .109, .022, .008)
        for y in (.035, 2.692):
            plate('WallTrim', x - .002, x + post_width + .002, y, y + .272, .064, .115, .022, .008)

    center = (left + right) / 2
    plate('WallGasket', center - .089, center + .089, .121, .225, .107, .114, .017, .003)
    plate('WallMarker', center - .071, center + .071, .140, .207, .112, .115, .012, .002)
    for x in (panel_left + .052, panel_right - .052):
        if abs(x - center) < .17:
            continue
        slot_half = .045 if corner_wing else .085
        for y in (.098, .157, .216):
            plate('WallGasket', x - slot_half, x + slot_half, y, y + .032,
                  .107, .112, .009, .002)


def make_bulkhead_part(name):
    mesh = WallMesh()
    if name == 'BulkheadPanel':
        mesh.plate('WallFrame', -1., 1., 0, 3., -.115, .062, .020)
        wall_face(mesh, -1., 1.)
    elif name == 'BulkheadInsideCorner':
        # Match the original wing span and mating plane used by BuildRestKitWalls.
        wing = .840
        plane = .012
        mesh.plate('WallFrame', -.196, wing, 0, 3., -.196, plane - .019, .014)
        mesh.return_wall = True
        mesh.plate('WallFrame', plane - .019, wing, 0, 3., -.196, plane - .019, .014)
        wall_face(mesh, .045, wing, -.075, corner_wing=True)
        mesh.return_wall = False
        wall_face(mesh, .045, wing, -.075, corner_wing=True)
        mesh.plate('WallTrim', -.010, .051, .025, 2.982, -.013, .039, .015, .008)
    elif name == 'MaintenanceHatchFace':
        mesh.plate('WallFrame', -.575, .575, .9625, 1.7775, .104, .125, .055, .009)
        mesh.plate('WallGasket', -.527, .527, .999, 1.741, .123, .128, .060, .002)
        mesh.plate('WallPaint', -.515, .515, 1.010, 1.730, .126, .136, .057, .006)
        for y in (1.145, 1.555):
            mesh.plate('WallFrame', .445, .532, y, y + .102, .124, .142, .012, .004)
        mesh.plate('WallFastener', -.445, -.221, 1.276, 1.394, .134, .142, .019, .004)
        mesh.plate('WallGasket', -.420, -.245, 1.299, 1.371, .140, .144, .012, .002)
        mesh.plate('WallMarker', -.363, -.269, 1.324, 1.348, .142, .146, .007, .002)
    else:
        raise ValueError(f'Unknown bulkhead part: {name}')
    return mesh.faces
