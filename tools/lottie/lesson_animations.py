#!/usr/bin/env python3
"""Lottie animations for learning material: the states of water.

Quizzes and lessons can name a Lottie file as a picture (`"image": {"src": "water/solid.json", ...}`, see
docs/lesson-format.md#animations). This script draws such animations in code, with the helpers of
make_animations.py, so they are ours to use and easy to change. They use only what the app's light Lottie player
draws (shape layers, paths, ellipses, rectangles, fills, strokes, transforms), no text and no expressions; the upload
would remove text and expressions anyway.

    python3 tools/lottie/lesson_animations.py                # the three particle models of the example lesson
    python3 tools/lottie/lesson_animations.py --all OUT_DIR  # every animation below, e.g. for a lesson on water

- particles-solid, particles-liquid, particles-gas: the particle model of ice, water and water vapour.
- melting: an ice cube in the sun melts into a puddle.
- evaporating: a puddle in the sun gets smaller; water particles rise into the air.
- boiling: water at 100 degrees bubbles in a pot and steams.
- condensing: vapour from hot water rises to the cling film over the cup and forms drops on its underside.
- spoon: a few drops of water in a spoon over a tealight disappear into the air.
- freezing: water in a tray turns into ice in the cold.
"""
import argparse
import math
import random
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from make_animations import (LINEAR, SMOOTH, anim, animation, ellipse, fill, group, layer, path,  # noqa: E402
                             polygon, rect, rgb, stroke)

import json  # noqa: E402

EXAMPLE = Path(__file__).resolve().parents[2] / "lessons" / "science" / "water-particles"

W, H = 480, 360
PARTICLE = rgb("#a9cbe8")
PARTICLE_LINE = rgb("#3f6382")
WATER = rgb("#4fa3dc")
WATER_DARK = rgb("#2f7fb8")
VAPOUR = rgb("#7fb8e0")
ICE = rgb("#dff1fb")
ICE_LINE = rgb("#7fb3d5")
SUN = rgb("#ffc93c")
SUN_RAY = rgb("#ffb020")


def write(folder, name, data):
    folder.mkdir(parents=True, exist_ok=True)
    (folder / f"{name}.json").write_text(json.dumps(data, separators=(",", ":")), encoding="utf-8")


def looped(keys, op):
    """Keyframes that end where they start, so the loop has no jump."""
    return keys + [(op, keys[0][1])]


# --- Particle models: a grey card with a light circle, like a look through a magnifying glass ---

CX, CY, DISK = W / 2, H / 2, 165
R = 17


def card():
    return layer(0, "card", [
        group([ellipse(DISK * 2, DISK * 2), fill(rgb("#f3f7fa")), stroke(rgb("#b9c6cf"), 3)], p=(CX, CY)),
        group([rect(W, H, (W / 2, H / 2), 18), fill(rgb("#d5dde3"))]),
    ], 1)


def particle(name, keys, op):
    # LINEAR keeps a moving particle at an even speed; the jitter of a solid uses the same
    return layer(0, name, [group([ellipse(R * 2, R * 2), fill(PARTICLE), stroke(PARTICLE_LINE, 2)])], op,
                 p=anim([(t, [x, y, 0]) for t, (x, y) in keys], LINEAR))


def particles_solid():
    random.seed(1)
    op, cols, rows, step = 60, 6, 5, 2 * R + 2
    layers = []
    for row in range(rows):
        for col in range(cols):
            x = CX + (col - (cols - 1) / 2) * step
            y = CY + (row - (rows - 1) / 2) * step
            keys = [(t, (x + random.uniform(-2.2, 2.2), y + random.uniform(-2.2, 2.2))) for t in range(0, op, 5)]
            layers.append(particle(f"p{row}{col}", looped(keys, op), op))
    return animation("particles-solid", W, H, op, [dict(l, op=op) for l in layers] + [dict(card(), op=op)])


def inside(x, y, radius):
    return math.hypot(x - CX, y - CY) <= radius


def particles_liquid():
    random.seed(2)
    op, step = 120, 2 * R + 9
    points = []
    for row in range(-5, 6):
        for col in range(-6, 7):
            x = CX + col * step + (step / 2 if row % 2 else 0)
            y = CY + 20 + row * step * 0.87
            if inside(x, y, DISK - R - 14) and y > CY - 70:
                points.append((x, y))
    layers = []
    for i, (x, y) in enumerate(points):
        # Each particle slides around its place and passes its neighbours: close together, but moving
        radius, phase = random.uniform(4, 8), random.uniform(0, 2 * math.pi)
        direction = random.choice((1, -1))
        keys = []
        for t in range(0, op, 10):
            a = phase + direction * 2 * math.pi * t / op
            keys.append((t, (x + radius * math.cos(a), y + radius * math.sin(a) * 0.8)))
        layers.append(particle(f"p{i}", looped(keys, op), op))
    return animation("particles-liquid", W, H, op, layers + [dict(card(), op=op)])


def particles_gas():
    random.seed(3)
    op, count = 150, 13
    layers = []
    for i in range(count):
        # A closed zigzag through the whole circle at an even speed: far apart and fast
        stops = []
        while len(stops) < 5:
            x, y = random.uniform(CX - DISK, CX + DISK), random.uniform(CY - DISK, CY + DISK)
            if inside(x, y, DISK - R - 8):
                stops.append((x, y))
        stops.append(stops[0])
        lengths = [math.dist(a, b) for a, b in zip(stops, stops[1:])]
        total, t, keys = sum(lengths), 0.0, [(0, stops[0])]
        for length, point in zip(lengths, stops[1:]):
            t += op * length / total
            keys.append((round(t), point))
        keys[-1] = (op, stops[0])
        layers.append(particle(f"p{i}", keys, op))
    return animation("particles-gas", W, H, op, layers + [dict(card(), op=op)])


# --- Scenes ---


def sun(x, y, op):
    rays = [group([rect(10, 26, (0, -62), 5), fill(SUN_RAY)], r=k * 45) for k in range(8)]
    return layer(0, "sun", [
        group([ellipse(84, 84), fill(SUN)]),
        group(rays, r=anim([(0, 0), (op, 45)], LINEAR)),
    ], op, p=(x, y))


def fade_cycle(op, start_out, length=12):
    """Opacity of a scene that plays, fades out at the end and fades in again at the start of the next round."""
    return anim([(0, 0), (length, 100), (start_out, 100), (op, 0)])


def drop_path(size):
    """A water drop pointing up, `size` high, its round bottom at 0."""
    w = size * 0.62
    return path([[0, -size], [w / 2, -size * 0.3], [0, 0], [-w / 2, -size * 0.3]],
                [[0, 0], [0, -size * 0.25], [w * 0.3, 0], [0, size * 0.18]],
                [[0, 0], [0, size * 0.18], [-w * 0.3, 0], [0, -size * 0.25]], True)


def rising_dots(name, op, count, x_range, y_start, y_end, period, seed, size=13, opacity=90, color=VAPOUR):
    """Small particles that rise again and again, each on its own schedule, and fade on the way up."""
    random.seed(seed)
    layers = []
    for i in range(count):
        offset = random.uniform(0, period)
        x0 = random.uniform(*x_range)
        sway = random.uniform(-25, 25)
        positions, opacities = [], []
        start = offset - period
        while start < op:
            positions += [(start, [x0, y_start, 0]), (start + period, [x0 + sway, y_end, 0])]
            opacities += [(start, 0), (start + period * 0.15, opacity), (start + period * 0.7, opacity * 0.6), (start + period, 0)]
            start += period
        layers.append(layer(0, f"{name}{i}", [group([ellipse(size, size), fill(color)])], op,
                            p=clipped(positions, op), o=clipped(opacities, op)))
    return layers


def clipped(keys, op):
    """Keyframes cut to 0..op, with the values at both ends worked out, so the loop is seamless."""
    def value_at(t):
        for (t0, v0), (t1, v1) in zip(keys, keys[1:]):
            if t0 <= t <= t1 and t1 > t0:
                f = (t - t0) / (t1 - t0)
                if isinstance(v0, list):
                    return [a + (b - a) * f for a, b in zip(v0, v1)]
                return v0 + (v1 - v0) * f
        return keys[-1][1] if t > keys[-1][0] else keys[0][1]

    inner = [(round(t, 2), v) for t, v in keys if 0 < t < op]
    result = [(0, value_at(0))] + inner + [(op, value_at(op))]
    return anim(result, LINEAR)


def melting():
    op, melt = 240, 170
    ground = layer(0, "table", [group([rect(W, 70, (W / 2, H - 35)), fill(rgb("#c8a27a"))]),
                                group([rect(W, 6, (W / 2, H - 70)), fill(rgb("#a47c55"))])], op)
    puddle = layer(0, "puddle", [group([ellipse(1, 1), fill(WATER, 85)],
                                       s=anim([(0, [100, 100]), (melt, [100, 100])]))], op, p=(240, 292))
    puddle["shapes"][0]["it"][0]["s"] = anim([(0, [110, 10]), (20, [130, 14]), (melt, [320, 34])])
    cube = layer(0, "ice", [
        group([rect(30, 12, (-26, -92), 6), fill(rgb("#ffffff"), 90)]),
        group([rect(124, 124, (0, -62), 16), fill(ICE), stroke(ICE_LINE, 4)]),
    ], op, p=(240, 292), s=anim([(0, [100, 100, 100]), (melt, [55, 8, 100])]),
        o=anim([(0, 100), (melt - 10, 100), (melt, 0)]))
    drips = []
    random.seed(4)
    for i, x in enumerate((178, 300, 186, 296, 240)):
        t0 = 20 + i * 28
        drips.append(layer(0, f"drip{i}", [group([drop_path(16), fill(WATER)])], op,
                           p=anim([(t0, [x, 200 + i * 8, 0]), (t0 + 18, [x, 290, 0])], SMOOTH),
                           o=anim([(0, 0), (t0, 0), (t0 + 1, 100), (t0 + 18, 100), (t0 + 19, 0)], LINEAR)))
    scene = drips + [cube, puddle]
    for l in scene:
        l["ks"]["o"] = l["ks"]["o"] if l["nm"].startswith("drip") or l["nm"] == "ice" else fade_cycle(op, 215)
    cube["ks"]["o"] = anim([(0, 0), (12, 100), (melt - 10, 100), (melt, 0)])
    return animation("melting", W, H, op, [sun(400, 70, op)] + scene + [ground])


def evaporating():
    op = 240
    ground = layer(0, "schoolyard", [group([rect(W, 110, (W / 2, H - 55)), fill(rgb("#a7a9ac"))])], op)
    puddle = layer(0, "puddle", [group([ellipse(1, 1), fill(WATER, 85)])], op, p=(250, 300), o=fade_cycle(op, 225, 15))
    puddle["shapes"][0]["it"][0]["s"] = anim([(0, [300, 50]), (200, [40, 8]), (op, [40, 8])])
    dots = rising_dots("vapour", op, 16, (150, 350), 292, 110, 80, seed=5)
    return animation("evaporating", W, H, op, [sun(80, 70, op)] + dots + [puddle, ground])


def boiling():
    op = 90
    random.seed(6)
    pot_x, water_top, bottom = 240, 200, 300
    bubbles = []
    for i in range(14):
        x = random.uniform(pot_x - 85, pot_x + 85)
        period = random.uniform(30, 45)
        offset = random.uniform(0, period)
        size = random.uniform(10, 20)
        positions, scales = [], []
        start = offset - period
        while start < op:
            positions += [(start, [x, bottom - 8, 0]), (start + period, [x + random.uniform(-8, 8), water_top + 4, 0])]
            scales += [(start, [40, 40, 100]), (start + period, [100, 100, 100])]
            start += period
        bubbles.append(layer(0, f"bubble{i}", [group([ellipse(size, size), fill(rgb("#ffffff"), 35), stroke(rgb("#ffffff"), 2.5)])],
                             op, p=clipped(positions, op), s=clipped(scales, op)))
    random.seed(7)
    steam = []
    for i in range(6):
        x = pot_x + random.uniform(-70, 70)
        offset = random.uniform(0, op)
        positions, opacities, scales = [], [], []
        start = offset - op
        while start < op:
            positions += [(start, [x, 175, 0]), (start + op, [x + random.uniform(-30, 30), 40, 0])]
            opacities += [(start, 0), (start + op * 0.2, 80), (start + op, 0)]
            scales += [(start, [60, 60, 100]), (start + op, [160, 160, 100])]
            start += op
        steam.append(layer(0, f"steam{i}", [group([ellipse(46, 34), fill(rgb("#ffffff"))])], op,
                           p=clipped(positions, op), o=clipped(opacities, op), s=clipped(scales, op)))
    pot = layer(0, "pot", [
        group([rect(20, 12, (-122, 0), 5), fill(rgb("#5d6d7e"))], p=(pot_x, 190)),
        group([rect(20, 12, (122, 0), 5), fill(rgb("#5d6d7e"))], p=(pot_x, 190)),
        group([rect(220, 120, (0, 0), 10), stroke(rgb("#5d6d7e"), 8)], p=(pot_x, 245)),
    ], op)
    water = layer(0, "water", [group([rect(212, 100, (0, 0), 6), fill(WATER)], p=(pot_x, 252))], op)
    stove = layer(0, "stove", [
        group([rect(W, 50, (W / 2, H - 25)), fill(rgb("#37474f"))]),
        group([rect(240, 10, (pot_x, H - 50), 5), fill(rgb("#e74c3c"))]),
    ], op)
    background = layer(0, "wall", [group([rect(W, H, (W / 2, H / 2)), fill(rgb("#cfd8dc"))])], op)
    return animation("boiling", W, H, op, steam + [pot] + bubbles + [water, stove, background])


def condensing():
    op, grow = 300, 220
    cup_x, film_y = 240, 110
    random.seed(8)
    dots = rising_dots("vapour", op, 14, (cup_x - 70, cup_x + 70), 200, film_y + 16, 60, seed=9)
    drops = []
    for i, x in enumerate((-80, -54, -27, 0, 27, 54, 80)):
        t0 = 30 + (i * 37) % 110
        size = random.uniform(18, 24)
        y = film_y + 2 + 10 * (1 - (x / 120) ** 2)
        # A hanging drop: its tip at the film, growing from there
        drop = group([drop_path(size), fill(WATER), stroke(WATER_DARK, 1.5)], a=(0, -size),
                     s=anim([(0, [0, 0]), (t0, [0, 0]), (grow, [100, 100]), (op, [100, 100])]))
        drops.append(layer(0, f"drop{i}", [drop], op, p=(cup_x + x, y), o=fade_cycle(op, 280, 10)))
    film = layer(0, "film", [
        group([path([[-118, 26], [-120, 0], [0, 10], [120, 0], [118, 26]], [[0, 0], [0, 0], [-60, 0], [0, 0], [0, 0]],
                    [[0, 0], [0, 0], [60, 0], [0, 0], [0, 0]]), stroke(rgb("#8fa3b3"), 4)]),
    ], op, p=(cup_x, film_y))
    # The rubber band round the rim, seen from the side: only its two ends stick out
    rubber = layer(0, "rubber", [group([rect(14, 9, (-117, 0), 4), fill(rgb("#a0522d"))]),
                                 group([rect(14, 9, (117, 0), 4), fill(rgb("#a0522d"))])], op, p=(cup_x, film_y + 16))
    glass = layer(0, "glass", [group([polygon([(-112, 0), (112, 0), (92, 230), (-92, 230)]), stroke(rgb("#7f8c8d"), 5),
                                      fill(rgb("#ffffff"), 25)])], op, p=(cup_x, film_y + 4))
    water = layer(0, "water", [group([polygon([(-100, 0), (100, 0), (90, 120), (-90, 120)]), fill(WATER)])], op, p=(cup_x, 210))
    background = layer(0, "wall", [group([rect(W, H, (W / 2, H / 2)), fill(rgb("#eef2f4"))])], op)
    return animation("condensing", W, H, op, drops + [film, rubber] + dots + [glass, water, background])


def spoon():
    op, gone = 240, 180
    flame = layer(0, "flame", [group([drop_path(46), fill(rgb("#ff9f1a"))]), group([drop_path(26), fill(rgb("#ffe066"))])], op,
                  p=(240, 262), s=anim([(t, [100 + (6 if (t // 6) % 2 else -4), 100 + (8 if (t // 6) % 2 else -6), 100]) for t in range(0, op + 1, 6)]))
    candle = layer(0, "tealight", [
        group([rect(4, 12, (0, -6)), fill(rgb("#333333"))], p=(240, 270)),
        group([ellipse(120, 26), fill(rgb("#f7f3e8"))], p=(240, 272)),
        group([rect(120, 34, (0, 0), 4), fill(rgb("#b0b7bd"))], p=(240, 289)),
    ], op)
    plate = layer(0, "plate", [group([ellipse(300, 60), fill(rgb("#e9eef2")), stroke(rgb("#b9c6cf"), 3)], p=(240, 305))], op)
    water = layer(0, "water", [group([ellipse(1, 1), fill(WATER)])], op, p=(230, 158), o=fade_cycle(op, 225, 15))
    water["shapes"][0]["it"][0]["s"] = anim([(0, [100, 26]), (gone, [8, 3]), (op, [8, 3])])
    bowl = layer(0, "spoon", [
        group([path([[0, 0], [170, -110]], [[0, 0], [0, 0]], [[0, 0], [0, 0]]), stroke(rgb("#9aa5ad"), 14)], p=(290, 160)),
        group([ellipse(140, 48), fill(rgb("#c9d1d7")), stroke(rgb("#8c979f"), 3)], p=(230, 162)),
    ], op)
    dots = rising_dots("vapour", op, 12, (180, 280), 150, 20, 70, seed=10, size=11)
    random.seed(11)
    return animation("spoon", W, H, op, dots + [water, bowl, flame, candle, plate])


def freezing():
    op, freeze = 240, 170
    tray = layer(0, "tray", [group([rect(300, 120, (0, 0), 10), stroke(rgb("#7f8c8d"), 6)], p=(240, 240))], op)
    water = layer(0, "water", [group([rect(290, 110, (0, 0), 6), fill(WATER)], p=(240, 242))], op,
                  o=anim([(0, 100), (freeze, 0), (op - 15, 0), (op, 100)]))
    ice = layer(0, "ice", [
        group([rect(70, 10, (-80, -30), 5), fill(rgb("#ffffff"), 90)], p=(240, 242)),
        group([rect(290, 110, (0, 0), 6), fill(ICE), stroke(ICE_LINE, 3)], p=(240, 242)),
    ], op, o=anim([(0, 0), (40, 0), (freeze, 100), (op - 15, 100), (op, 0)]))
    flakes = []
    for i, (x, y) in enumerate(((70, 60), (170, 40), (300, 70), (410, 50), (120, 120), (360, 125))):
        arms = [group([rect(4, 30, (0, 0), 2), fill(rgb("#ffffff"))], r=k * 60) for k in range(3)]
        flakes.append(layer(0, f"flake{i}", [group(arms, r=anim([(0, 0), (op, 120)], LINEAR))], op, p=(x, y)))
    background = layer(0, "freezer", [group([rect(W, H, (W / 2, H / 2)), fill(rgb("#5d7d9a"))])], op)
    return animation("freezing", W, H, op, flakes + [ice, water, tray, background])


ALL = {
    "particles-solid": particles_solid, "particles-liquid": particles_liquid, "particles-gas": particles_gas,
    "melting": melting, "evaporating": evaporating, "boiling": boiling, "condensing": condensing,
    "spoon": spoon, "freezing": freezing,
}


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--all", metavar="OUT_DIR", type=Path, help="write every animation into this folder")
    args = parser.parse_args()
    if args.all:
        for name, make in ALL.items():
            write(args.all, name, make())
    else:
        for name in ("particles-solid", "particles-liquid", "particles-gas"):
            write(EXAMPLE, name, ALL[name]())


if __name__ == "__main__":
    main()
