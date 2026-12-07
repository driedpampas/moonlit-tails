"""Draws the shared eye-expression sheet: Resources/Moonlit/Expressions.png (512 x 512, 4 x 4 cells of 128 px).

Every character uses the same sheet; FaceExpressions.cs knows the cell order below. Each eye cell is drawn for the
eye on the viewer's left and mirrored for the other one. Run from anywhere:  python make_expressions.py
"""
import math, os
from PIL import Image, ImageDraw

CELL, GRID, SS = 128, 4, 8              # final cell size, cells per row, supersampling
INK = (58, 34, 32, 255)                 # dark brown line colour
WHITE = (255, 255, 255, 255)
BLUSH = (240, 118, 132, 255)
HEART = (255, 120, 150, 255)
STAR = (255, 226, 120, 255)
PALE_STAR = (255, 243, 170, 255)

# Cell order (must match FaceExpressions.Cell)
CELLS = ["happy", "eye_star", "shocked", "side_eye", "side_eye_b", "shy", "wince", "question", "heart", "star"]

S = CELL * SS
def P(x, y): return (x * S, y * S)
def W(w): return max(1, int(w * S))

def arc_points(cx, cy, rx, ry, a0, a1, n=48):
    return [P(cx + rx * math.cos(math.radians(a)), cy + ry * math.sin(math.radians(a)))
            for a in [a0 + (a1 - a0) * i / n for i in range(n + 1)]]

def stroke(d, pts, w, col):
    d.line(pts, fill=col, width=W(w), joint="curve")
    r = W(w) / 2
    for p in (pts[0], pts[-1]):
        d.ellipse([p[0] - r, p[1] - r, p[0] + r, p[1] + r], fill=col)

def ellipse(d, cx, cy, rx, ry, **kw):
    d.ellipse([*P(cx - rx, cy - ry), *P(cx + rx, cy + ry)], **kw)

def star4(cx, cy, r, inner=0.28, rot=0, ry=None):
    """Four-pointed star; ry makes the up/down points longer than the side ones."""
    ry = r if ry is None else ry
    pts = []
    for i in range(8):
        a = math.radians(rot + i * 45 - 90)
        k = 1.0 if i % 2 == 0 else inner
        pts.append(P(cx + r * k * math.cos(a), cy + ry * k * math.sin(a)))
    return pts

def bezier(p0, p1, p2, n=40):
    return [((1 - t) ** 2 * p0[0] + 2 * (1 - t) * t * p1[0] + t * t * p2[0],
             (1 - t) ** 2 * p0[1] + 2 * (1 - t) * t * p1[1] + t * t * p2[1]) for t in [i / n for i in range(n + 1)]]

def tapered(d, pts, w_end, w_mid, col):
    """A brush stroke through cell-space points: thin at the ends, thick in the middle."""
    dense = []
    for a, b in zip(pts, pts[1:]):
        steps = 60 if len(pts) < 8 else 4
        dense += [(a[0] + (b[0] - a[0]) * i / steps, a[1] + (b[1] - a[1]) * i / steps) for i in range(steps)]
    dense.append(pts[-1])
    for i, (x, y) in enumerate(dense):
        f = i / (len(dense) - 1)
        r = (w_end + (w_mid - w_end) * math.sin(f * math.pi)) / 2
        ellipse(d, x, y, r, r, fill=col)

def side_eye(d, flip):
    """Almond eye glancing to the viewer's right. flip puts the lash flick on the other (outer) corner."""
    X = (lambda x: 1 - x) if flip else (lambda x: x)
    left, right = (X(0.07), 0.56), (X(0.93), 0.5)
    top = bezier(left, (0.5, 0.16), right)
    low = bezier(left, (0.5, 0.86), right)
    shape = [P(*q) for q in top + low[::-1]]
    img = d._image
    layer = Image.new("RGBA", img.size, (0, 0, 0, 0))
    ld = ImageDraw.Draw(layer)
    ld.polygon(shape, fill=WHITE)
    ellipse(ld, 0.72, 0.52, 0.15, 0.17, fill=INK)                        # pupil, pushed right
    mask = Image.new("L", img.size, 0)
    ImageDraw.Draw(mask).polygon(shape, fill=255)
    img.paste(layer, (0, 0), mask)
    stroke(d, shape + [shape[0]], 0.05, INK)
    ellipse(d, 0.9, 0.53, 0.045, 0.045, fill=INK)                       # close the sliver where pupil meets corner     # plain even outline, no lashes


def heart(cx, cy, r):
    pts = []
    for i in range(80):
        t = 2 * math.pi * i / 80
        x = 16 * math.sin(t) ** 3
        y = 13 * math.cos(t) - 5 * math.cos(2 * t) - 2 * math.cos(3 * t) - math.cos(4 * t)
        pts.append(P(cx + x / 17 * r, cy - y / 17 * r))
    return pts

def draw(name, d):
    if name == "happy":                                   # ^  closed smiling eye
        # two straight strokes with a bend; only the corners are rounded, like the > one
        stroke(d, [P(0.12, 0.7), P(0.5, 0.36), P(0.88, 0.7)], 0.13, INK)
    elif name == "eye_star":                              # white star and shine, drawn over the character's own iris
        d.polygon(star4(0.5, 0.5, 0.36, 0.3, ry=0.5), fill=WHITE)            # tall, so it reaches the lashes
        d.polygon(star4(0.5, 0.5, 0.29, 0.27, ry=0.42), fill=PALE_STAR)
    elif name == "shocked":                               # O  round white eye with a thick ring
        ellipse(d, 0.5, 0.52, 0.31, 0.37, fill=WHITE, outline=INK, width=W(0.085))
    elif name == "side_eye":                              # the eye on the viewer's left
        side_eye(d, False)
    elif name == "side_eye_b":                            # the eye on the viewer's right, still glancing right
        side_eye(d, True)
    elif name == "shy":                                   # small dot and blush lines
        ellipse(d, 0.5, 0.4, 0.075, 0.13, fill=INK)
        for i in range(4):
            x = 0.26 + i * 0.15
            stroke(d, [P(x + 0.05, 0.7), P(x - 0.02, 0.86)], 0.04, BLUSH)
    elif name == "wince":                                 # >
        stroke(d, [P(0.34, 0.27), P(0.86, 0.5), P(0.34, 0.73)], 0.14, INK)  # pushed towards the nose
    elif name == "question":
        pts = arc_points(0.5, 0.33, 0.2, 0.19, 180, 405) + [P(0.5, 0.58), P(0.5, 0.66)]
        stroke(d, pts, 0.17, WHITE); ellipse(d, 0.5, 0.84, 0.1, 0.1, fill=WHITE)
        stroke(d, pts, 0.1, INK); ellipse(d, 0.5, 0.84, 0.065, 0.065, fill=INK)
    elif name == "heart":
        d.polygon(heart(0.5, 0.5, 0.46), fill=WHITE)
        d.polygon(heart(0.5, 0.5, 0.38), fill=HEART)
        ellipse(d, 0.33, 0.36, 0.06, 0.05, fill=(255, 210, 222, 255))
    elif name == "star":
        d.polygon(star4(0.5, 0.5, 0.5, 0.34), fill=WHITE)
        d.polygon(star4(0.5, 0.5, 0.42, 0.3), fill=STAR)

def main():
    here = os.path.dirname(os.path.abspath(__file__))
    out = os.path.normpath(os.path.join(here, "..", "..", "..", "Resources", "Moonlit", "Expressions.png"))
    sheet = Image.new("RGBA", (CELL * GRID, CELL * GRID), (0, 0, 0, 0))
    for i, name in enumerate(CELLS):
        big = Image.new("RGBA", (S, S), (0, 0, 0, 0))
        draw(name, ImageDraw.Draw(big))
        small = big.resize((CELL, CELL), Image.LANCZOS)
        sheet.paste(small, ((i % GRID) * CELL, (i // GRID) * CELL))
    sheet.save(out)
    print("wrote", out)

if __name__ == "__main__":
    main()
