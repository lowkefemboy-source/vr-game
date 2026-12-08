"""Finishes the key art renders: glow around the bright bits, teal-and-orange grade, vignette, a little film grain,
then the RIPPS logo (white letters torn by three claw slashes, bleeding, a VR badge and a tagline). Saves clean and titled versions.
usage: python finish.py <raw.png> <out_base> [landscape|square]"""
import sys, random, math
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

raw, base = sys.argv[1], sys.argv[2]
kind = sys.argv[3] if len(sys.argv) > 3 else "landscape"
FONT = "C:/Windows/Fonts/impact.ttf"
rng = random.Random(7)

im = Image.open(raw).convert("RGB")
W, H = im.size
a = np.asarray(im).astype(np.float32) / 255.0

# glow: blur what's bright and add it back (eyes, lava cracks, the lamp, mushrooms)
lum = a @ np.array([0.2126, 0.7152, 0.0722], np.float32)
bright = np.clip((lum - 0.62) / 0.38, 0, 1)[..., None] * a
bi = Image.fromarray((bright * 255).astype(np.uint8))
glow = np.zeros_like(a)
for r, k in ((W / 300, 0.55), (W / 90, 0.45), (W / 30, 0.35)):
    glow += np.asarray(bi.filter(ImageFilter.GaussianBlur(r))).astype(np.float32) / 255.0 * k
a = 1 - (1 - a) * (1 - np.clip(glow, 0, 1))                     # screen blend

# grade: teal in the shadows, warm in the highlights, a gentle S-curve and a touch more colour
lum = (a @ np.array([0.2126, 0.7152, 0.0722], np.float32))[..., None]
a = a + (1 - lum) ** 2 * np.array([-0.025, 0.012, 0.03]) + lum ** 2 * np.array([0.035, 0.012, -0.03])
a = np.clip(a, 0, 1)
a = a * a * (3 - 2 * a) * 0.35 + a * 0.65
grey = (a @ np.array([0.2126, 0.7152, 0.0722], np.float32))[..., None]
a = np.clip(grey + (a - grey) * 1.12, 0, 1)

# vignette and grain
yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
d = np.sqrt(((xx - W / 2) / (W / 2)) ** 2 + ((yy - H * 0.47) / (H / 2)) ** 2)
a *= (1 - 0.42 * np.clip(d - 0.55, 0, 1) ** 1.6)[..., None]
a = np.clip(a + np.random.default_rng(3).normal(0, 0.012, a.shape[:2])[..., None], 0, 1)
clean = Image.fromarray((a * 255).astype(np.uint8))
clean.save(base + "_clean.png")


# ------------------------------------------------------------------ the title
def text_mask(txt, font, stroke=0):
    box = font.getbbox(txt, stroke_width=stroke)
    m = Image.new("L", (box[2] - box[0] + 4, box[3] - box[1] + 4), 0)
    ImageDraw.Draw(m).text((2 - box[0], 2 - box[1]), txt, font=font, fill=255, stroke_width=stroke, stroke_fill=255)
    return m


def vgrad(w, h, top, bottom):
    t = np.linspace(0, 1, h, dtype=np.float32)[:, None, None]
    g = np.array(top, np.float32) * (1 - t) + np.array(bottom, np.float32) * t
    return Image.fromarray(np.repeat(g, w, axis=1).astype(np.uint8))


def drips(mask, count, seed):
    """Blood running off the bottom of the letters."""
    r = random.Random(seed)
    m = np.asarray(mask) > 128
    h, w = m.shape
    out = Image.new("L", (w, h + int(h * 0.75)), 0)
    out.paste(mask, (0, 0))
    dr = ImageDraw.Draw(out)
    cols = [x for x in range(4, w - 4) if m[:, x].any()]
    for _ in range(count):
        x = r.choice(cols)
        y = int(np.where(m[:, x])[0].max())
        wd = r.uniform(0.04, 0.065) * h
        ln = r.uniform(0.12, 0.62) * h
        dr.polygon([(x - wd * 0.9, y - wd * 0.6), (x + wd * 0.9, y - wd * 0.6), (x + wd / 2, y + wd * 0.8), (x - wd / 2, y + wd * 0.8)], fill=255)
        dr.rounded_rectangle((x - wd / 2, y - wd, x + wd / 2, y + ln), radius=wd / 2, fill=255)
        dr.ellipse((x - wd * 0.95, y + ln - wd * 1.1, x + wd * 0.95, y + ln + wd * 0.85), fill=255)
    return out


def slashes(w, h, x0s, seed):
    """Three claw rips: long tapered crescents falling right to left across the word."""
    r = random.Random(seed)
    S = Image.new("L", (w, h), 0)
    d = ImageDraw.Draw(S)
    for k, x0 in enumerate(x0s):
        wmax = h * r.uniform(0.12, 0.14)
        left, right = [], []
        for q in range(41):
            t = q / 40
            cx = x0 - 0.5 * h * t + math.sin(math.pi * t) * h * 0.06
            cy = -0.14 * h + 1.28 * h * t
            ww = wmax * math.sin(math.pi * t) ** 0.75
            dx, dy = 0.5, 1.28                                        # perpendicular to the cut
            n = math.hypot(dx, dy)
            px, py = dy / n, -dx / n
            left.append((cx - px * ww, cy - py * ww))
            right.append((cx + px * ww, cy + py * ww))
        d.polygon(left + right[::-1], fill=255)
    return S


def put_logo(img, scale, top):
    img = img.convert("RGBA")
    size = int(330 * scale)
    font = ImageFont.truetype(FONT, size)
    small = ImageFont.truetype(FONT, int(size * 0.3))
    tag = ImageFont.truetype(FONT, int(size * 0.15))
    base_m = text_mask("RIPPS", font)
    w, h = base_m.size
    S = slashes(w, h, [w * 0.44, w * 0.585, w * 0.73], 3)
    L = np.asarray(base_m).astype(np.float32) / 255
    Sv = np.asarray(S).astype(np.float32) / 255
    gap = np.asarray(S.filter(ImageFilter.MaxFilter(11))).astype(np.float32) / 255
    letters = np.clip(L - gap, 0, 1)                                  # the letters, torn through
    wound = np.minimum(L, Sv)                                         # the gash inside the letters
    rim = np.clip(np.asarray(Image.fromarray((wound * 255).astype(np.uint8)).filter(ImageFilter.MaxFilter(9))).astype(np.float32) / 255 - wound, 0, 1) * L
    # drips running off the bottom of each gash
    pad = int(h * 0.7)
    drip = Image.new("L", (w, h + pad), 0)
    dd = ImageDraw.Draw(drip)
    rr = random.Random(9)
    cols = np.where(wound.max(axis=0) > 0.5)[0]
    for _ in range(7):
        if len(cols) == 0:
            break
        x = int(rr.choice(cols))
        ys = np.where(wound[:, x] > 0.5)[0]
        y = int(ys.max())
        wd = rr.uniform(0.035, 0.055) * h
        ln = rr.uniform(0.12, 0.55) * h
        dd.rounded_rectangle((x - wd / 2, y - wd, x + wd / 2, y + ln), radius=wd / 2, fill=255)
        dd.ellipse((x - wd * 0.95, y + ln - wd * 1.1, x + wd * 0.95, y + ln + wd * 0.85), fill=255)
    x0 = (img.width - w - int(size * 0.36)) // 2
    # legibility: a soft dark glow behind the whole logo
    sh = Image.new("L", img.size, 0)
    sh.paste(base_m, (x0, top))
    sh.paste(drip, (x0, top), drip)
    sh = sh.filter(ImageFilter.MaxFilter(11)).filter(ImageFilter.GaussianBlur(size * 0.1))
    img.paste(Image.new("RGBA", img.size, (0, 0, 0, 215)), (0, 0), sh)
    # dark outline, bone-white letters, the red gashes and drips
    edge = text_mask("RIPPS", font, stroke=max(4, size // 28))
    st = size // 28
    img.paste(Image.new("RGBA", edge.size, (26, 5, 5, 255)), (x0 - st, top - st), edge)
    lm = Image.fromarray((letters * 255).astype(np.uint8))
    img.paste(vgrad(w, h, (252, 248, 238), (190, 180, 162)), (x0, top), lm)
    gash = Image.fromarray((wound * 255).astype(np.uint8))
    img.paste(vgrad(w, h, (110, 0, 4), (40, 0, 0)), (x0, top), gash)
    rim_m = Image.fromarray((np.clip(rim * 1.4, 0, 1) * 255).astype(np.uint8))
    img.paste(vgrad(w, h, (240, 42, 30), (160, 8, 6)), (x0, top), rim_m)
    img.paste(vgrad(w, h + pad, (205, 18, 14), (95, 0, 3)), (x0, top), drip)
    # small VR badge, top right of the word
    d = ImageDraw.Draw(img)
    bw, bh = int(size * 0.36), int(size * 0.27)
    bx, by = x0 + w + int(size * 0.05), top + int(size * 0.08)
    d.rounded_rectangle((bx, by, bx + bw, by + bh), radius=int(bh * 0.22), fill=(196, 14, 14, 255), outline=(255, 232, 222, 255),
                        width=max(2, size // 60))
    vb = small.getbbox("VR")
    d.text((bx + (bw - (vb[2] - vb[0])) / 2 - vb[0], by + (bh - (vb[3] - vb[1])) / 2 - vb[1]), "VR", font=small, fill=(255, 255, 255, 255))
    # tagline under it
    line = "BE THE GORILLA.   OR BE THE MONSTER."
    tb = tag.getbbox(line)
    tx = (img.width - (tb[2] - tb[0])) // 2
    ty = top + int(h * 1.18)
    tm = Image.new("L", img.size, 0)
    ImageDraw.Draw(tm).text((tx, ty), line, font=tag, fill=255)
    tm = tm.filter(ImageFilter.MaxFilter(7)).filter(ImageFilter.GaussianBlur(size * 0.04))
    img.paste(Image.new("RGBA", img.size, (0, 0, 0, 230)), (0, 0), tm)
    d = ImageDraw.Draw(img)
    d.text((tx, ty), line, font=tag, fill=(240, 234, 220, 255), stroke_width=max(1, size // 110), stroke_fill=(20, 4, 4, 255))
    return img.convert("RGB")


titled = put_logo(clean, 1.0 if kind == "landscape" else 0.78, int(H * (0.05 if kind == "landscape" else 0.045)))
titled.save(base + ".png")
print("saved", base + ".png", base + "_clean.png")
