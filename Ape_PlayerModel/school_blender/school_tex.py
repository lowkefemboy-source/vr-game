"""Procedural, tileable textures for the horror school (numpy). Arrays are [row, col] with row 0 at the
bottom (= UV v 0), values 0..1. Each generator returns (rgb, alpha or None, height or None)."""
import numpy as np


def C(r, g, b):
    return np.array([r, g, b], dtype=np.float64)


def lerp(a, b, t):
    t = np.asarray(t)[..., None]
    return a + (b - a) * t


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3 - 2 * t)


def noise(h, w, cycles, seed, octaves=4, persist=0.5):
    """Tileable fractal noise 0..1 (FFT-filtered white noise, so it wraps seamlessly)."""
    rng = np.random.default_rng(seed)
    fy = np.fft.fftfreq(h)[:, None] * h
    fx = np.fft.fftfreq(w)[None, :] * w
    r = np.sqrt(fx * fx + fy * fy)
    out = np.zeros((h, w))
    amp, c = 1.0, float(cycles)
    for _ in range(octaves):
        layer = np.real(np.fft.ifft2(np.fft.fft2(rng.standard_normal((h, w))) * np.exp(-(r / c) ** 2)))
        out += amp * layer / (layer.std() + 1e-9)
        amp *= persist
        c *= 2.0
    lo, hi = np.percentile(out, 1), np.percentile(out, 99)
    return np.clip((out - lo) / (hi - lo + 1e-9), 0, 1)


def streaks(h, w, cycles_x, seed):
    """Vertical streaks (water stains / drips): noise varying along x only, softly varying down."""
    n = noise(16, w, cycles_x, seed, 3)
    rows = np.linspace(0, 15, h)
    i0 = np.floor(rows).astype(int)
    f = (rows - i0)[:, None]
    return n[i0] * (1 - f) + n[np.minimum(i0 + 1, 15)] * f


def grid(h, w, cell):
    yy, xx = np.mgrid[0:h, 0:w]
    gx = np.minimum(xx % cell, cell - 1 - xx % cell)
    gy = np.minimum(yy % cell, cell - 1 - yy % cell)
    return yy, xx, np.minimum(gx, gy), yy // cell, xx // cell


def scratches(h, w, seed, count=60, bright=0.25):
    """Thin random scratch lines (additive brightness map)."""
    rng = np.random.default_rng(seed)
    out = np.zeros((h, w))
    for _ in range(count):
        y, x = rng.uniform(0, h), rng.uniform(0, w)
        a = rng.uniform(0, np.pi)
        L = rng.uniform(0.03, 0.18) * w
        t = np.linspace(0, L, int(L))
        ys = ((y + np.sin(a) * t) % h).astype(int)
        xs = ((x + np.cos(a) * t) % w).astype(int)
        out[ys, xs] = np.maximum(out[ys, xs], rng.uniform(0.3, 1.0) * bright)
    return out


# ------------------------------------------------------------------ surfaces
def floor_hall(n=1024):
    """Old vinyl tiles (0.3 m, texture = 2.4 m): cream / grey-green checker, scuffed and grimy."""
    yy, xx, edge, ti, tj = grid(n, n, n // 8)
    rng = np.random.default_rng(1)
    checker = ((ti + tj) % 2).astype(float)
    base = lerp(C(0.70, 0.67, 0.58), C(0.40, 0.44, 0.40), checker)
    base *= (0.9 + 0.14 * rng.random((8, 8))[ti, tj])[..., None]
    speck = noise(n, n, 200, 2, 2)
    base *= (0.88 + 0.22 * speck)[..., None]
    base *= (0.55 + 0.5 * noise(n, n, 5, 3, 4))[..., None]
    scuff = smooth(0.72, 0.9, noise(n, n, 30, 4, 3)) * smooth(0.5, 0.8, noise(n, n, 4, 5))
    base = lerp(base, C(0.12, 0.11, 0.1), scuff * 0.5)
    grout = np.clip(1 - edge / 2.0, 0, 1)
    base = lerp(base, C(0.14, 0.13, 0.11), grout * 0.85)
    base *= (1 - 0.22 * np.clip(1 - edge / 10.0, 0, 1))[..., None]
    return base, None, 1 - grout * 0.8 + speck * 0.05


def floor_bath(n=1024):
    """Small square mosaic tiles (texture = 1.2 m), dirty grout, a few dark tiles."""
    yy, xx, edge, ti, tj = grid(n, n, 32)
    rng = np.random.default_rng(7)
    pick = rng.random((32, 32))
    base = np.where((pick < 0.07)[ti, tj][..., None], C(0.2, 0.22, 0.22), C(0.8, 0.8, 0.76))
    base *= (0.9 + 0.1 * rng.random((32, 32))[ti, tj])[..., None]
    dirt = noise(n, n, 6, 8, 4)
    base *= (0.6 + 0.45 * dirt)[..., None]
    base = lerp(base, C(0.33, 0.27, 0.16), smooth(0.65, 0.9, noise(n, n, 10, 9)) * 0.45)
    grout = np.clip(1 - edge / 2.5, 0, 1)
    base = lerp(base, C(0.2, 0.18, 0.14) * (0.6 + 0.5 * dirt[..., None]), grout)
    return base, None, 1 - grout * 0.8


def wall_hall(n=1024):
    """Hall wall, texture = 4 m wide x 3.2 m tall: dark green lower paint, cream upper, water stains, mould."""
    yy, xx = np.mgrid[0:n, 0:n]
    h = (yy + 0.5) / n * 3.2
    low = h < 1.0
    base = np.where(low[..., None], C(0.12, 0.25, 0.23), C(0.68, 0.66, 0.56))
    base *= (0.85 + 0.2 * noise(n, n, 40, 11, 3))[..., None]
    base *= (0.7 + 0.4 * noise(n, n, 4, 12, 4))[..., None]
    chips = smooth(0.78, 0.84, noise(n, n, 50, 13, 3)) * low
    base = lerp(base, C(0.55, 0.54, 0.5), chips)
    stain = streaks(n, n, 26, 14) * smooth(1.2, 3.1, h) * smooth(0.45, 0.8, noise(n, n, 5, 15))
    base = lerp(base, C(0.36, 0.27, 0.13), stain * 0.8)
    mould = smooth(0.62, 0.8, noise(n, n, 18, 16)) * smooth(2.4, 3.0, h)
    base = lerp(base, C(0.08, 0.1, 0.06), mould * 0.85)
    floor_dirt = smooth(0.35, 0.0, h)
    base *= (1 - 0.45 * floor_dirt)[..., None]
    base = lerp(base, C(0.1, 0.07, 0.05), (np.abs(h - 1.02) < 0.035) * 1.0)
    return base, None, 0.6 + 0.4 * noise(n, n, 120, 17, 2) * (1 - chips)


def wall_class(n=1024):
    """Classroom wall (4 x 3.2 m): wood panelling below 0.9 m, sickly green paint above, peeling."""
    yy, xx = np.mgrid[0:n, 0:n]
    h = (yy + 0.5) / n * 3.2
    x = (xx + 0.5) / n * 4.0
    low = h < 0.9
    grain = noise(n, n, 6, 21, 3)
    plank = np.abs(((x / 0.16) % 1.0) - 0.5) > 0.47
    wood = C(0.3, 0.19, 0.11) * (0.75 + 0.4 * streaks(n, n, 90, 22))[..., None] * (0.85 + 0.25 * grain)[..., None]
    wood = lerp(wood, C(0.08, 0.05, 0.03), plank * 1.0)
    paint = C(0.52, 0.57, 0.46) * (0.75 + 0.35 * noise(n, n, 4, 23, 4))[..., None]
    peel = smooth(0.74, 0.8, noise(n, n, 14, 24, 4)) * (h > 1.3)
    paint = lerp(paint, C(0.36, 0.33, 0.27), peel)
    stain = streaks(n, n, 22, 25) * smooth(1.4, 3.1, h) * smooth(0.5, 0.8, noise(n, n, 4, 26))
    paint = lerp(paint, C(0.33, 0.26, 0.13), stain * 0.75)
    base = np.where(low[..., None], wood, paint)
    base = lerp(base, C(0.12, 0.08, 0.05), (np.abs(h - 0.91) < 0.03) * 1.0)
    height = np.where(low, 1 - plank * 0.7, 0.7 + 0.3 * (1 - peel))
    return base, None, height


def wall_bath(n=1024):
    """Bathroom wall (4 x 3.2 m): 15 cm white tiles to 1.9 m with a green band, grey paint above."""
    yy, xx = np.mgrid[0:n, 0:n]
    h = (yy + 0.5) / n * 3.2
    cell, celly = n / (4.0 / 0.15), n / (3.2 / 0.15)        # square 15 cm tiles in world space
    ex = np.minimum(xx % cell, cell - xx % cell)
    ey = np.minimum(yy % celly, celly - yy % celly)
    edge = np.minimum(ex, ey)
    tiled = h < 1.9
    band = (h > 1.75) & tiled
    rng = np.random.default_rng(31)
    tv = rng.random((32, 32))[(yy // celly).astype(int), (xx // cell).astype(int)]
    tile = np.where(band[..., None], C(0.16, 0.32, 0.26), C(0.82, 0.83, 0.79)) * (0.92 + 0.1 * tv)[..., None]
    dirt = noise(n, n, 5, 32, 4)
    tile *= (0.65 + 0.4 * dirt)[..., None]
    grout = np.clip(1 - edge / 2.0, 0, 1)
    tile = lerp(tile, C(0.25, 0.22, 0.17), grout)
    cracks = (np.abs(noise(n, n, 9, 33, 3) - 0.5) < 0.006) * 1.0
    tile = lerp(tile, C(0.1, 0.1, 0.09), cracks * tiled)
    paint = C(0.42, 0.43, 0.4) * (0.7 + 0.4 * noise(n, n, 4, 34))[..., None]
    base = np.where(tiled[..., None], tile, paint)
    rust = streaks(n, n, 30, 35) * smooth(0.7, 0.9, noise(n, n, 6, 36))
    base = lerp(base, C(0.35, 0.18, 0.08), rust * 0.6)
    base *= (1 - 0.4 * smooth(0.3, 0.0, h))[..., None]
    return base, None, np.where(tiled, 1 - grout * 0.8, 0.8)


def ceiling(n=1024):
    """Drop-ceiling tiles (0.6 m, texture = 4.8 m) with T-grid, fissures and water stains."""
    yy, xx, edge, ti, tj = grid(n, n, n // 8)
    base = C(0.74, 0.73, 0.68) * (0.85 + 0.15 * noise(n, n, 200, 41, 2))[..., None]
    pits = smooth(0.7, 0.85, noise(n, n, 220, 42, 1))
    base *= (1 - 0.35 * pits)[..., None]
    s = noise(n, n, 5, 43, 4)
    fill = smooth(0.6, 0.66, s)
    ring = np.exp(-((s - 0.66) / 0.012) ** 2)
    base = lerp(base, C(0.55, 0.45, 0.28), fill * 0.45)
    base = lerp(base, C(0.33, 0.24, 0.12), ring * 0.7)
    base *= (0.75 + 0.3 * noise(n, n, 3, 44, 3))[..., None]
    tgrid = edge < 3
    base = np.where(tgrid[..., None], C(0.6, 0.6, 0.57), base)
    return base, None, np.where(tgrid, 1.0, 0.6 - pits * 0.2)


def wood(n=512, color=C(0.58, 0.43, 0.27), seed=51, dark=False):
    """Wood / laminate grain along u (texture = 1 m)."""
    yy, xx = np.mgrid[0:n, 0:n]
    warp = noise(n, n, 4, seed, 3) * 18
    rings = 0.5 + 0.5 * np.sin((yy / n * 60 + warp) * 2 * np.pi / 3.0)
    fine = noise(n, n, 120, seed + 1, 2)
    base = color * (0.75 + 0.2 * rings + 0.12 * fine)[..., None]
    base *= (0.8 + 0.3 * noise(n, n, 3, seed + 2, 3))[..., None]
    base += scratches(n, n, seed + 3, 50, 0.12 if not dark else 0.06)[..., None]
    return np.clip(base, 0, 1), None, 0.5 + 0.2 * rings


def painted_metal(n=512, color=C(0.22, 0.33, 0.44), seed=61):
    base = color * (0.8 + 0.3 * noise(n, n, 3, seed, 4))[..., None]
    rust = smooth(0.75, 0.88, noise(n, n, 12, seed + 1, 4))
    base = lerp(base, C(0.3, 0.16, 0.07) * (0.7 + 0.5 * noise(n, n, 60, seed + 2, 2))[..., None], rust)
    base += scratches(n, n, seed + 3, 120, 0.3)[..., None] * (1 - rust)[..., None]
    return np.clip(base, 0, 1), None, 0.8 - rust * 0.3


def locker_door(w=256, h=1024):
    """Locker door front: vent slits top and bottom, handle recess, number plate, rust along the bottom."""
    base, _, _ = painted_metal(512, C(0.2, 0.31, 0.42), 71)
    base = base[:h // 2 * 2][:, :w] if False else np.tile(base, (2, 1, 1))[:h, :w]
    yy, xx = np.mgrid[0:h, 0:w]
    v, u = (yy + 0.5) / h, (xx + 0.5) / w
    height = np.ones((h, w)) * 0.8
    for v0 in list(np.arange(0.06, 0.17, 0.022)) + list(np.arange(0.83, 0.94, 0.022)):
        slit = (np.abs(v - v0) < 0.006) & (u > 0.22) & (u < 0.78)
        base = np.where(slit[..., None], C(0.02, 0.02, 0.02), base)
        height = np.where(slit, 0.0, height)
        lip = (np.abs(v - (v0 + 0.009)) < 0.003) & (u > 0.22) & (u < 0.78)
        base = np.where(lip[..., None], base * 1.35, base)
    recess = (np.abs(v - 0.5) < 0.05) & (np.abs(u - 0.78) < 0.08)
    base = np.where(recess[..., None], base * 0.45, base)
    height = np.where(recess, 0.3, height)
    plate = (np.abs(v - 0.955) < 0.012) & (np.abs(u - 0.5) < 0.12)
    base = np.where(plate[..., None], C(0.62, 0.6, 0.52), base)
    base = lerp(base, C(0.25, 0.12, 0.05), smooth(0.08, 0.0, v) * noise(h, w, 20, 72, 3) * 1.4)
    edge = np.minimum(np.minimum(u, 1 - u), np.minimum(v, 1 - v) * h / w)
    base *= (0.75 + 0.25 * smooth(0.0, 0.04, edge))[..., None]
    return np.clip(base, 0, 1), None, height


def chalkboard(w=1024, h=320):
    base = C(0.07, 0.11, 0.09) * (0.85 + 0.25 * noise(h, w, 30, 81, 3))[..., None]
    smudge = smooth(0.5, 0.95, noise(h, w, 4, 82, 4)) * 0.5
    swipe = smooth(0.55, 0.9, noise(h, w, 3, 84, 3)) * (0.5 + 0.5 * np.sin(np.mgrid[0:h, 0:w][1] / w * 40)) * 0.25
    base = lerp(base, C(0.55, 0.58, 0.55), np.clip(smudge * 0.35 + swipe, 0, 1))
    yy = np.mgrid[0:h, 0:w][0]
    base = lerp(base, C(0.8, 0.8, 0.78), smooth(0.08, 0.0, yy / h) * 0.6 * noise(h, w, 40, 85, 2))
    return base, None, None


def cork(n=512):
    g = noise(n, n, 160, 91, 2)
    base = lerp(C(0.42, 0.27, 0.14), C(0.68, 0.5, 0.3), g) * (0.8 + 0.3 * noise(n, n, 4, 92))[..., None]
    return base, None, g


def paper(w=256, h=320, seed=101):
    yy, xx = np.mgrid[0:h, 0:w]
    base = C(0.84, 0.82, 0.74) * (0.85 + 0.2 * noise(h, w, 4, seed, 3))[..., None]
    lines = (yy % 14 == 0) & (yy < h - 30)
    base = lerp(base, C(0.45, 0.6, 0.8), lines * 0.6)
    base = lerp(base, C(0.8, 0.3, 0.3), (np.abs(xx - w * 0.14) < 1) * 0.7)
    rng = np.random.default_rng(seed)
    ink = np.zeros((h, w))
    for row in range(14 * 2, h - 36, 14):
        x = w * 0.18
        while x < w * 0.92 and rng.random() < 0.97:
            L = rng.uniform(8, 30)
            ink[row - 4:row - 1, int(x):int(min(x + L, w * 0.95))] = rng.uniform(0.5, 0.9)
            x += L + rng.uniform(4, 9)
    base = lerp(base, C(0.12, 0.12, 0.2), ink * smooth(0.25, 0.6, noise(h, w, 20, seed + 1)))
    base *= (0.8 + 0.25 * noise(h, w, 8, seed + 2, 2))[..., None]
    return base, None, None


def poster(w=512, h=720):
    """'Missing' flyer: paper with a dark, smudged photo of a face (the words are modelled separately)."""
    base, _, _ = paper(w, h, 111)
    base = lerp(base, C(0.86, 0.84, 0.78), np.ones((h, w)) * 0.7)
    yy, xx = np.mgrid[0:h, 0:w]
    u, v = xx / w, yy / h
    photo = (np.abs(u - 0.5) < 0.32) & (v > 0.3) & (v < 0.78)
    face = np.exp(-(((u - 0.5) / 0.14) ** 2 + ((v - 0.56) / 0.17) ** 2))
    eyes = np.exp(-(((np.abs(u - 0.5) - 0.055) / 0.025) ** 2 + ((v - 0.6) / 0.02) ** 2))
    img = 0.15 + 0.45 * face - 0.4 * eyes + 0.1 * noise(h, w, 30, 112, 2)
    base = np.where(photo[..., None], np.clip(img, 0, 1)[..., None] * C(0.9, 0.86, 0.8), base)
    base *= (0.75 + 0.3 * noise(h, w, 5, 113, 3))[..., None]
    return base, None, None


def blood(kind, n=512, seed=0):
    """Blood decals with alpha: splat, smear (drag), hand(print), drip."""
    yy, xx = np.mgrid[0:n, 0:n]
    u, v = (xx + 0.5) / n - 0.5, (yy + 0.5) / n - 0.5
    rng = np.random.default_rng(seed + 120)
    nz = noise(n, n, 18, seed + 121, 3)
    if kind == 'splat':
        r = np.sqrt(u * u + v * v)
        a = np.arctan2(v, u)
        edge = 0.22 + 0.06 * np.sin(a * 7 + 1) + 0.04 * np.sin(a * 13) + 0.08 * (nz - 0.5)
        cov = smooth(edge + 0.01, edge - 0.01, r)
        for _ in range(40):
            ang, dist = rng.uniform(0, 2 * np.pi), rng.uniform(0.24, 0.46)
            rad = rng.uniform(0.005, 0.022) * (1.2 - dist)
            cx, cy = np.cos(ang) * dist, np.sin(ang) * dist
            cov = np.maximum(cov, smooth(rad, rad * 0.6, np.sqrt((u - cx) ** 2 + (v - cy) ** 2)))
    elif kind == 'smear':
        band = np.abs(v + 0.06 * np.sin(u * 7) + 0.05 * (nz - 0.5)) < (0.16 + 0.05 * (nz - 0.5)) * smooth(0.5, 0.15, u + 0.05)
        cov = band * smooth(-0.5, -0.4, u) * (0.45 + 0.55 * streaks(n, n, 40, seed + 122).T)
    elif kind == 'hand':
        def blob(cx, cy, rx, ry, ang=0.0):
            ca, sa = np.cos(ang), np.sin(ang)
            x, y = (u - cx) * ca + (v - cy) * sa, -(u - cx) * sa + (v - cy) * ca
            return smooth(1.05, 0.9, np.sqrt((x / rx) ** 2 + (y / ry) ** 2))
        cov = blob(0.0, -0.12, 0.17, 0.2)
        for cx, ang, L in ((-0.13, 0.25, 0.15), (-0.045, 0.06, 0.19), (0.045, -0.04, 0.2), (0.125, -0.2, 0.16)):
            cov = np.maximum(cov, blob(cx + np.sin(ang) * L * 0.5, 0.1 + L * 0.5, 0.036, L * 0.55, ang))
        cov = np.maximum(cov, blob(-0.2, -0.05, 0.04, 0.12, 0.9))
        cov *= smooth(0.25, 0.55, nz + 0.2)
    else:  # drip
        cov = np.zeros((n, n))
        top = 0.3
        cov += smooth(top - 0.04, top, v) * smooth(top + 0.12, top + 0.06, v) * smooth(0.45, 0.4, np.abs(u))
        for _ in range(14):
            cx, L = rng.uniform(-0.4, 0.4), rng.uniform(0.15, 0.75)
            wdt = rng.uniform(0.006, 0.02)
            run = (np.abs(u - cx) < wdt * (1 - 0.4 * (top - v) / L)) & (v < top) & (v > top - L)
            tip = smooth(wdt * 1.6, wdt * 0.8, np.sqrt((u - cx) ** 2 + ((v - (top - L)) * 0.8) ** 2))
            cov = np.maximum(cov, np.maximum(run * 1.0, tip))
    cov = np.clip(cov, 0, 1)
    dark = smooth(0.2, 0.9, cov) * (0.6 + 0.4 * nz)
    rgb = lerp(C(0.42, 0.03, 0.03), C(0.16, 0.0, 0.0), dark)
    return rgb, np.clip(cov * 1.4, 0, 1) * 0.97, None


def porcelain(n=512):
    base = C(0.86, 0.86, 0.82) * (0.88 + 0.12 * noise(n, n, 6, 131, 3))[..., None]
    base = lerp(base, C(0.55, 0.45, 0.25), smooth(0.7, 0.95, noise(n, n, 8, 132, 4)) * 0.5)
    return base, None, None


def concrete(n=512, seed=141):
    base = C(0.4, 0.39, 0.37) * (0.7 + 0.4 * noise(n, n, 8, seed, 5))[..., None]
    base *= (0.85 + 0.2 * noise(n, n, 150, seed + 1, 2))[..., None]
    crack = np.abs(noise(n, n, 6, seed + 2, 3) - 0.5) < 0.005
    base = np.where(crack[..., None], base * 0.4, base)
    return base, None, 0.6 + 0.4 * noise(n, n, 150, seed + 1, 2) - crack * 0.5


def plank(n=512):
    yy, xx = np.mgrid[0:n, 0:n]
    grain = streaks(n, n, 70, 151).T
    base = C(0.42, 0.36, 0.28) * (0.65 + 0.45 * grain)[..., None] * (0.8 + 0.3 * noise(n, n, 3, 152))[..., None]
    gap = (yy % (n // 4)) < 3
    base = np.where(gap[..., None], C(0.05, 0.04, 0.03), base)
    return base, None, 1 - gap * 0.8


def outside(n=512):
    g = noise(n, n, 10, 161, 5)
    base = lerp(C(0.07, 0.07, 0.05), C(0.17, 0.16, 0.1), g) * (0.8 + 0.3 * noise(n, n, 120, 162, 2))[..., None]
    return base, None, None


def fence(n=256):
    yy, xx = np.mgrid[0:n, 0:n]
    p = 32.0
    a = np.abs(((xx + yy) % p) - p / 2) > p / 2 - 2
    b = np.abs(((xx - yy) % p) - p / 2) > p / 2 - 2
    wire = (a | b) * 1.0
    return C(0.5, 0.5, 0.48) * np.ones((n, n, 1)), wire, None


def clock_face(n=256):
    yy, xx = np.mgrid[0:n, 0:n]
    u, v = (xx + 0.5) / n - 0.5, (yy + 0.5) / n - 0.5
    r, a = np.sqrt(u * u + v * v), np.arctan2(v, u)
    base = C(0.85, 0.83, 0.76) * np.ones((n, n, 1))
    tick = (np.abs(((a / (2 * np.pi) * 12) % 1.0) - 0.5) > 0.47) & (r > 0.37) & (r < 0.45)
    base = np.where(tick[..., None], C(0.05, 0.05, 0.05), base)
    base = lerp(base, C(0.45, 0.38, 0.25), smooth(0.3, 0.5, r) * 0.4 * noise(n, n, 6, 171))
    return base, None, None


def rust(n=256):
    base = lerp(C(0.22, 0.12, 0.06), C(0.45, 0.25, 0.1), noise(n, n, 30, 181, 3))
    return base, None, noise(n, n, 60, 182, 2)


def metal(n=512):
    base = C(0.47, 0.48, 0.49) * (0.75 + 0.3 * noise(n, n, 4, 191, 3))[..., None]
    base *= (0.9 + 0.12 * streaks(n, n, 200, 192))[..., None]
    base += scratches(n, n, 193, 100, 0.2)[..., None]
    return np.clip(base, 0, 1), None, None


def normal_from_height(h, strength):
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 0.5
    dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * 0.5
    nx, ny, nz = -dx * strength, -dy * strength, np.ones_like(h)
    L = np.sqrt(nx * nx + ny * ny + nz * nz)
    return np.dstack([nx / L * 0.5 + 0.5, ny / L * 0.5 + 0.5, nz / L * 0.5 + 0.5])


# name: (function, normal strength or 0)
TEXTURES = {
    "FloorHall": (floor_hall, 6.0), "FloorBath": (floor_bath, 5.0), "WallHall": (wall_hall, 3.0),
    "WallClass": (wall_class, 4.0), "WallBath": (wall_bath, 5.0), "Ceiling": (ceiling, 3.0),
    "WoodLight": (lambda: wood(512, C(0.6, 0.45, 0.28), 51), 2.0), "WoodDark": (lambda: wood(512, C(0.3, 0.18, 0.1), 55, True), 2.0),
    "LockerMetal": (painted_metal, 2.0), "LockerDoor": (locker_door, 6.0), "Chalkboard": (chalkboard, 0),
    "Cork": (cork, 3.0), "Paper": (paper, 0), "Poster": (poster, 0),
    "BloodSplat": (lambda: blood('splat', 512, 1), 0), "BloodSmear": (lambda: blood('smear', 512, 2), 0),
    "BloodHand": (lambda: blood('hand', 512, 3), 0), "BloodDrip": (lambda: blood('drip', 512, 4), 0),
    "Porcelain": (porcelain, 0), "Concrete": (concrete, 3.0), "Plank": (plank, 3.0), "Outside": (outside, 0),
    "Fence": (fence, 0), "ClockFace": (clock_face, 0), "Rust": (rust, 2.0), "Metal": (metal, 0),
}
