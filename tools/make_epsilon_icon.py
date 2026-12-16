"""Draws the Epsilon mark, the sign of the Epsilon model family (not the app's ρ).

A black-glaze tile with a clay lunate epsilon (ϵ, the round form on old Greek coins and pots) whose middle bar
points at a cream dot: the next character, which is what the models predict. Same red-figure colours as the app.

Usage: python3 tools/make_epsilon_icon.py
Writes docs/images/epsilon.svg and docs/images/epsilon.png (512 px), plus docs/images/epsilon-banner.png
"""
import numpy as np
from PIL import Image, ImageDraw, ImageFont

INK, CLAY, CREAM = (31, 26, 23), (226, 112, 58), (244, 233, 218)

# The mark on a unit square (y down).
TILE_R = 0.22                      # corner radius of the tile
C, R, W = (0.50, 0.50), 0.235, 0.105   # the ϵ: arc centre, radius, stroke width
OPEN = 48                          # half the opening on the right, in degrees
BAR = (0.315, 0.585)               # the middle bar, from x to x
DOT = (0.775, 0.50, 0.062)         # the next character: centre and radius

def _tile(x, y):
    q = np.maximum(np.abs(x - 0.5) - (0.5 - TILE_R), 0), np.maximum(np.abs(y - 0.5) - (0.5 - TILE_R), 0)
    return np.hypot(*q) <= TILE_R

def _letter(x, y):
    dx, dy = x - C[0], y - C[1]
    ang = np.degrees(np.arctan2(dy, dx))
    ring = (np.abs(np.hypot(dx, dy) - R) <= W / 2) & (np.abs(ang) >= OPEN)
    caps = np.zeros_like(ring)
    for a in (OPEN, -OPEN):            # round ends of the arc
        cx, cy = C[0] + R * np.cos(np.radians(a)), C[1] + R * np.sin(np.radians(a))
        caps |= np.hypot(x - cx, y - cy) <= W / 2
    bx = np.clip(x, *BAR)              # the bar as a capsule
    bar = np.hypot(x - bx, y - C[1]) <= W / 2
    return ring | caps | bar

def _dot(x, y):
    return np.hypot(x - DOT[0], y - DOT[1]) <= DOT[2]

def render(size, ss=6):
    n = size * ss
    c = (np.arange(n) + 0.5) / n
    x, y = np.meshgrid(c, c)
    img = np.zeros((n, n, 4))
    for mask, col in ((_tile(x, y), INK), (_letter(x, y), CLAY), (_dot(x, y), CREAM)):
        img[mask] = (*col, 255)
    img = img.reshape(size, ss, size, ss, 4).mean(axis=(1, 3))
    rgb = img[..., :3] * 255 / np.maximum(img[..., 3:], 1e-6)   # edges: undo the averaging with transparent pixels
    out = np.dstack([np.clip(rgb, 0, 255), img[..., 3]])
    return Image.fromarray(out.round().astype(np.uint8), "RGBA")

def svg():
    s = 512
    p = lambda v: round(v * s, 2)
    a0, a1 = np.radians(OPEN), np.radians(-OPEN)
    x0, y0 = C[0] + R * np.cos(a0), C[1] + R * np.sin(a0)
    x1, y1 = C[0] + R * np.cos(a1), C[1] + R * np.sin(a1)
    clay = "#%02X%02X%02X" % CLAY
    return f'''<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {s} {s}" width="{s}" height="{s}">
  <title>Epsilon</title>
  <rect width="{s}" height="{s}" rx="{p(TILE_R)}" fill="#{'%02X%02X%02X' % INK}"/>
  <path d="M {p(x0)} {p(y0)} A {p(R)} {p(R)} 0 1 1 {p(x1)} {p(y1)}" fill="none" stroke="{clay}" stroke-width="{p(W)}" stroke-linecap="round"/>
  <line x1="{p(BAR[0])}" y1="{p(C[1])}" x2="{p(BAR[1])}" y2="{p(C[1])}" stroke="{clay}" stroke-width="{p(W)}" stroke-linecap="round"/>
  <circle cx="{p(DOT[0])}" cy="{p(DOT[1])}" r="{p(DOT[2])}" fill="#{'%02X%02X%02X' % CREAM}"/>
</svg>
'''

def banner(mark):
    """A wide header for model pages: the mark and the family name on black glaze."""
    w, h = 1600, 400
    img = Image.new("RGB", (w, h), INK)
    m = mark.resize((260, 260), Image.LANCZOS)
    img.paste(m, (110, 70), m)
    d = ImageDraw.Draw(img)
    def font(size, bold=True):
        for f in (["/usr/share/fonts/truetype/noto/NotoSans-Bold.ttf", "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf"] if bold
                  else ["/usr/share/fonts/truetype/noto/NotoSans-Regular.ttf", "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"]):
            try: return ImageFont.truetype(f, size)
            except OSError: pass
        return ImageFont.load_default()
    d.text((430, 82), "Epsilon", font=font(120), fill=CREAM)
    sub, size = "Tiny Greek + English language models that run on any CPU", 42
    while d.textlength(sub, font=font(size, False)) > w - 436 - 90: size -= 1   # always fits
    d.text((436, 270), sub, font=font(size, False), fill=(176, 166, 158))
    return img

if __name__ == "__main__":
    big = render(512)
    big.save("docs/images/epsilon.png")
    open("docs/images/epsilon.svg", "w").write(svg())
    banner(render(520)).save("docs/images/epsilon-banner.png")
    for s in (16, 32, 64):   # check it still reads small
        render(s).resize((s * 4, s * 4), Image.NEAREST).save(f"/tmp/epsilon_{s}.png")
    print("written")
