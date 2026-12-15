"""Draws the Greek AI Flow mark: a black-glaze disc with a clay rim and a terracotta ρ (for ροή, "flow"),
in the colours of Greek red-figure pottery. The shapes are plain geometry, so the same drawing is used here
(exe icon, README images) and in the app (tray icon, src/GreekAIFlow.App/IconArt.cs).

Usage: python3 tools/make_icon.py
Writes src/GreekAIFlow.App/app.ico, docs/images/logo.svg, docs/images/icon.png
"""
import sys
import numpy as np
from PIL import Image

INK, CLAY, CREAM = (31, 26, 23), (226, 112, 58), (244, 233, 218)

# The mark on a unit square (y down). Keep in step with IconArt.cs.
DISC_R = 0.48
RIM_W = 0.045           # clay ring just inside the disc edge
BOWL = (0.555, 0.39)   # centre of the ρ's bowl
BOWL_R = 0.16
STROKE = 0.115
STEM_X = BOWL[0] - BOWL_R
# The stem leaves the bowl, runs down, then sweeps left like a wave: the tail that makes it a ρ (and a flow).
TAIL = [(STEM_X, BOWL[1]), (STEM_X, 0.585)] + [
    ((1 - t) ** 2 * STEM_X + 2 * (1 - t) * t * STEM_X + t * t * (STEM_X - 0.135),
     (1 - t) ** 2 * 0.585 + 2 * (1 - t) * t * 0.775 + t * t * 0.77) for t in [i / 12 for i in range(1, 13)]]

def coverage(size, ss=6):
    """Per-pixel coverage of the disc, the rim and the letter, supersampled."""
    n = size * ss
    c = (np.arange(n) + 0.5) / n
    x, y = np.meshgrid(c, c)
    d = np.hypot(x - 0.5, y - 0.5)
    disc = d <= DISC_R
    rim = disc & (d >= DISC_R - RIM_W)
    ring = np.abs(np.hypot(x - BOWL[0], y - BOWL[1]) - BOWL_R) <= STROKE / 2
    stem = np.zeros_like(x, dtype=bool)
    for (ax, ay), (bx, by) in zip(TAIL, TAIL[1:]):
        vx, vy = bx - ax, by - ay
        t = np.clip(((x - ax) * vx + (y - ay) * vy) / (vx * vx + vy * vy), 0, 1)
        stem |= np.hypot(x - ax - t * vx, y - ay - t * vy) <= STROKE / 2
    letter = (ring | stem) & disc
    pool = lambda m: m.reshape(size, ss, size, ss).mean(axis=(1, 3))
    return pool(disc), pool(rim & ~letter), pool(letter)

def render(size, bg=INK, fg=CLAY, rim=CLAY):
    disc, rim_c, letter = coverage(size)
    img = np.zeros((size, size, 4))
    rgb = np.array(bg, float) * (1 - letter - rim_c)[..., None] + np.array(fg, float) * letter[..., None] \
          + np.array(rim, float) * rim_c[..., None]
    cov = np.clip(disc, 0, 1)
    img[..., :3] = np.clip(rgb / np.maximum(disc, 1e-6)[..., None] * (disc > 0)[..., None], 0, 255)
    img[..., 3] = cov * 255
    return Image.fromarray(img.round().astype(np.uint8), "RGBA")

def svg():
    s = 256
    sw = STROKE * s
    return f"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {s} {s}" width="{s}" height="{s}">
  <title>Greek AI Flow</title>
  <circle cx="{s/2}" cy="{s/2}" r="{DISC_R*s:.1f}" fill="#1F1A17"/>
  <circle cx="{s/2}" cy="{s/2}" r="{(DISC_R-RIM_W/2)*s:.1f}" fill="none" stroke="#E2703A" stroke-width="{RIM_W*s:.1f}"/>
  <g fill="none" stroke="#E2703A" stroke-width="{sw:.1f}" stroke-linecap="round">
    <circle cx="{BOWL[0]*s:.1f}" cy="{BOWL[1]*s:.1f}" r="{BOWL_R*s:.1f}"/>
    <path d="M{STEM_X*s:.1f} {BOWL[1]*s:.1f} V{0.585*s:.1f} Q{STEM_X*s:.1f} {0.775*s:.1f} {(STEM_X-0.135)*s:.1f} {0.77*s:.1f}"/>
  </g>
</svg>
"""

if __name__ == "__main__":
    sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
    frames = [render(n) for n in sizes]
    frames[-1].save("src/GreekAIFlow.App/app.ico", sizes=[(n, n) for n in sizes], append_images=frames[:-1])
    render(256).save("docs/images/icon.png")
    open("docs/images/logo.svg", "w").write(svg())
    # A preview sheet: the states at tray sizes, on a light and a dark taskbar.
    sheet = Image.new("RGBA", (560, 200), (243, 243, 243, 255))
    dark = Image.new("RGBA", (560, 100), (32, 32, 32, 255))
    sheet.paste(dark, (0, 100))
    x = 12
    for n in (16, 20, 24, 32, 48, 64):
        for row, (bg, fg) in enumerate([(INK, CLAY), (INK, CLAY)]):
            pass
        for row in (0, 1):
            for k, (bg, fg, rim) in enumerate([(INK, CLAY, CLAY), ((107, 100, 96), (207, 200, 194), (150, 142, 137)), (INK, (138, 129, 124), (90, 82, 77))]):
                im = render(n, bg, fg, rim)
                sheet.alpha_composite(im, (x, 8 + row * 100 + k * (n + 4) if n <= 24 else 8 + row * 100))
                if n > 24: break
        x += n + 16
    if len(sys.argv) > 1:  # optional preview sheet: python3 tools/make_icon.py sheet.png
        sheet.resize((1120, 400), Image.NEAREST).save(sys.argv[1])
    print("wrote app.ico, logo.svg, icon.png")
