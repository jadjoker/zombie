"""
HUD icons for the relics from the wreck's rare chests (godot/assets/textures/pickups/relic_<name>.png, 128x128), in
the same badge style as the pickup and skill icons (make_pickup_icons.py's helpers).
Rerun after changing one:  python Tools/godot/make_relic_icons.py      Needs Pillow.
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(__file__))
from make_pickup_icons import OUT, W, Image, badge, circle, line, p, poly  # noqa: E402

DARK = (24, 20, 36, 255)
GOLD = (255, 205, 70, 255)


def pearl():
    img, d = badge((150, 110, 200))
    # An open clam with a pearl in it.
    d.pieslice((p(20, 30), p(108, 118)), 180, 360, fill=(235, 220, 245, 255))
    d.pieslice((p(20, 60), p(108, 120)), 0, 180, fill=(235, 220, 245, 255))
    for a in (200, 230, 260, 290, 320):
        r = math.radians(a)
        line(d, [(64, 74), (64 + math.cos(r) * 40, 74 + math.sin(r) * 40)], 3, (150, 110, 200, 255))
    circle(d, 64, 76, 18, fill=W)
    circle(d, 58, 70, 6, fill=(250, 240, 255, 255))
    circle(d, 57, 69, 3, fill=(255, 255, 255, 255))
    return img


def doubloon():
    img, d = badge((40, 110, 90))
    circle(d, 64, 64, 42, fill=GOLD)
    circle(d, 64, 64, 34, fill=None, outline=(200, 140, 30, 255), width=4)
    # A cross on the coin, like the old Spanish ones.
    line(d, [(64, 40), (64, 88)], 8, (200, 140, 30, 255))
    line(d, [(40, 64), (88, 64)], 8, (200, 140, 30, 255))
    for x, y in ((50, 50), (78, 50), (50, 78), (78, 78)):
        circle(d, x, y, 4, fill=(200, 140, 30, 255))
    return img


def lantern():
    img, d = badge((30, 120, 70))
    circle(d, 64, 70, 38, fill=(150, 255, 150, 120))
    d.arc((p(48, 14), p(80, 42)), 180, 360, fill=W, width=5 * 4)
    d.rounded_rectangle((p(44, 30), p(84, 40)), radius=3 * 4, fill=W)
    d.rounded_rectangle((p(46, 40), p(82, 94)), radius=6 * 4, fill=(190, 255, 170, 255))
    for x in (46, 64, 82):
        line(d, [(x, 40), (x, 94)], 4, DARK)
    d.rounded_rectangle((p(40, 94), p(88, 104)), radius=3 * 4, fill=W)
    circle(d, 64, 66, 8, fill=(255, 255, 210, 255))
    return img


def inksac():
    img, d = badge((110, 70, 160))
    # A blot of ink with drops off it.
    circle(d, 64, 62, 30, fill=DARK)
    for a, r, s in ((0.3, 34, 12), (1.6, 32, 14), (2.8, 34, 11), (4.1, 31, 13), (5.2, 33, 12)):
        circle(d, 64 + math.cos(a) * r, 62 + math.sin(a) * r, s, fill=DARK)
    for x, y, s in ((28, 102, 6), (98, 100, 7), (66, 108, 5)):
        circle(d, x, y, s, fill=DARK)
    circle(d, 54, 52, 7, fill=(90, 70, 130, 255))
    return img


def shell():
    img, d = badge((200, 90, 70))
    # A spiral hermit shell.
    poly(d, [(26, 96), (60, 22), (104, 96)], (255, 215, 190, 255))
    for i, y in enumerate((44, 62, 80)):
        w = 12 + i * 11
        line(d, [(64 - w, y + 8), (64 + w, y - 2)], 5, (200, 90, 70, 255))
    d.ellipse((p(18, 88), p(110, 108)), fill=(255, 215, 190, 255))
    circle(d, 64, 98, 8, fill=DARK)
    return img


def spine():
    img, d = badge((190, 140, 40))
    pts = []
    for i in range(24):
        a = i / 24 * math.tau
        r = 46 if i % 2 == 0 else 28
        pts.append((64 + math.cos(a) * r, 64 + math.sin(a) * r))
    poly(d, pts, W)
    circle(d, 64, 64, 26, fill=(255, 230, 120, 255))
    circle(d, 56, 58, 6, fill=DARK)
    circle(d, 74, 58, 6, fill=DARK)
    line(d, [(56, 74), (72, 74)], 4, DARK)
    return img


def tooth():
    img, d = badge((70, 90, 110))
    d.arc((p(14, -10), p(114, 60)), 20, 160, fill=(230, 200, 140, 255), width=4 * 4)
    poly(d, [(40, 44), (88, 44), (64, 112)], W)
    poly(d, [(40, 44), (88, 44), (84, 54), (44, 54)], (220, 220, 205, 255))
    for x in (48, 58, 70, 80):
        line(d, [(x, 50), (x + 2, 58)], 2, (180, 180, 170, 255))
    return img


def spark():
    img, d = badge((30, 90, 160))
    # An eel with a bolt over it.
    pts = [(18 + i * 4, 90 + math.sin(i * 0.5) * 8) for i in range(23)]
    line(d, pts, 10, (140, 230, 255, 255))
    circle(d, 104, 90 + math.sin(22 * 0.5) * 8, 7, fill=(140, 230, 255, 255))
    poly(d, [(70, 10), (40, 52), (60, 52), (50, 82), (88, 40), (66, 40)], (255, 240, 90, 255))
    return img


def lens():
    img, d = badge((40, 60, 110))
    # A lighthouse lens throwing its beam.
    poly(d, [(64, 50), (116, 26), (116, 74)], (255, 245, 150, 170))
    poly(d, [(64, 50), (12, 26), (12, 74)], (255, 245, 150, 110))
    circle(d, 64, 50, 20, fill=(255, 245, 160, 255))
    for r in (14, 8):
        circle(d, 64, 50, r, fill=None, outline=(220, 180, 60, 255), width=2)
    d.rounded_rectangle((p(48, 74), p(80, 110)), radius=3 * 4, fill=W)
    line(d, [(48, 90), (80, 90)], 6, (220, 60, 50, 255))
    return img


def lifebuoy():
    img, d = badge((40, 100, 150))
    circle(d, 64, 64, 44, fill=W)
    circle(d, 64, 64, 20, fill=(40, 100, 150, 255))
    for a in (45, 135, 225, 315):
        d.pieslice((p(20, 20), p(108, 108)), a - 16, a + 16, fill=(230, 60, 50, 255))
    circle(d, 64, 64, 20, fill=(40, 100, 150, 255))
    d.arc((p(16, 16), p(112, 112)), 0, 360, fill=(230, 200, 140, 255), width=3 * 4)
    return img


# Named after RelicId in Player/Relics.cs, lowercased: relic_<id>.png.
ICONS = {
    "sirenspearl": pearl, "drowneddoubloon": doubloon, "anglerslantern": lantern, "krakeninksac": inksac,
    "hermitsshell": shell, "pufferfishspine": spine, "sharktooth": tooth, "eelsspark": spark,
    "lighthouselens": lens, "lifebuoy": lifebuoy,
}

if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    for name, make in ICONS.items():
        make().resize((128, 128), Image.LANCZOS).save(os.path.join(OUT, "relic_" + name + ".png"))
    sheet = Image.new("RGBA", (len(ICONS) * 140 + 12, 152), (16, 24, 36, 255))
    for i, name in enumerate(ICONS):
        icon = Image.open(os.path.join(OUT, "relic_" + name + ".png"))
        sheet.paste(icon, (12 + i * 140, 12), icon)
    sheet.save(os.path.join(os.path.dirname(__file__), "relic_icons_sheet.png"))
    print("wrote", len(ICONS), "icons")
