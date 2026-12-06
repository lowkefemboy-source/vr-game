"""Procedural textures for the Big Forest (numpy). Same conventions as school_tex: arrays are [row, col] with
row 0 at the bottom (= UV v 0), values 0..1; each generator returns (rgb, alpha or None, height or None).
Looked at reference photos of old-growth forest: red-brown leaf and needle litter, thick moss caps,
deeply furrowed redwood bark, plated fir bark, smooth grey beech bark, lichen-spotted granite."""
import numpy as np
from school_tex import C, lerp, smooth, noise, normal_from_height, blood


def stretched(h, w, cy, cx, seed, octaves=4):
    """Noise with cy cycles down and cx across (fibres / grain)."""
    n = noise(64, w, cx, seed, octaves)
    rows = np.linspace(0, 64 * cy / max(cy, 1), h, endpoint=False) % 64
    i0 = np.floor(rows).astype(int)
    f = (rows - i0)[:, None]
    return n[i0] * (1 - f) + n[(i0 + 1) % 64] * f


def ellipses(h, w, rng, count, rmin, rmax, elong, pointed=True, wrap=True):
    """Random overlapping leaf shapes, later ones on top. Returns (id map, edge 0..1, along-leaf u, height)."""
    ids = np.full((h, w), -1, dtype=np.int32)
    edge = np.zeros((h, w))
    along = np.zeros((h, w))
    height = np.zeros((h, w))
    for i in range(count):
        cy, cx = rng.uniform(0, h), rng.uniform(0, w)
        a = rng.uniform(rmin, rmax)
        b = a / elong
        th = rng.uniform(0, np.pi)
        R = int(a) + 2
        yy, xx = np.mgrid[int(cy) - R:int(cy) + R + 1, int(cx) - R:int(cx) + R + 1]
        dy, dx = yy - cy, xx - cx
        u = (dx * np.cos(th) + dy * np.sin(th)) / a
        v = (-dx * np.sin(th) + dy * np.cos(th)) / b
        if pointed:                                    # narrower toward both tips
            v = v / np.sqrt(np.clip(1 - u * u, 0.02, 1))
        d = u * u + v * v
        inside = (d < 1) & (np.abs(u) < 1)
        if wrap:
            yi, xi = yy % h, xx % w
        else:
            ok = (yy >= 0) & (yy < h) & (xx >= 0) & (xx < w)
            inside &= ok
            yi, xi = np.clip(yy, 0, h - 1), np.clip(xx, 0, w - 1)
        ys, xs = yi[inside], xi[inside]
        ids[ys, xs] = i
        edge[ys, xs] = np.sqrt(np.clip(d[inside], 0, 1))
        along[ys, xs] = u[inside]
        height[ys, xs] = 0.4 + 0.6 * np.sqrt(np.clip(1 - d[inside], 0, 1)) + 0.002 * i
    return ids, edge, along, height


def strokes(h, w, rng, count, lmin, lmax, width, wrap=True, angle=None, jitter=np.pi):
    """Thin straight strokes (needles, twigs, grass). Returns (coverage, id map, along-stroke t)."""
    cov = np.zeros((h, w))
    ids = np.full((h, w), -1, dtype=np.int32)
    tmap = np.zeros((h, w))
    for i in range(count):
        y, x = rng.uniform(0, h), rng.uniform(0, w)
        a = rng.uniform(0, np.pi) if angle is None else angle + rng.uniform(-jitter, jitter)
        L = rng.uniform(lmin, lmax)
        n = max(2, int(L * 1.5))
        t = np.linspace(0, 1, n)
        ys = y + np.sin(a) * t * L
        xs = x + np.cos(a) * t * L
        for oy in range(-int(width), int(width) + 1):
            for ox in range(-int(width), int(width) + 1):
                if ox * ox + oy * oy > width * width + 0.5:
                    continue
                yi = np.round(ys + oy).astype(int)
                xi = np.round(xs + ox).astype(int)
                if wrap:
                    yi, xi = yi % h, xi % w
                else:
                    ok = (yi >= 0) & (yi < h) & (xi >= 0) & (xi < w)
                    yi, xi, tt = yi[ok], xi[ok], t[ok]
                    cov[yi, xi] = 1
                    ids[yi, xi] = i
                    tmap[yi, xi] = tt
                    continue
                cov[yi, xi] = 1
                ids[yi, xi] = i
                tmap[yi, xi] = t
    return cov, ids, tmap


def palette_pick(ids, cols, rng):
    pal = np.array(cols)
    pick = rng.integers(0, len(cols), size=ids.max() + 2)
    var = rng.uniform(0.75, 1.15, size=ids.max() + 2)
    return pal[pick[ids]] * var[ids][..., None]


# ------------------------------------------------------------------ ground
def ground(n=1024):
    """Forest floor (texture = 4 m): dark soil under red-brown and tan leaf litter, fir needles, twigs."""
    rng = np.random.default_rng(7)
    soil = C(0.15, 0.1, 0.065) * (0.7 + 0.5 * noise(n, n, 10, 71, 5))[..., None]
    rgb = soil.copy()
    h = 0.2 * noise(n, n, 16, 72, 4)
    ids, edge, along, lh = ellipses(n, n, rng, 2200, 9, 22, 1.9)
    leaf = ids >= 0
    cols = palette_pick(ids, [(0.42, 0.19, 0.09), (0.55, 0.29, 0.11), (0.6, 0.45, 0.27), (0.3, 0.15, 0.08),
                              (0.48, 0.36, 0.18), (0.36, 0.25, 0.14), (0.5, 0.22, 0.1)], rng)
    shade = (1 - 0.35 * edge ** 4) * (1 - 0.25 * np.exp(-((edge * np.sin(np.arccos(np.clip(along, -1, 1)))) / 0.08) ** 2))
    rgb[leaf] = (cols * shade[..., None])[leaf]
    h = np.where(leaf, 0.35 + 0.4 * lh, h)
    cov, nid, _ = strokes(n, n, rng, 2600, 18, 40, 0.6)
    nc = palette_pick(nid, [(0.46, 0.25, 0.11), (0.35, 0.18, 0.08), (0.55, 0.36, 0.17)], rng)
    rgb[cov > 0] = nc[cov > 0]
    h = np.where(cov > 0, h + 0.25, h)
    cov, _, _ = strokes(n, n, rng, 45, 60, 160, 1.8)
    rgb[cov > 0] = C(0.2, 0.15, 0.11)
    h = np.where(cov > 0, h + 0.45, h)
    moss = smooth(0.72, 0.8, noise(n, n, 6, 73, 4))
    rgb = lerp(rgb, C(0.2, 0.33, 0.08) * (0.7 + 0.5 * noise(n, n, 60, 74, 2))[..., None], moss * 0.85)
    rgb *= (0.8 + 0.3 * noise(n, n, 5, 75, 3))[..., None]
    return np.clip(rgb, 0, 1), None, np.clip(h + 0.3 * moss, 0, 1.5)


def moss_ground(n=1024):
    """Moss carpet (texture = 3 m): clumpy cushions in yellow-green and deep green, darker gaps."""
    clumps = noise(n, n, 22, 81, 4)
    fine = noise(n, n, 150, 82, 2)
    deep, bright = C(0.08, 0.18, 0.04), C(0.36, 0.52, 0.1)
    rgb = lerp(deep, bright, np.clip(clumps * 0.9 + fine * 0.35 - 0.15, 0, 1))
    rgb = lerp(rgb, C(0.45, 0.5, 0.2), smooth(0.8, 0.95, fine) * 0.4)
    gaps = smooth(0.32, 0.22, clumps)
    rgb = lerp(rgb, C(0.12, 0.09, 0.05), gaps * 0.7)
    return np.clip(rgb, 0, 1), None, clumps * 0.8 + fine * 0.2


def rock(n=512):
    """Weathered granite with dark cracks and lichen spots."""
    base = C(0.42, 0.42, 0.4) * (0.7 + 0.45 * noise(n, n, 6, 91, 5))[..., None]
    speck = noise(n, n, 120, 92, 2)
    base = lerp(base, C(0.62, 0.6, 0.56), smooth(0.7, 0.9, speck) * 0.5)
    base = lerp(base, C(0.2, 0.2, 0.19), smooth(0.35, 0.15, speck) * 0.4)
    crack = np.abs(noise(n, n, 5, 93, 4) - 0.5)
    cr = smooth(0.03, 0.0, crack)
    base *= (1 - 0.6 * cr)[..., None]
    lich = smooth(0.74, 0.8, noise(n, n, 14, 94, 3))
    base = lerp(base, C(0.55, 0.6, 0.45), lich * 0.8)
    orange = smooth(0.85, 0.9, noise(n, n, 30, 95, 3))
    base = lerp(base, C(0.7, 0.42, 0.12), orange * 0.7)
    height = noise(n, n, 6, 91, 5) * 0.6 + speck * 0.2 - cr * 0.5 + lich * 0.1
    return np.clip(base, 0, 1), None, height


def path(n=512):
    """Packed dirt path with pebbles and a few dead leaves (texture = 3 m)."""
    rng = np.random.default_rng(11)
    rgb = C(0.33, 0.24, 0.16) * (0.75 + 0.4 * noise(n, n, 8, 101, 5))[..., None]
    h = 0.3 * noise(n, n, 12, 102, 4)
    ids, edge, _, ph = ellipses(n, n, rng, 450, 3, 9, 1.4, pointed=False)
    peb = ids >= 0
    pc = palette_pick(ids, [(0.45, 0.43, 0.4), (0.35, 0.33, 0.31), (0.55, 0.5, 0.44)], rng)
    rgb[peb] = (pc * (1 - 0.4 * edge ** 3)[..., None])[peb]
    h = np.where(peb, 0.3 + 0.5 * ph, h)
    ids, edge, _, lh = ellipses(n, n, rng, 70, 8, 16, 1.9)
    lc = palette_pick(ids, [(0.45, 0.22, 0.1), (0.3, 0.17, 0.09)], rng)
    rgb[ids >= 0] = lc[ids >= 0]
    return np.clip(rgb, 0, 1), None, h


# ------------------------------------------------------------------ bark / wood / moss
def bark_red(w=512, h=1024):
    """Redwood-style bark (texture = 1.6 m wide x 3.2 m tall): deep vertical fibrous furrows, red-brown
    with grey weathered ridge tops."""
    warp = stretched(h, w, 3, 3, 111, 3) - 0.5
    xx = np.arange(w)[None, :] / w
    x2 = xx + warp * 0.025 + (stretched(h, w, 6, 24, 112, 2) - 0.5) * 0.012
    ridges = np.abs(np.sin(x2 * np.pi * 14 + 1.2 * (stretched(h, w, 1, 7, 113, 3) - 0.5)))
    ridges = ridges ** 0.55
    fib = stretched(h, w, 4, 90, 114, 3)
    height = ridges * 0.7 + fib * 0.3
    deep, mid, top = C(0.09, 0.045, 0.03), C(0.38, 0.18, 0.1), C(0.56, 0.47, 0.42)
    rgb = lerp(deep, mid, smooth(0.1, 0.55, height))
    rgb = lerp(rgb, top, smooth(0.78, 0.98, height) * (0.4 + 0.6 * noise(h, w, 6, 115, 3)))
    rgb *= (0.85 + 0.25 * noise(h, w, 9, 116, 3))[..., None]
    return np.clip(rgb, 0, 1), None, height


def bark_fir(n=512):
    """Fir bark (texture = 1.2 m): dark scaly plates split by deep cracks."""
    cells = stretched(n, n, 6, 10, 121, 4)
    crack = np.abs(cells - 0.5)
    cr = smooth(0.06, 0.0, crack) + smooth(0.04, 0.0, np.abs(stretched(n, n, 10, 18, 122, 3) - 0.5)) * 0.7
    plate = noise(n, n, 16, 123, 3)
    rgb = lerp(C(0.25, 0.2, 0.16), C(0.42, 0.35, 0.29), plate)
    rgb = lerp(rgb, C(0.5, 0.47, 0.44), smooth(0.75, 0.95, noise(n, n, 40, 124, 2)) * 0.35)
    rgb *= (1 - 0.75 * np.clip(cr, 0, 1))[..., None]
    return np.clip(rgb, 0, 1), None, plate * 0.4 + (1 - np.clip(cr, 0, 1)) * 0.6


def bark_gray(n=512):
    """Beech / dead snag bark (texture = 1.5 m): smooth grey with mottling, lichen and lenticels."""
    rgb = C(0.5, 0.5, 0.47) * (0.8 + 0.3 * noise(n, n, 5, 131, 4))[..., None]
    lich = smooth(0.68, 0.76, noise(n, n, 10, 132, 4))
    rgb = lerp(rgb, C(0.52, 0.6, 0.42), lich * 0.45)
    rng = np.random.default_rng(13)
    cov, _, _ = strokes(n, n, rng, 220, 6, 14, 0.7, angle=0.0, jitter=0.15)
    rgb[cov > 0] *= 0.55
    dark = smooth(0.3, 0.15, noise(n, n, 3, 133, 3))
    rgb = lerp(rgb, C(0.3, 0.3, 0.28), dark * 0.3)
    return np.clip(rgb, 0, 1), None, noise(n, n, 20, 134, 3) * 0.3 + lich * 0.2 - cov * 0.2


def moss(n=512):
    """Thick moss for logs, rocks and trunk bases (texture = 1 m): lush cushions, bright tips."""
    cl = noise(n, n, 14, 141, 4)
    fine = noise(n, n, 110, 142, 2)
    rgb = lerp(C(0.1, 0.22, 0.04), C(0.38, 0.58, 0.08), np.clip(cl * 0.8 + fine * 0.45 - 0.1, 0, 1))
    rgb = lerp(rgb, C(0.6, 0.68, 0.22), smooth(0.85, 0.97, fine) * 0.5)
    rgb *= (0.85 + 0.2 * noise(n, n, 4, 143, 3))[..., None]
    return np.clip(rgb, 0, 1), None, cl * 0.7 + fine * 0.3


def dead_wood(n=512):
    """Weathered grey wood along the grain (v), with splits (log ends, broken tops, bare snags)."""
    grain = stretched(n, n, 2, 60, 151, 3)
    rgb = lerp(C(0.36, 0.32, 0.27), C(0.6, 0.55, 0.47), grain)
    split = smooth(0.025, 0.0, np.abs(stretched(n, n, 1, 9, 152, 3) - 0.5))
    rgb *= (1 - 0.7 * split)[..., None]
    rgb = lerp(rgb, C(0.25, 0.2, 0.15), smooth(0.25, 0.1, noise(n, n, 4, 153, 3)) * 0.6)
    return np.clip(rgb, 0, 1), None, grain * 0.6 - split * 0.5


def planks(n=512):
    """Old grey-brown boards (texture = 2 m, boards 20 cm along u) with gaps, knots and rusty nails."""
    yy, xx = np.mgrid[0:n, 0:n]
    board = (yy * 10 // n)
    gap = smooth(2.5, 0.0, np.minimum(yy % (n // 10), n // 10 - yy % (n // 10)))
    grain = stretched(n, n, 30, 3, 161, 3).T
    rng = np.random.default_rng(16)
    tone = rng.uniform(0.75, 1.1, size=11)[board]
    rgb = lerp(C(0.3, 0.25, 0.2), C(0.52, 0.45, 0.36), grain) * tone[..., None]
    rgb = lerp(rgb, C(0.22, 0.28, 0.12), smooth(0.7, 0.85, noise(n, n, 6, 162, 3)) * 0.5)
    rgb *= (1 - 0.8 * gap)[..., None]
    for _ in range(40):
        cy, cx = rng.integers(0, n), rng.integers(0, n)
        rgb[max(cy - 2, 0):cy + 2, max(cx - 2, 0):cx + 2] = C(0.35, 0.16, 0.06)
    return np.clip(rgb, 0, 1), None, grain * 0.4 - gap * 0.6


# ------------------------------------------------------------------ foliage cards (alpha)
def needles(n=512):
    """Fir spray card: a twig from u 0 to 1 along the middle with side twigs, all covered in short needles."""
    rng = np.random.default_rng(21)
    cov = np.zeros((n, n))
    tone = np.zeros((n, n))
    twigs = [(0.02 * n, 0.5 * n, 0.0, 0.95 * n)]
    for k in range(11):
        x0 = (0.08 + 0.075 * k) * n
        side = 1 if k % 2 == 0 else -1
        twigs.append((x0, 0.5 * n, side * rng.uniform(0.55, 0.9), (0.44 - 0.03 * k) * n))
    for (x0, y0, a, L) in twigs:
        steps = int(L)
        for s in range(0, steps, 2):
            px = x0 + np.cos(a) * s
            py = y0 + np.sin(a) * s
            for side in (-1, 1):
                na = a + side * rng.uniform(0.7, 1.1)
                nl = rng.uniform(16, 28) * (1 - 0.4 * s / max(steps, 1))
                t = np.linspace(0, 1, int(nl * 1.5) + 2)
                xs = np.round(px + np.cos(na) * t * nl).astype(int)
                ys = np.round(py + np.sin(na) * t * nl).astype(int)
                ok = (xs >= 0) & (xs < n) & (ys >= 0) & (ys < n)
                cov[ys[ok], xs[ok]] = 1
                tone[ys[ok], xs[ok]] = np.maximum(tone[ys[ok], xs[ok]], t[ok])
                ys2 = np.clip(ys + 1, 0, n - 1)
                cov[ys2[ok], xs[ok]] = 1
            for o in (-1, 0, 1):
                yi, xi = int(py + o), int(px)
                if 0 <= yi < n and 0 <= xi < n:
                    cov[yi, xi] = 1
                    tone[yi, xi] = -1
    rgb = lerp(C(0.05, 0.14, 0.06), C(0.2, 0.34, 0.13), np.clip(tone, 0, 1))
    rgb[tone < 0] = C(0.25, 0.16, 0.1)
    rgb *= (0.8 + 0.35 * noise(n, n, 8, 211, 3))[..., None]
    return np.clip(rgb, 0, 1), cov, None


def leaves(n=512):
    """Broadleaf cluster card: overlapping pointed leaves in a rough disc, some yellowing."""
    rng = np.random.default_rng(22)
    ids, edge, along, _ = ellipses(n, n, rng, 260, 22, 46, 2.2, wrap=False)
    yy, xx = np.mgrid[0:n, 0:n]
    r = np.sqrt((yy - n / 2) ** 2 + (xx - n / 2) ** 2) / (n / 2)
    keep = (ids >= 0) & (r < 0.96 - 0.25 * noise(n, n, 3, 221, 2))
    cols = palette_pick(ids, [(0.17, 0.33, 0.07), (0.25, 0.42, 0.09), (0.12, 0.26, 0.06), (0.33, 0.45, 0.1),
                              (0.5, 0.48, 0.14)], rng)
    vein = np.exp(-((edge * np.sqrt(np.clip(1 - along ** 2, 0, 1))) / 0.06) ** 2)
    rgb = cols * (1 - 0.3 * edge ** 3)[..., None] * (1 - 0.25 * vein)[..., None]
    return np.clip(rgb, 0, 1), keep.astype(float), None


def fern(w=512, h=256):
    """Fern frond card: rachis along u (0 base, 1 tip) at v 0.5, toothed leaflets getting shorter to the tip."""
    rgb = np.zeros((h, w, 3))
    cov = np.zeros((h, w))
    rng = np.random.default_rng(23)
    yy, xx = np.mgrid[0:h, 0:w]
    mid = h / 2
    for k in range(26):
        u = 0.06 + k * 0.034
        x0 = u * w
        L = (0.44 * h) * (1 - u) ** 0.8
        for side in (-1, 1):
            a = side * (np.pi / 2 - 0.6)
            cx = x0 + np.cos(a) * L * 0.5
            cy = mid + np.sin(a) * L * 0.5
            du = ((xx - cx) * np.cos(a) + (yy - cy) * np.sin(a)) / (L * 0.5 + 1e-6)
            dv = (-(xx - cx) * np.sin(a) + (yy - cy) * np.cos(a)) / (L * 0.075 + 1e-6)
            tooth = 1 + 0.25 * np.sin((du + 1) * 9)
            inside = (du * du + (dv / tooth) ** 2 / np.clip(1 - du * du, 0.05, 1) < 1)
            cov[inside] = 1
            rgb[inside] = lerp(C(0.1, 0.3, 0.06), C(0.3, 0.52, 0.12), np.clip(0.6 - 0.4 * du[inside] + rng.uniform(-0.1, 0.1), 0, 1))
    stem = (np.abs(yy - mid) < 2.2) & (xx < 0.98 * w)
    cov[stem] = 1
    rgb[stem] = C(0.2, 0.3, 0.08)
    rgb *= (0.85 + 0.25 * noise(h, w, 6, 231, 2))[..., None]
    return np.clip(rgb, 0, 1), cov, None


def grass(n=256):
    """Grass tuft card: tapering, slightly bent blades rising from the bottom edge."""
    rng = np.random.default_rng(24)
    cov = np.zeros((n, n))
    rgb = np.zeros((n, n, 3))
    for _ in range(26):
        x0 = rng.uniform(0.15, 0.85) * n
        L = rng.uniform(0.5, 0.95) * n
        bend = rng.uniform(-0.25, 0.25) * n
        col = lerp(C(0.15, 0.3, 0.06), C(0.5, 0.55, 0.2), rng.uniform(0, 1))
        for s in range(int(L)):
            t = s / L
            x = x0 + bend * t * t
            half = max(0.6, 3.2 * (1 - t))
            xs = np.arange(int(x - half), int(x + half) + 1)
            xs = xs[(xs >= 0) & (xs < n)]
            cov[s, xs] = 1
            rgb[s, xs] = col * (0.6 + 0.5 * t)
    return np.clip(rgb, 0, 1), cov, None


def tent(n=512):
    """Old olive canvas: weave, mud, mould and a few dark blood stains."""
    yy, xx = np.mgrid[0:n, 0:n]
    weave = 0.5 + 0.25 * np.sin(xx * 1.6) * np.sin(yy * 1.6)
    rgb = C(0.3, 0.31, 0.17) * (0.85 + 0.15 * weave)[..., None] * (0.8 + 0.3 * noise(n, n, 6, 241, 4))[..., None]
    rgb = lerp(rgb, C(0.18, 0.14, 0.09), smooth(0.6, 0.85, noise(n, n, 4, 242, 4)) * 0.7)
    stain = smooth(0.82, 0.9, noise(n, n, 9, 243, 3))
    rgb = lerp(rgb, C(0.22, 0.02, 0.02), stain * 0.85)
    return np.clip(rgb, 0, 1), None, weave * 0.2


def char(n=256):
    """Charcoal and ash (fire pit, burnt hollow)."""
    a = noise(n, n, 10, 251, 4)
    rgb = lerp(C(0.03, 0.03, 0.03), C(0.25, 0.24, 0.22), smooth(0.55, 0.85, a))
    return rgb, None, a


def shaft(w=64, h=256):
    """Soft vertical light beam for god rays: bright core, fading at the edges and both ends."""
    yy, xx = np.mgrid[0:h, 0:w]
    u = xx / (w - 1)
    v = yy / (h - 1)
    a = np.exp(-((u - 0.5) / 0.22) ** 2) * smooth(0.0, 0.25, v) * smooth(1.0, 0.6, v)
    a *= 0.75 + 0.25 * noise(h, w, 4, 261, 2)
    return np.ones((h, w, 3)), np.clip(a, 0, 1), None


TEXTURES = {
    "Ground": (ground, 0), "MossGround": (moss_ground, 0), "Path": (path, 0),
    "Rock": (rock, 4.0), "BarkRed": (bark_red, 7.0), "BarkFir": (bark_fir, 5.0), "BarkGray": (bark_gray, 2.0),
    "Moss": (moss, 4.0), "DeadWood": (dead_wood, 3.0), "Planks": (planks, 3.0),
    "Needles": (needles, 0), "Leaves": (leaves, 0), "Fern": (fern, 0), "Grass": (grass, 0),
    "Tent": (tent, 1.5), "Char": (char, 2.0), "Shaft": (shaft, 0),
    "Blood": (lambda: blood('splat', 512, 5), 0),
}
