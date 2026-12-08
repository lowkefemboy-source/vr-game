"""Icons and panel shapes for the mine's screens (plain Python 3 + Pillow):
    python make_mine_ui.py
Every icon is drawn four times bigger and shrunk (smooth edges), with a soft dark outline so it reads on any
background: the eight ores, a coin, a pickaxe, a backpack, a head lamp, a level star, a lock, a tick, a chest.
Also the 9-slice shapes the screens are built from: a panel (dark with an amber rim), a button (white, tinted in
game), a card, a pill for bars, a soft glow, an arrow and a sunken slot.
Everything goes on one sheet, Assets/Gorilla/Resources/MineUI.png (one texture, so a whole screen draws in one go):
    row 0: the 8 ores (128 px each)       row 1: coin pickaxe backpack lamp star lock tick chest
    row 2: 64 px shapes: panel button card white pill glow arrow inset
The single pictures are also saved to mine_ui/ next to this script, to look at."""
import math, os, sys
from PIL import Image, ImageDraw, ImageFilter, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "mine_ui")
SHEET = os.path.join(HERE, "..", "..", "Assets", "Gorilla", "Resources", "MineUI.png")
os.makedirs(OUT, exist_ok=True)
PICS = {}
S = 4                      # supersampling
N = 128                    # icon size


def canvas(n=N):
    return Image.new("RGBA", (n * S, n * S), (0, 0, 0, 0))


def P(pts):
    return [(x * S, y * S) for x, y in pts]


def finish(img, name, outline=True, n=N):
    """Shrink to size, add a soft dark outline (so icons read on bright and dark panels), save."""
    small = img.resize((n, n), Image.LANCZOS)
    if outline:
        a = small.split()[3]
        halo = a.filter(ImageFilter.MaxFilter(5)).filter(ImageFilter.GaussianBlur(1.6))
        base = Image.new("RGBA", small.size, (0, 0, 0, 0))
        shadow = Image.new("RGBA", small.size, (10, 8, 6, 255))
        base.paste(shadow, (0, 0), halo.point(lambda v: int(v * 0.75)))
        base.alpha_composite(small)
        small = base
    PICS[name] = small
    small.save(os.path.join(OUT, name + ".png"))


def facets(d, pts, base, light, dark):
    """A faceted lump: the outline in the base colour, a lit facet and a shadow facet toward the centre."""
    d.polygon(P(pts), fill=base)
    cx = sum(p[0] for p in pts) / len(pts)
    cy = sum(p[1] for p in pts) / len(pts)
    n = len(pts)
    for i in range(n):
        a, b = pts[i], pts[(i + 1) % n]
        mid_dir = ((a[0] + b[0]) / 2 - cx, (a[1] + b[1]) / 2 - cy)
        lit = mid_dir[0] * -0.7 + mid_dir[1] * -0.7
        col = light if lit > 4 else dark if lit < -4 else None
        if col:
            d.polygon(P([a, b, (cx + (b[0] - cx) * 0.45, cy + (b[1] - cy) * 0.45), (cx + (a[0] - cx) * 0.45, cy + (a[1] - cy) * 0.45)]), fill=col)


def lump(name, base, light, dark, shine=None, seed=0):
    img = canvas()
    d = ImageDraw.Draw(img)
    import random
    r = random.Random(seed)
    pts = []
    for k in range(9):
        a = k / 9 * 2 * math.pi + r.uniform(-0.15, 0.15)
        rad = r.uniform(38, 50)
        pts.append((64 + math.cos(a) * rad, 66 + math.sin(a) * rad * 0.85))
    facets(d, pts, base, light, dark)
    if shine:
        d.ellipse(P([(44, 40), (60, 50)]), fill=shine)
        d.ellipse(P([(64, 36), (70, 41)]), fill=shine)
    finish(img, name)


def gem(name, base, light, dark, shape="ruby"):
    img = canvas()
    d = ImageDraw.Draw(img)
    if shape == "diamond":
        top = [(14, 46), (38, 18), (90, 18), (114, 46)]
        d.polygon(P(top + [(64, 116)]), fill=base)
        d.polygon(P([(14, 46), (114, 46), (64, 116)]), fill=dark)
        d.polygon(P([(38, 18), (90, 18), (78, 46), (50, 46)]), fill=light)
        for x in (50, 78):
            d.line(P([(x, 46), (64, 116)]), fill=light, width=3 * S)
        d.line(P([(14, 46), (114, 46)]), fill=light, width=3 * S)
    else:
        pts = [(64, 18), (100, 44), (88, 96), (40, 96), (28, 44)]
        d.polygon(P(pts), fill=base)
        d.polygon(P([(64, 18), (100, 44), (64, 58), (28, 44)]), fill=light)
        d.polygon(P([(40, 96), (88, 96), (64, 58)]), fill=dark)
        d.polygon(P([(64, 58), (88, 96), (100, 44)]), fill=tuple(int(c * 0.85) for c in base[:3]) + (255,))
    finish(img, name)


def crystal(name):
    img = canvas()
    d = ImageDraw.Draw(img)
    for (x, h, w, tilt, col, lit) in ((44, 58, 16, -14, (60, 200, 235), (170, 245, 255)), (84, 54, 15, 16, (70, 190, 230), (160, 240, 255)),
                                      (64, 74, 20, 0, (90, 225, 250), (200, 252, 255))):
        t = math.radians(tilt)
        ux, uy = math.sin(t), -math.cos(t)
        px, py = -uy, ux
        base = (x, 110)
        tip = (x + ux * h, 110 + uy * h)
        pts = [(base[0] - px * w, base[1] - py * w), (tip[0] - px * w, tip[1] - py * w), (tip[0] + ux * w * 1.1, tip[1] + uy * w * 1.1),
               (tip[0] + px * w, tip[1] + py * w), (base[0] + px * w, base[1] + py * w)]
        d.polygon(P(pts), fill=col)
        d.polygon(P([pts[0], pts[1], pts[2], (base[0] + ux * 0, base[1])]), fill=lit)
    finish(img, name)


def fossil(name):
    img = canvas()
    d = ImageDraw.Draw(img)
    d.ellipse(P([(18, 20), (110, 108)]), fill=(150, 120, 85, 255))
    cx, cy = 64, 64
    prev = None
    for k in range(120):
        a = k * 0.13
        r = 6 + k * 0.32
        p = (cx + math.cos(a) * r, cy + math.sin(a) * r * 0.95)
        if prev:
            d.line(P([prev, p]), fill=(235, 210, 160, 255), width=int((3 + k * 0.05) * S))
        prev = p
    finish(img, name)


def bones(name):
    img = canvas()
    d = ImageDraw.Draw(img)
    for ang in (35, -35):
        t = math.radians(ang)
        ux, uy = math.cos(t), math.sin(t)
        a = (64 - ux * 38, 64 - uy * 38)
        b = (64 + ux * 38, 64 + uy * 38)
        d.line(P([a, b]), fill=(238, 232, 214, 255), width=12 * S)
        for c in (a, b):
            for o in (-1, 1):
                q = (c[0] - uy * 8 * o, c[1] + ux * 8 * o)
                d.ellipse(P([(q[0] - 9, q[1] - 9), (q[0] + 9, q[1] + 9)]), fill=(238, 232, 214, 255))
    finish(img, name)


def coin(name):
    img = canvas()
    d = ImageDraw.Draw(img)
    d.ellipse(P([(14, 14), (114, 114)]), fill=(196, 140, 30, 255))
    d.ellipse(P([(22, 20), (106, 106)]), fill=(250, 200, 60, 255))
    d.ellipse(P([(30, 28), (98, 96)]), outline=(205, 150, 30, 255), width=3 * S)
    try:
        f = ImageFont.truetype("arialbd.ttf", 64 * S)
    except Exception:
        f = ImageFont.load_default()
    d.text((64 * S, 63 * S), "$", font=f, fill=(165, 110, 20, 255), anchor="mm")
    d.ellipse(P([(36, 30), (52, 40)]), fill=(255, 245, 200, 200))
    finish(img, name)


def pickaxe(name):
    img = canvas()
    d = ImageDraw.Draw(img)
    d.line(P([(34, 108), (86, 40)]), fill=(120, 78, 40, 255), width=12 * S)
    d.line(P([(36, 104), (82, 44)]), fill=(160, 108, 60, 255), width=5 * S)
    head = [(20, 40), (60, 22), (100, 36), (110, 56), (96, 48), (64, 38), (30, 52)]
    d.polygon(P(head), fill=(150, 156, 165, 255))
    d.polygon(P([(20, 40), (60, 22), (100, 36), (64, 32)]), fill=(210, 216, 225, 255))
    finish(img, name)


def backpack(name):
    img = canvas()
    d = ImageDraw.Draw(img)
    d.rounded_rectangle(P([(28, 30), (100, 112)]), radius=18 * S, fill=(140, 100, 55, 255))
    d.rounded_rectangle(P([(28, 30), (100, 64)]), radius=18 * S, fill=(175, 130, 75, 255))
    d.rounded_rectangle(P([(40, 74), (88, 102)]), radius=8 * S, fill=(120, 84, 45, 255))
    d.arc(P([(42, 12), (86, 52)]), 180, 360, fill=(95, 65, 35, 255), width=7 * S)
    d.rectangle(P([(60, 56), (68, 70)]), fill=(220, 190, 90, 255))
    finish(img, name)


def lamp(name):
    img = canvas()
    d = ImageDraw.Draw(img)
    d.polygon(P([(62, 52), (122, 26), (122, 102)]), fill=(255, 235, 150, 90))
    d.ellipse(P([(12, 30), (76, 98)]), outline=(70, 60, 50, 255), width=10 * S)
    d.rounded_rectangle(P([(44, 46), (74, 82)]), radius=6 * S, fill=(80, 75, 70, 255))
    d.ellipse(P([(56, 52), (76, 76)]), fill=(255, 240, 160, 255))
    finish(img, name)


def star(name):
    img = canvas()
    d = ImageDraw.Draw(img)
    pts = []
    for k in range(10):
        a = -math.pi / 2 + k * math.pi / 5
        r = 52 if k % 2 == 0 else 22
        pts.append((64 + math.cos(a) * r, 68 + math.sin(a) * r))
    d.polygon(P(pts), fill=(250, 200, 50, 255))
    d.polygon(P([pts[0], pts[1], (64, 68), pts[9]]), fill=(255, 235, 140, 255))
    finish(img, name)


def lock(name):
    img = canvas()
    d = ImageDraw.Draw(img)
    d.arc(P([(36, 18), (92, 76)]), 180, 360, fill=(160, 165, 172, 255), width=11 * S)
    d.line(P([(41, 47), (41, 60)]), fill=(160, 165, 172, 255), width=11 * S)
    d.line(P([(87, 47), (87, 60)]), fill=(160, 165, 172, 255), width=11 * S)
    d.rounded_rectangle(P([(28, 56), (100, 112)]), radius=10 * S, fill=(215, 170, 60, 255))
    d.ellipse(P([(57, 72), (71, 86)]), fill=(90, 60, 20, 255))
    d.rectangle(P([(61, 82), (67, 98)]), fill=(90, 60, 20, 255))
    finish(img, name)


def tick(name):
    img = canvas()
    d = ImageDraw.Draw(img)
    d.line(P([(26, 66), (54, 94), (104, 36)]), fill=(90, 220, 110, 255), width=16 * S, joint="curve")
    finish(img, name)


def chest(name):
    img = canvas()
    d = ImageDraw.Draw(img)
    d.rounded_rectangle(P([(18, 56), (110, 110)]), radius=6 * S, fill=(150, 95, 50, 255))
    d.pieslice(P([(18, 24), (110, 88)]), 180, 360, fill=(175, 115, 60, 255))
    for x in (34, 62, 90):
        d.rectangle(P([(x - 4, 28), (x + 4, 110)]), fill=(70, 62, 58, 255))
    d.rectangle(P([(18, 54), (110, 60)]), fill=(70, 62, 58, 255))
    d.rectangle(P([(56, 62), (72, 80)]), fill=(225, 185, 70, 255))
    finish(img, name)


def nine_slice(name, fill, border, radius, width, n=64, gradient=False):
    img = Image.new("RGBA", (n * S, n * S), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([0, 0, n * S - 1, n * S - 1], radius=radius * S, fill=border)
    d.rounded_rectangle([width * S, width * S, n * S - 1 - width * S, n * S - 1 - width * S], radius=max(1, radius - width) * S, fill=fill)
    if gradient:                                           # a touch lighter at the top, like a raised button
        g = Image.new("RGBA", img.size, (255, 255, 255, 0))
        gd = ImageDraw.Draw(g)
        for y in range(n * S // 2):
            gd.line([(0, y), (n * S, y)], fill=(255, 255, 255, int(40 * (1 - y / (n * S / 2)))))
        img = Image.composite(Image.alpha_composite(img, g), img, img.split()[3].point(lambda v: 255 if v > 0 else 0))
    img = img.resize((n, n), Image.LANCZOS)
    PICS[name] = img
    img.save(os.path.join(OUT, name + ".png"))


def shape(name, draw, n=64):
    img = Image.new("RGBA", (n * S, n * S), (0, 0, 0, 0))
    draw(ImageDraw.Draw(img), n * S)
    img = img.resize((n, n), Image.LANCZOS)
    PICS[name] = img
    img.save(os.path.join(OUT, name + ".png"))


lump("Ore_Coal", (52, 52, 58, 255), (130, 134, 146, 255), (18, 18, 22, 255), (220, 225, 235, 220), 1)
lump("Ore_Iron", (170, 90, 45, 255), (225, 150, 95, 255), (110, 52, 25, 255), None, 2)
lump("Ore_Gold", (235, 180, 40, 255), (255, 235, 120, 255), (170, 115, 20, 255), (255, 255, 230, 230), 3)
crystal("Ore_Crystal")
gem("Ore_Ruby", (215, 25, 45, 255), (255, 120, 135, 255), (130, 8, 25, 255))
gem("Ore_Diamond", (205, 235, 255, 255), (250, 253, 255, 255), (140, 185, 225, 255), "diamond")
fossil("Ore_Fossil")
bones("Ore_Bones")
coin("Coin")
pickaxe("Pickaxe")
backpack("Backpack")
lamp("Lamp")
star("Star")
lock("Lock")
tick("Tick")
chest("Chest")
nine_slice("Panel", (16, 18, 22, 240), (205, 140, 50, 255), 14, 3)
nine_slice("Button", (255, 255, 255, 255), (255, 255, 255, 255), 12, 1, gradient=True)
nine_slice("Card", (34, 37, 44, 235), (70, 74, 84, 255), 12, 2)
shape("White", lambda d, n: d.rectangle([0, 0, n, n], fill=(255, 255, 255, 255)))
shape("Pill", lambda d, n: d.rounded_rectangle([0, 0, n - 1, n - 1], radius=n // 2, fill=(255, 255, 255, 255)))


def glow(d, n):
    for k in range(40, 0, -1):                              # soft round light, brightest in the middle
        r = n / 2 * k / 40
        a = int(255 * (1 - k / 40) ** 1.6)
        d.ellipse([n / 2 - r, n / 2 - r, n / 2 + r, n / 2 + r], fill=(255, 255, 255, a))


shape("Glow", glow)
shape("Arrow", lambda d, n: d.polygon([(n * 0.12, n * 0.25), (n * 0.88, n * 0.25), (n * 0.5, n * 0.82)], fill=(255, 255, 255, 255)))


def inset(d, n):                                            # a sunken slot: dark, with a shadow along its top edge
    r = 12 * S
    d.rounded_rectangle([0, 0, n - 1, n - 1], radius=r, fill=(8, 9, 11, 235))
    d.rounded_rectangle([0, 0, n - 1, n - 1], radius=r, outline=(60, 62, 70, 255), width=2 * S)
    for y in range(6 * S):
        d.line([(r, 2 * S + y), (n - r, 2 * S + y)], fill=(0, 0, 0, int(120 * (1 - y / (6 * S)))))


shape("Inset", inset)

# ------------------------------------------------------------------ the sheet
sheet = Image.new("RGBA", (1024, 512), (0, 0, 0, 0))
row0 = ["Ore_Coal", "Ore_Iron", "Ore_Gold", "Ore_Crystal", "Ore_Ruby", "Ore_Diamond", "Ore_Fossil", "Ore_Bones"]
row1 = ["Coin", "Pickaxe", "Backpack", "Lamp", "Star", "Lock", "Tick", "Chest"]
row2 = ["Panel", "Button", "Card", "White", "Pill", "Glow", "Arrow", "Inset"]
for i, n in enumerate(row0):
    sheet.alpha_composite(PICS[n], (i * 128, 0))
for i, n in enumerate(row1):
    sheet.alpha_composite(PICS[n], (i * 128, 128))
for i, n in enumerate(row2):
    sheet.alpha_composite(PICS[n], (i * 64, 256))
sheet.save(SHEET)
print("MINE UI DONE", len(PICS), "pictures ->", os.path.normpath(SHEET))
