"""Builds the sled model and packs it for AssetProject.

blender --background --factory-startup --python tools/SledModel/sled.py -- [preview.png]

Blender axes: +Y is the front of the sled, +Z is up, the ground is Z = 0.
"""
import math
import random
import sys
import tempfile
import zipfile
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

ROOT = Path(__file__).resolve().parents[2]
ARCHIVE = ROOT / "NorthAdventures/models/NA_Sled.zip"
SIZE = 512
DENSITY = 370  # atlas pixels per drawing unit
# The game's cart texture is 128 pixels wide and unfiltered. Shrinking ours by this factor gives
# hides, stone and metal the same visible pixels as the wood next to them.
PIXEL = 4
# The parts below are drawn at half size. The rider does not grow with the sled, so only the
# gap between the seat and the foot board is drawn to fit a person after scaling.
SCALE = 2
# Wood has its own texture and material slot, which the plugin replaces with Cart_mat.
# The two strips match its plank and side rail areas. Our own wood is for previews and games missing that material.
WOOD = {"dark": (39, 57), "wood": (304, 120)}
# Start and width of each column. Multiples of PIXEL keep the shrunk columns from mixing.
ATLAS = {"bronze": (0, 96), "iron": (96, 152), "rope": (248, 32), "stone": (280, 152),
         "hide": (432, 240), "fur": (672, 184), "wool": (856, 168)}
REGIONS = {**WOOD, **ATLAS}
rng = random.Random(7)


def sheet_width(region):
    return SIZE if region in WOOD else SIZE * 2


def atlas():
    noise = np.random.default_rng(7)
    timber = np.zeros((SIZE, SIZE, 3))
    color = np.zeros((SIZE, SIZE * 2, 3))
    metal = np.zeros((SIZE, SIZE * 2, 4))
    v = np.arange(SIZE)[:, None]

    def smooth(width, cells_v, cells_u):
        """Value noise, stretched along V when there are fewer cells there."""
        grid = noise.random((cells_v + 1, cells_u + 1))
        y = np.linspace(0, cells_v, SIZE, endpoint=False)
        x = np.linspace(0, cells_u, width, endpoint=False)
        yi, xi = y.astype(int), x.astype(int)
        fy, fx = (y - yi)[:, None], (x - xi)[None, :]
        fy, fx = fy * fy * (3 - 2 * fy), fx * fx * (3 - 2 * fx)
        a, b = grid[yi][:, xi], grid[yi][:, xi + 1]
        c, d = grid[yi + 1][:, xi], grid[yi + 1][:, xi + 1]
        return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy

    def paint(name, dark, light, tone, metallic, gloss):
        x, w = REGIONS[name]
        tone = np.clip(tone, 0, 1)[..., None]
        shade = np.array(dark) * (1 - tone) + np.array(light) * tone
        if name in WOOD:
            timber[:, x:x + w] = shade
            return
        color[:, x:x + w] = shade
        metal[:, x:x + w, :3] = metallic
        metal[:, x:x + w, 3] = gloss if np.isscalar(gloss) else np.clip(gloss, 0, 1)

    for name, dark, light in (("wood", (.38, .23, .11), (.82, .60, .36)), ("dark", (.15, .085, .045), (.40, .25, .14))):
        w = REGIONS[name][1]
        grain = .45 * smooth(w, 5, w // 5) + .3 * smooth(w, 12, w // 2) + .25 * smooth(w, 4, 5)
        cracks = smooth(w, 7, w // 3) > .93
        paint(name, dark, light, (grain - .2) * 1.5 - .35 * cracks, 0, .12)
    w = REGIONS["bronze"][1]
    wear = .6 * smooth(w, 40, 8) + .4 * smooth(w, 160, 31)
    scratches = smooth(w, 9, w // 2) > .9
    # Fully metallic bronze turns black under the mod's overcast sky, so it retains some diffuse colour.
    paint("bronze", (.29, .23, .125), (.82, .67, .37), .21 + .74 * wear + .23 * scratches, .62, .64 + .24 * wear)
    w = REGIONS["hide"][1]
    paint("hide", (.21, .13, .08), (.56, .42, .28), .55 * smooth(w, 60, 28) + .45 * smooth(w, 128, 60), 0, .08)
    w = REGIONS["rope"][1]
    twist = .5 + .5 * np.sin((v + np.arange(w)[None, :]) * 2 * math.pi / 8)
    paint("rope", (.085, .062, .038), (.43, .34, .215),
          .1 + .43 * twist + .24 * smooth(w, 120, 16) + .23 * smooth(w, 18, 3), 0, .05)
    w = REGIONS["iron"][1]
    paint("iron", (.036, .036, .04), (.21, .21, .19), smooth(w, 90, 27), .48, .38)
    # Deer hide with short hairs along V over broad patches, in the muted browns of the cart.
    for name, dark, light in (("fur", (.10, .062, .036), (.40, .26, .145)),
                              ("wool", (.20, .155, .11), (.55, .455, .33))):
        w = REGIONS[name][1]
        hair = .42 * smooth(w, 5, 3) + .38 * smooth(w, 26, w // 6) + .2 * smooth(w, 64, w // 4)
        paint(name, dark, light, (hair - .2) * 1.6, 0, .04)
    w = REGIONS["stone"][1]
    mottling = .35 * smooth(w, 18, 5) + .35 * smooth(w, 62, 18) + .3 * smooth(w, 128, 38)
    paint("stone", (.115, .12, .13), (.61, .59, .54), (mottling - .18) * 1.55, 0, .08)
    return [sheet.reshape(SIZE // PIXEL, PIXEL, -1, PIXEL, sheet.shape[2]).mean((1, 3)) for sheet in (timber, color, metal)]


def save_image(path, pixels, data):
    height, width, channels = pixels.shape
    rgba = np.ones((height, width, 4), np.float32)
    rgba[..., :channels] = pixels
    image = bpy.data.images.new(path.stem, width, height, alpha=True)
    image.alpha_mode = "CHANNEL_PACKED"
    image.colorspace_settings.name = "Non-Color" if data else "sRGB"
    image.pixels.foreach_set(rgba.ravel())
    image.filepath_raw = str(path)
    image.file_format = "PNG"
    image.save()
    return image


class Builder:
    def __init__(self, name):
        self.name, self.bm = name, bmesh.new()
        self.uv = self.bm.loops.layers.uv.new("UVMap")

    def map_faces(self, faces, region, to_local, along):
        """Box projection with the grain along one local axis and a random patch per part."""
        x, width = REGIONS[region]
        base_u, base_v = rng.random(), rng.random()
        linear = to_local.to_3x3()
        for face in faces:
            face.material_index = region in WOOD
            normal = linear @ face.normal
            flat = max(range(3), key=lambda i: abs(normal[i]))
            axes = [i for i in range(3) if i != flat]
            v_axis = along if along in axes else axes[1]
            u_axis = axes[0] if axes[1] == v_axis else axes[1]
            coords = [to_local @ loop.vert.co for loop in face.loops]
            us = [c[u_axis] * DENSITY for c in coords]
            vs = [c[v_axis] * DENSITY for c in coords]
            # Parts wider than the column are squeezed, so they never bleed into the next material.
            squeeze = min(1, (width - 4) / max(max(us) - min(us), 1e-6))
            span = (max(us) - min(us)) * squeeze
            start = x + 2 + base_u * (width - 4 - span)
            bottom, top = (32, 395) if region in WOOD else (2, SIZE - 2)
            stretch = min(1, (top - bottom) / max(max(vs) - min(vs), 1e-6))
            tall = (max(vs) - min(vs)) * stretch
            low = bottom + base_v * (top - bottom - tall)
            for loop, u, v in zip(face.loops, us, vs):
                loop[self.uv].uv = ((start + (u - min(us)) * squeeze) / sheet_width(region),
                                    (low + (v - min(vs)) * stretch) / SIZE)

    def box(self, center, size, region, rotation=(0, 0, 0), bevel=.007, along=None):
        turn = Matrix.Translation(center) @ Matrix.Rotation(rotation[2], 4, "Z") @ \
            Matrix.Rotation(rotation[1], 4, "Y") @ Matrix.Rotation(rotation[0], 4, "X")
        part = bmesh.new()
        bmesh.ops.create_cube(part, size=1, matrix=Matrix.Diagonal((*size, 1)))
        if region in WOOD:
            # Cut ends and tapered edges, keeping the bearing faces of thin boards together.
            for v in part.verts:
                for i in range(3):
                    v.co[i] += rng.uniform(-1, 1) * min(.009, size[i] * .08)
        if bevel:
            bmesh.ops.bevel(part, geom=part.edges[:], offset=min(bevel, min(size) * .3), segments=1, affect="EDGES")
        along = max(range(3), key=lambda i: size[i]) if along is None else along
        self.add(part, turn, region, along)

    def add(self, part, matrix, region, along, smooth=False):
        part.normal_update()
        verts = {v: self.bm.verts.new(matrix @ v.co) for v in part.verts}
        faces = [self.bm.faces.new([verts[v] for v in f.verts]) for f in part.faces]
        for face in faces:
            face.smooth = smooth
            face.normal_update()
        self.map_faces(faces, region, matrix.inverted(), along)
        part.free()

    def sweep(self, path, width, low, high, region, x):
        """A rectangular bar following (y, z, heading) points in the plane X = x."""
        rings, lengths = [], [0]
        for i, (y, z, a) in enumerate(path):
            if i:
                lengths.append(lengths[-1] + math.dist(path[i - 1][:2], (y, z)))
            normal = Vector((0, -math.sin(a), math.cos(a)))
            p = Vector((x, y, z))
            half = Vector((width / 2, 0, 0))
            rings.append([self.bm.verts.new(q) for q in
                          (p + normal * low - half, p + normal * low + half, p + normal * high + half, p + normal * high - half)])
        column, col_width = REGIONS[region]
        sides = [width, high - low, width, high - low]
        fold = lambda t: 34 + abs((t * DENSITY * .5) % 720 - 360)
        for i in range(len(rings) - 1):
            for s in range(4):
                a, b = rings[i], rings[i + 1]
                face = self.bm.faces.new((a[s], a[(s + 1) % 4], b[(s + 1) % 4], b[s]))
                face.material_index = region in WOOD
                u0 = column + 4 + s * (col_width - 8) / 5
                u1 = u0 + min(sides[s] * DENSITY, (col_width - 8) / 5)
                v0, v1 = fold(lengths[i]), fold(lengths[i + 1])
                for loop, u, v in zip(face.loops, (u0, u1, u1, u0), (v0, v0, v1, v1)):
                    loop[self.uv].uv = (u / sheet_width(region), v / SIZE)
        for ring in (rings[0][::-1], rings[-1]):
            face = self.bm.faces.new(ring)
            face.material_index = region in WOOD
            for loop, (du, dv) in zip(face.loops, ((0, 0), (8, 0), (8, 8), (0, 8))):
                loop[self.uv].uv = ((column + 6 + du) / sheet_width(region), (44 + dv) / SIZE)

    def lashing(self, center, half, axis, turns=3, thick=.016):
        """Square rope loops around a beam that runs along the given axis."""
        across = [i for i in range(3) if i != axis]
        for t in range(turns):
            shift = (t - (turns - 1) / 2) * thick * 1.05
            for side in (-1, 1):
                # One pair of strands ends inside the other, so no two faces share a plane.
                for (a, b), overlap in ((across, 1.8), (across[::-1], .6)):
                    c, size = list(center), [0, 0, 0]
                    c[axis] += shift
                    c[a] += side * (half[a] + thick * .4)
                    size[axis] = size[a] = thick
                    size[b] = 2 * half[b] + overlap * thick
                    self.box(c, size, "rope", bevel=0)

    def pelt(self, center, half, length, region):
        """A ragged hide over the shelf, with both sides hanging down past its edges."""
        x, y, z = center
        rows, thick = 9, .013
        column, col_width = REGIONS[region]
        across = [side * half * t for side, t in ((-1, 1), (-1, .62), (-1, .2), (1, .2), (1, .62), (1, 1))]
        top, under, spots = [], [], []
        for row in range(rows + 1):
            t = row / rows
            # The hide narrows towards the neck and the tail.
            hang = [rng.uniform(.034, .066) + .024 * math.sin(math.pi * t) for _ in range(2)]
            line, lower, spot = [], [], []
            for i in range(len(across) + 2):
                edge = -1 if i == 0 else 1 if i == len(across) + 1 else 0
                px = edge * half if edge else across[i - 1]
                drop = hang[edge > 0] if edge else 0
                bump = 0 if edge or abs(px) == half else rng.uniform(0, .009)
                py = y + length * (t - .5) + (rng.uniform(-.022, .022) if row in (0, rows) else rng.uniform(-.006, .006))
                line.append(self.bm.verts.new((x + px + math.copysign(thick, px) * (abs(px) == half),
                                               py, z + thick + bump - drop)))
                lower.append(self.bm.verts.new((x + px, py, z - drop)))
                spot.append(((px + edge * drop) * DENSITY, py * DENSITY))
            top.append(line)
            under.append(lower)
            spots.append(spot)
        columns = len(top[0])
        reach = max(abs(u) for spot in spots for u, _ in spot)
        squeeze = min(1, (col_width - 4) / (2 * reach))
        low = 2 + rng.random() * (SIZE - 4 - (length + .06) * DENSITY) - (y - length / 2 - .03) * DENSITY

        def face(corners, smooth):
            made = self.bm.faces.new([grid[r][c] for grid, r, c in corners])
            made.smooth = smooth
            for loop, (_, r, c) in zip(made.loops, corners):
                u, v = spots[r][c]
                loop[self.uv].uv = ((column + col_width / 2 + u * squeeze) / sheet_width(region), (low + v) / SIZE)

        for r in range(rows):
            for c in range(columns - 1):
                quad = ((r, c), (r, c + 1), (r + 1, c + 1), (r + 1, c))
                face([(top, *q) for q in quad], True)
                face([(under, *q) for q in quad[::-1]], True)
            for c in (0, columns - 1):
                face([(top, r, c), (top, r + 1, c), (under, r + 1, c), (under, r, c)], False)
        for r in (0, rows):
            for c in range(columns - 1):
                face([(top, r, c), (top, r, c + 1), (under, r, c + 1), (under, r, c)], False)

    def finish(self, materials):
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces[:])
        bmesh.ops.triangulate(self.bm, faces=self.bm.faces[:])
        mesh = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(mesh)
        self.bm.free()
        # Unity creates one submesh per slot, so skip the material that this part does not use.
        used = sorted({p.material_index for p in mesh.polygons})
        slots = [used.index(p.material_index) for p in mesh.polygons]
        for index in used:
            mesh.materials.append(materials[index])
        mesh.polygons.foreach_set("material_index", slots)
        obj = bpy.data.objects.new(self.name, mesh)
        bpy.context.collection.objects.link(obj)
        print(self.name, len(mesh.polygons), "triangles",
              [round(c, 3) for c in obj.bound_box[0]], [round(c, 3) for c in obj.bound_box[6]])
        return obj


def build_sled():
    b = Builder("NA_SledWood")
    trim = Builder("NA_SledTrim")
    # The tow bar meets the vanilla rope anchors at y .43, z 1.12 in half-size Unity units.
    path = [(-1.48, .035, -.30), (-1.38, .008, -.14), (-1.26, 0, 0), (-.35, 0, 0),
            (.25, 0, 0), (.69, 0, 0), (.81, .013, .22), (.92, .055, .5),
            (1.02, .129, .78), (1.096, .23, 1.06), (1.143, .34, 1.31),
            (1.165, .448, 1.47), (1.17, .505, 1.53)]
    for x in (-.40, .40):
        trim.sweep(path, .076, 0, .055, "bronze", x)
        b.sweep(path[1:-1], .068, .055, .118, "dark", x)
        for y in (-1.18, -.45, .20, .78):
            lean = math.copysign(.10, x)
            b.box((x + lean * .10, y, .207), (.068, .08, .23), "dark", (rng.uniform(-.08, .08), -lean, 0))
            trim.box((x, y, .086), (.078, .052, .073), "bronze", bevel=.004)
    for y in (-1.18, -.45, .20, .78):
        b.box((0, y, .318), (.96, .08, .06), "dark")
    # A few broad planks, cut to different lengths like the cart floor.
    for i, width in enumerate((.21, .19, .215)):
        b.box((-.215 + .216 * i, .51, .372), (width, .71 - .046 * (i % 2), .050), "wood",
              (0, 0, rng.uniform(-.016, .016)))
    for i in range(4):
        b.box((-.349 + .233 * i, -.74 + rng.uniform(-.017, .017), .366 + rng.uniform(-.003, .003)),
              (.225, 1.45, .04), "wood", (0, 0, rng.uniform(-.009, .009)))
    for x in (-.36, .36):
        b.box((x, .12, .452), (.06, .34, .212), "dark", along=2)
    b.box((0, .02, .573), (.89, .185, .038), "wood", (0, .008, -.018))
    b.box((0, .215, .573), (.86, .185, .038), "wood", (0, -.008, .015))
    trim.box((0, .118, .604), (.64, .34, .040), "hide", bevel=.016)
    for sign in (-1, 1):
        for y, tall in ((-1.40, .40), (-.90, .35), (-.13, .52)):
            tall += rng.uniform(-.023, .023)
            b.box((sign * .451, y, .345 + tall / 2), (.054, .061, tall), "dark",
                  (rng.uniform(-.045, .045), sign * .085, 0))
        for y, angle in ((-1.14, .74), (-.52, -.74)):
            b.box((sign * .467, y, .539), (.038, .054, .31), "dark", (angle, 0, 0))
        for z, width in ((.451, .115), (.656, .092)):
            b.box((sign * (.483 + (z - .451) * .09), -.765, z), (.032, 1.40, width), "wood",
                  (rng.uniform(-.023, .023), sign * .09, 0))
    for z in (.455, .655):
        b.box((0, -1.436, z), (.98, .034, .108), "wood", (0, rng.uniform(-.026, .026), 0))
    for z in (.692, .806):
        b.box((0, -.103, z), (.98, .042, .091), "wood", (0, rng.uniform(-.018, .018), 0))
    b.box((0, 1.12, .43), (.93, .064, .06), "dark")
    for x in (-.40, .40):
        trim.lashing((x, 1.12, .43), (.045, .059, .037), 0, 3)
    # Leave space behind the seat for the rider and the front edge of the sleeping shelf.
    modules = [shelf(), *stove()]
    for module in modules:
        bmesh.ops.translate(module.bm, verts=module.bm.verts[:], vec=(0, -.24, 0))
    return b, trim, *modules, workbench()


def workbench():
    b = Builder("NA_SledWorkbench")
    # Mount to the tail rail itself, below the stove and bunk, even when neither is installed.
    rear = -1.452
    for i in range(3):
        b.box((0, rear - .045 - .085 * i, .53), (.94, .081, .043), "wood")
    for x in (-.407, .407):
        b.box((x, rear - .115, .485), (.044, .27, .055), "dark")
        b.box((x, rear - .087, .409), (.037, .235, .035), "dark", (-.63, 0, 0))
        b.box((x, rear - .012, .415), (.064, .037, .19), "iron")
        for y in (.042, .212):
            b.box((x, rear - y, .554), (.019, .019, .008), "iron")
        b.box((x, rear - .245, .529), (.043, .031, .052), "bronze")

    # Vise on the right, with a bronze screw and sliding handle.
    x = .396
    b.box((x, rear - .238, .568), (.091, .027, .057), "dark")
    b.box((x, rear - .279, .551), (.093, .025, .089), "dark")
    b.box((x, rear - .301, .535), (.029, .033, .031), "bronze")
    b.box((x, rear - .313, .535), (.013, .014, .134), "bronze", (0, -.47, 0))
    # Leave the centre clear between the mallet and the offcuts.
    b.box((-.298, rear - .134, .576), (.19, .018, .019), "wood", (0, 0, -.6))
    b.box((-.354, rear - .097, .58), (.058, .109, .055), "dark", (0, 0, -.6))
    b.box((-.354, rear - .097, .58), (.061, .030, .057), "iron", (0, 0, -.6))
    for i in range(2):
        b.box((.34, rear - .061 - .035 * i, .562), (.156, .026, .021), "dark", (0, 0, -.08 + i * .15))
    return b


def shelf():
    b = Builder("NA_SledBunk")
    for x in (.035, .42):
        b.box((x, -.65, .799), (.045, 1.14, .064), "dark")
    for i in range(8):
        b.box((.222 + rng.uniform(-.006, .006), -1.148 + .14 * i, .844 + rng.uniform(-.003, .003)),
              (.508, .132, .038), "wood", (0, 0, rng.uniform(-.016, .016)))
    for y in (-1.162, -.656, -.14):
        for x in (.035, .44):
            b.box((x, y, .732), (.05, .06, .153), "dark")
    b.box((.222, -1.196, .905), (.5, .03, .105), "wood", (0, rng.uniform(-.02, .02), 0))
    # Two overlapping deer hides, and a third one rolled up and tied as a pillow.
    b.pelt((.222, -.84, .866), .256, .64, "fur")
    b.pelt((.222, -.43, .879), .261, .52, "wool")
    roll = Matrix.Translation((.216, -1.098, .926)) @ Matrix.Diagonal((1, 1.12, .86, 1)) @ \
        Matrix.Rotation(.04, 4, "Z") @ Matrix.Rotation(math.pi / 2, 4, "Y")
    for shift, radius, depth, region in ((0, .056, .40, "wool"), (0, .041, .424, "fur"),
                                         (-.11, .0605, .017, "rope"), (.118, .0605, .017, "rope")):
        part = bmesh.new()
        bmesh.ops.create_cone(part, cap_ends=True, segments=10, radius1=radius, radius2=radius, depth=depth)
        b.add(part, roll @ Matrix.Translation((0, 0, shift)), region, 2)
    return b


def stove():
    b, fire = Builder("NA_SledStove"), Builder("NA_SledEmbers")
    x, y = -.255, -.963
    for offset in (-.136, .136):
        b.box((x + offset, y, .736), (.055, .425, .084), "dark")
    b.box((x, y, .788), (.408, .406, .033), "iron")
    # Recess both mouths into the masonry. The lower firebox is open, with a grate above it.
    b.box((x, y + .048, .966), (.302, .182, .315), "iron")
    for row in range(4):
        z = .846 + row * .08
        split = (.099, .207, .131, .19)[row]
        for side in (-1, 1):
            for start, end in ((0, split), (split, .33)):
                b.box((x + side * .14, y - .165 + (start + end) / 2, z), (.062, end - start, .079),
                      "stone", (rng.uniform(-.022, .022), 0, rng.uniform(-.024, .024)), bevel=.009)
        b.box((x, y + .137, z), (.221, .059, .079), "stone")
    for z in (.823, .969, 1.112):
        b.box((x, y - .108, z), (.229, .135, .032), "stone")
    b.box((x, y, 1.146), (.367, .362, .044), "stone", bevel=.013)
    for z in (.85, .995):
        b.box((x, y - .169, z), (.237, .03, .014), "bronze")
    for i in range(-3, 4):
        b.box((x + .03 * i, y - .117, .995), (.009, .156, .01), "iron")
    fire.box((x, y - .051, .897), (.216, .01, .109), "bronze")
    for i in range(3):
        fire.box((x, y - .105 - .02 * i, .857), (.15, .02, .014), "bronze", (0, 0, .13 * i))
    for z, radius, depth, region in ((1.302, .054, .30, "iron"), (1.182, .073, .03, "bronze"),
                                      (1.443, .063, .023, "bronze"), (1.5, .091, .019, "iron")):
        part = bmesh.new()
        bmesh.ops.create_cone(part, cap_ends=True, segments=12, radius1=radius, radius2=radius, depth=depth)
        b.add(part, Matrix.Translation((x, y + .048, z)), region, 2)
    for side in (-1, 1):
        b.box((x + side * .046, y + .048, 1.475), (.014, .02, .065), "iron")
    kettle = Builder("NA_SledPot")
    mead = Builder("NA_SledMead")
    for pot, side, finish in ((kettle, -1, "iron"), (mead, 1, "bronze")):
        cx, cy = x + side * .09, y - .083
        for z, lower, upper, depth, metal in ((1.195, .052, .079, .06, finish),
                                              (1.239, .079, .069, .03, finish),
                                              (1.255, .074, .074, .009, "bronze"),
                                              (1.26, .062, .062, .003, "iron")):
            drum(pot, cx, cy, z, lower, upper, depth, metal)
        for end in (-1, 1):
            pot.box((cx, cy + end * .083, 1.233), (.056, .031, .012), "iron")
    drum(mead, cx, cy, 1.268, .069, .026, .016, "bronze")
    drum(mead, cx, cy, 1.285, .012, .018, .021, "dark")
    x, y = -.268, -.483
    for i in range(3):
        mead.box((x + rng.uniform(-.005, .005), y - .141 + .141 * i, .774 + rng.uniform(-.003, .003)), (.41, .134, .05),
                 "wood", (0, 0, rng.uniform(-.014, .014)))
    for side in (-1, 1):
        mead.box((x + side * .167, y, .724), (.044, .467, .066), "dark")
    barrel(mead, x, y, .799, .36)
    mead.box((x - .167, y, .902), (.095, .036, .038), "bronze")
    mead.box((x - .196, y, .922), (.023, .024, .112), "bronze")
    mead.box((x - .196, y, .976), (.024, .084, .023), "dark")
    return b, fire, kettle, mead


def barrel(builder, x, y, bottom, height):
    """Separate rough staves, so the barrel is made of planks like the rest of the sled."""
    staves = 12
    slope = math.tan(math.pi / staves)
    bulge = lambda t: .131 + .024 * math.sin(math.pi * t)
    for i in range(staves):
        turn = Matrix.Translation((x, y, bottom)) @ Matrix.Rotation(2 * math.pi * i / staves, 4, "Z")
        part, rings = bmesh.new(), []
        proud, gap, tall = rng.uniform(-.003, .003), rng.uniform(.001, .003), height + rng.uniform(-.009, .006)
        for t in (0, .28, .72, 1):
            outer = bulge(t) + proud
            rings.append([part.verts.new((side * (r * slope - gap), r, tall * t))
                          for side, r in ((-1, outer - .022), (1, outer - .022), (1, outer), (-1, outer))])
        for a, b in zip(rings, rings[1:]):
            for k in range(4):
                part.faces.new((a[k], a[(k + 1) % 4], b[(k + 1) % 4], b[k]))
        part.faces.new(rings[0][::-1])
        part.faces.new(rings[-1])
        builder.add(part, turn, "wood", 2)
        for t in (.07, .3, .7, .92):
            r = bulge(t) + .006
            builder.box(turn @ Vector((0, r - .004, height * t)), (2 * r * slope, .009, .021), "iron",
                        (0, 0, 2 * math.pi * i / staves), bevel=0)
    # The lid sits below the ends of the staves, with a batten across its boards.
    drum(builder, x, y, bottom + height - .034, .128, .128, .02, "dark")
    builder.box((x, y, bottom + height - .017), (.19, .038, .016), "wood", (0, 0, .5))


def drum(builder, x, y, z, lower, upper, height, region):
    part = bmesh.new()
    bmesh.ops.create_cone(part, cap_ends=True, segments=14, radius1=lower, radius2=upper, depth=height)
    builder.add(part, Matrix.Translation((x, y, z)), region, 2)


def main():
    extra = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    bpy.ops.wm.read_factory_settings(use_empty=True)
    with tempfile.TemporaryDirectory() as folder:
        folder = Path(folder)
        timber, color, metal = atlas()
        wood = save_image(folder / "wood.png", timber, False)
        albedo = save_image(folder / "albedo.png", color, False)
        gloss = save_image(folder / "metallic.png", metal, True)
        # NorthAssets.cs and the plugin recognise the wood by its material name.
        materials = [bpy.data.materials.new(name) for name in ("NA_Sled", "NA_SledWood")]
        for material in materials:
            material.use_nodes = True
        objects = [b.finish(materials) for b in build_sled()]
        # Unity turns a model with Blender's axes to face -Z, but the game expects +Z.
        half_turn = Matrix.Rotation(math.pi, 4, "Z")
        for obj in objects:
            obj.data.transform(half_turn @ Matrix.Scale(SCALE, 4))
        bpy.ops.object.select_all(action="SELECT")
        bpy.ops.export_scene.fbx(filepath=str(folder / "sled.fbx"), use_selection=True, object_types={"MESH"},
                                 apply_scale_options="FBX_SCALE_ALL",
                                 bake_space_transform=True, mesh_smooth_type="FACE", path_mode="STRIP")
        for obj in objects:
            obj.data.transform(half_turn)
        with zipfile.ZipFile(ARCHIVE, "w", zipfile.ZIP_DEFLATED) as archive:
            for name in ("sled.fbx", "wood.png", "albedo.png", "metallic.png"):
                # Unity reimports by file time, and AssetProject restores the time stored here.
                archive.write(folder / name, name)
        if extra:
            preview(Path(extra[0]).resolve(), materials, wood, albedo, gloss)


def preview(target, materials, wood, albedo, gloss):
    def texture(material, image):
        node = material.node_tree.nodes.new("ShaderNodeTexImage")
        node.image, node.interpolation = image, "Closest"
        return node

    for material, image in zip(materials, (albedo, wood)):
        shader = next(n for n in material.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        material.node_tree.links.new(texture(material, image).outputs["Color"], shader.inputs["Base Color"])
        shader.inputs["Roughness"].default_value = .88
    links, metal = materials[0].node_tree.links, texture(materials[0], gloss)
    shader = next(n for n in materials[0].node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    links.new(metal.outputs["Color"], shader.inputs["Metallic"])
    invert = materials[0].node_tree.nodes.new("ShaderNodeInvert")
    links.new(metal.outputs["Alpha"], invert.inputs["Color"])
    links.new(invert.outputs["Color"], shader.inputs["Roughness"])
    scene = bpy.context.scene
    world = bpy.data.worlds.new("World")
    world.use_nodes = True
    next(n for n in world.node_tree.nodes if n.type == "BACKGROUND").inputs[0].default_value = (.55, .65, .8, 1)
    scene.world = world
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy, sun.rotation_euler = 3, (math.radians(50), 0, math.radians(35))
    scene.collection.objects.link(sun)
    bpy.ops.mesh.primitive_plane_add(size=30)
    camera = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
    scene.collection.objects.link(camera)
    scene.camera = camera
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 24
    scene.render.resolution_x, scene.render.resolution_y = 1000, 700
    scene.view_settings.view_transform = "Standard"
    views = {"front": (5.7, 6.8, 4.3), "side": (8.0, 0, 1.8), "back": (-5.1, -8.9, 5.4)}
    for name, eye in views.items():
        camera.location = eye
        focus = Vector((0, -.62, 1.14)) if name == "back" else Vector((0, 0, 1.24))
        camera.rotation_euler = (focus - Vector(eye)).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = str(target.with_name(f"{target.stem}-{name}.png"))
        bpy.ops.render.render(write_still=True)


main()
