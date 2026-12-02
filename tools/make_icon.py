"""Draws the UI Vault icon: a gold vault door on a dark slate tile, with a green 'saved' arrow."""
import math
from PIL import Image, ImageDraw

S = 1024  # master size, downscaled per icon size


def lerp(a, b, t):
    return tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(len(a)))


def draw(size_hint):
    simple = size_hint <= 24
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)

    # Tile with a vertical gradient
    pad = 40
    tile = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    td = ImageDraw.Draw(tile)
    top, bot = (52, 60, 78, 255), (22, 25, 34, 255)
    for y in range(S):
        td.line([(0, y), (S, y)], fill=lerp(top, bot, y / S))
    mask = Image.new("L", (S, S), 0)
    ImageDraw.Draw(mask).rounded_rectangle([pad, pad, S - pad, S - pad], radius=200, fill=255)
    img.paste(tile, (0, 0), mask)
    d.rounded_rectangle([pad, pad, S - pad, S - pad], radius=200, outline=(10, 12, 16, 255), width=18)

    cx, cy = S // 2, S // 2 + 10
    gold_hi, gold, gold_dk = (255, 224, 130, 255), (232, 178, 58, 255), (150, 98, 22, 255)

    # Outer door ring
    R = 370
    d.ellipse([cx - R, cy - R, cx + R, cy + R], fill=gold_dk)
    d.ellipse([cx - R + 22, cy - R + 22, cx + R - 22, cy + R - 22], fill=gold)
    d.ellipse([cx - R + 70, cy - R + 70, cx + R - 70, cy + R - 70], fill=gold_dk)
    d.ellipse([cx - R + 86, cy - R + 86, cx + R - 86, cy + R - 86], fill=(40, 46, 60, 255))

    # Bolts around the ring
    if not simple:
        for i in range(12):
            a = math.radians(i * 30)
            bx, by = cx + math.cos(a) * (R - 46), cy + math.sin(a) * (R - 46)
            r = 17
            d.ellipse([bx - r, by - r, bx + r, by + r], fill=gold_hi)

    # Wheel spokes and hub
    spoke_w = 54 if simple else 38
    for i in range(3):
        a = math.radians(i * 60 + 15)
        dx, dy = math.cos(a) * 230, math.sin(a) * 230
        d.line([(cx - dx, cy - dy), (cx + dx, cy + dy)], fill=gold, width=spoke_w)
        if not simple:
            for sgn in (-1, 1):
                ex, ey = cx + sgn * dx, cy + sgn * dy
                d.ellipse([ex - 34, ey - 34, ex + 34, ey + 34], fill=gold_hi, outline=gold_dk, width=8)
    hub = 110 if simple else 92
    d.ellipse([cx - hub, cy - hub, cx + hub, cy + hub], fill=gold_hi, outline=gold_dk, width=14)
    d.ellipse([cx - 34, cy - 34, cx + 34, cy + 34], fill=gold_dk)

    # Green "saved" badge with a down arrow, bottom right
    bx, by, br = 770, 770, 175 if not simple else 200
    d.ellipse([bx - br - 14, by - br - 14, bx + br + 14, by + br + 14], fill=(14, 16, 22, 255))
    d.ellipse([bx - br, by - br, bx + br, by + br], fill=(64, 178, 98, 255))
    d.ellipse([bx - br + 16, by - br + 16, bx + br - 16, by + br - 16], fill=(52, 156, 82, 255))
    aw = 40 if not simple else 52
    d.line([(bx, by - 95), (bx, by + 40)], fill=(255, 255, 255, 255), width=aw)
    d.polygon([(bx - 85, by + 5), (bx + 85, by + 5), (bx, by + 100)], fill=(255, 255, 255, 255))
    return img


sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
frames = [draw(s).resize((s, s), Image.LANCZOS) for s in sizes]
frames[-1].save("/home/claude/uivault/src/UIVault.ico", format="ICO", sizes=[(s, s) for s in sizes],
                append_images=frames[:-1])
preview = Image.new("RGBA", (256 + 128 + 64 + 48 + 32 + 16 + 70, 270), (240, 240, 240, 255))
x = 10
for f in reversed(frames):
    if f.width in (256, 128, 64, 48, 32, 16):
        preview.paste(f, (x, 135 - f.height // 2), f)
        x += f.width + 10
preview.save("/home/claude/uivault/build/icon_preview.png")
draw(256).resize((512, 512), Image.LANCZOS).save("/home/claude/uivault/build/icon_512.png")
print("ok")
