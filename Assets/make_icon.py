"""Generates the Redrix Mirror icons.

  app.ico      - the app (exe, window, taskbar): red badge
  app_idle.ico - tray, stopped:   red badge
  app_warn.ico - tray, starting:  orange badge
  app_run.ico  - tray, mirroring: green badge
plus icon_preview.png (the 256 px app icon, for docs/icon.png).

The mark: a white wireframe TV - screen outline, antennas and a stand bar - on a rounded-square
badge with a top-to-bottom gradient, in the style of Creative Stage Arc's icon. The badge colour
carries the mirroring state in the tray; the TV is always white.

Each size is drawn on its own rather than shrunk from 256 px: lengths are worked out in that
size's own pixels and snapped to the pixel grid, then drawn 16x larger and scaled down, so the
lines land on whole pixels and stay crisp at 16 px. The smallest sizes drop the antennas and
thicken the strokes, the way a hand-drawn small frame would.

Run: python make_icon.py   (needs Pillow)
"""
from PIL import Image, ImageDraw
import os

HERE = os.path.dirname(os.path.abspath(__file__))
SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]
SS = 16  # supersampling factor

# (top, bottom) of each badge's gradient. Red is the app's own colour; orange and green are the
# tray's starting and mirroring states. Bright tops, deeper bottoms, as in Stage ARC's badge.
RED    = ((246, 78, 78),  (196, 16, 28))
ORANGE = ((255, 158, 60), (240, 102, 0))
GREEN  = ((92, 206, 112), (22, 146, 70))
WHITE  = (255, 255, 255, 255)


def gradient(size, top, bottom):
    g = Image.new("RGBA", (size, size))
    px = g.load()
    for y in range(size):
        t = y / max(1, size - 1)
        c = tuple(int(top[i] + (bottom[i] - top[i]) * t) for i in range(3)) + (255,)
        for x in range(size):
            px[x, y] = c
    return g


def draw_icon(n, colours):
    """One frame, n x n pixels."""
    big = n * SS

    # -- badge: gradient clipped to a rounded square ------------------------
    mask = Image.new("L", (big, big), 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, big - 1, big - 1), radius=round(n * 0.225) * SS, fill=255)
    img = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    img.paste(gradient(big, *colours), (0, 0), mask)

    d = ImageDraw.Draw(img)

    def px(v):
        """A length in this frame's own pixels, snapped to the grid, at supersampled scale."""
        return round(v) * SS

    small = n <= 24
    # Stroke: about 7.5% of the size, never under 2 px - one-pixel lines vanish into the badge.
    stroke = max(2, round(n * 0.075)) if not small else max(2, round(n * 0.11))

    # -- screen: a rounded outline, landscape -----------------------------------
    if small:
        sx0, sy0, sx1, sy1 = n * 0.16, n * 0.22, n * 0.84, n * 0.70
    else:
        sx0, sy0, sx1, sy1 = n * 0.19, n * 0.30, n * 0.81, n * 0.70
    box = (px(sx0), px(sy0), px(sx1) - 1, px(sy1) - 1)
    rad = max(SS, px(n * 0.075))
    d.rounded_rectangle(box, radius=rad, outline=WHITE, width=px(stroke))

    # -- antennas: a V above the screen (left out where they'd only be a smudge) --
    if not small:
        cx = px(n / 2)
        top_y = px(sy0) + px(stroke) // 2
        aw = max(2, round(n * 0.06)) * SS
        for tip in (px(n * 0.34), px(n * 0.66)):
            d.line((cx, top_y, tip, px(n * 0.10)), fill=WHITE, width=aw)
        # round ends
        r = aw // 2
        for tip in (px(n * 0.34), px(n * 0.66)):
            d.ellipse((tip - r, px(n * 0.10) - r, tip + r, px(n * 0.10) + r), fill=WHITE)

    # -- stand: a bar under the screen, like the bar under Stage ARC's speaker ----
    if small:
        bx0, by0, bx1, by1 = n * 0.30, n * 0.78, n * 0.70, n * 0.78 + stroke
    else:
        bh = max(2, round(n * 0.06))
        bx0, by0, bx1, by1 = n * 0.30, n * 0.78, n * 0.70, n * 0.78 + bh
    d.rounded_rectangle((px(bx0), px(by0), px(bx1) - 1, px(by1) - 1),
                        radius=(px(by1) - px(by0)) // 2, fill=WHITE)

    return img.resize((n, n), Image.LANCZOS)


def write_ico(path, colours):
    frames = [draw_icon(n, colours) for n in SIZES]
    frames[-1].save(path, format="ICO", sizes=[(n, n) for n in SIZES], append_images=frames[:-1])


for name, colours in (("app", RED), ("app_idle", RED), ("app_warn", ORANGE), ("app_run", GREEN)):
    write_ico(os.path.join(HERE, name + ".ico"), colours)

draw_icon(256, RED).save(os.path.join(HERE, "icon_preview.png"))
print("wrote app.ico, app_idle.ico, app_warn.ico, app_run.ico, icon_preview.png")
