"""Draws the app icon (a blue rounded square with α) as a multi-size .ico for the Windows exe.

Usage: python3 tools/make_icon.py src/GreekAIFlow.App/app.ico
"""
import sys
from PIL import Image, ImageDraw, ImageFont

FONTS = ["/usr/share/fonts/opentype/inter/Inter-SemiBold.otf", "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf"]

def draw(size):
    scale = 4   # draw large, then shrink: smooth edges
    s = size * scale
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    inset = s * 0.03
    d.rounded_rectangle([inset, inset, s - inset, s - inset], radius=s * 0.22, fill=(37, 99, 235, 255))
    for path in FONTS:
        try:
            font = ImageFont.truetype(path, int(s * 0.74))
            break
        except OSError:
            continue
    box = d.textbbox((0, 0), "α", font=font)
    w, h = box[2] - box[0], box[3] - box[1]
    d.text(((s - w) / 2 - box[0], (s - h) / 2 - box[1] - s * 0.02), "α", font=font, fill=(255, 255, 255, 255))
    return img.resize((size, size), Image.LANCZOS)

sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
big = draw(256)
big.save(sys.argv[1], sizes=[(n, n) for n in sizes], append_images=[draw(n) for n in sizes[:-1]])
draw(256).save("docs/images/icon.png")
print("wrote", sys.argv[1])
