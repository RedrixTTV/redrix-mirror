"""Generates the Redrix Mirror icons.

  app.ico      - the base icon (exe / window / taskbar), in white
  app_run.ico  - green:  mirroring, frames are reaching the target
  app_warn.ico - orange: mirroring is on but nothing is being presented yet
  app_idle.ico - red:    stopped
plus icon_preview.png.

Motif: two overlapping wireframe windows - one window being mirrored onto another.

The background is fully TRANSPARENT: no plate, no rounded square. The whole mark is drawn
in a single colour, which is what lets the same artwork carry the mirroring state. Nothing
is drawn in white, because the tray sits on a light taskbar for some people and a dark one
for others; where the reference art uses white to separate the two windows, this punches a
transparent gap instead, which reads on any background.

Everything is sized as a fraction of S, so the proportions survive the scale down to 16 px.
"""
from PIL import Image, ImageDraw
import os

S = 1024  # render resolution, scaled down afterwards
HERE = os.path.dirname(__file__)

# State colours. Red is taken from the reference artwork; the other two are the usual
# traffic-light pair, picked dark enough to stay legible on a white taskbar.
RED    = (193, 11, 20)
ORANGE = (214, 106, 0)
GREEN  = (22, 148, 73)


def lighter(c, t=0.35):
    """Towards white - used for the one accent block, as in the reference."""
    return tuple(int(c[i] + (255 - c[i]) * t) for i in range(3))


def punch(img, box, radius):
    """Erase a rounded rectangle to full transparency (the 'white gap' of the reference)."""
    cut = Image.new("L", img.size, 0)
    ImageDraw.Draw(cut).rounded_rectangle(box, radius=radius, fill=255)
    cleared = Image.new("RGBA", img.size, (0, 0, 0, 0))
    img.paste(cleared, (0, 0), cut)


def draw_base(colour, detail=True):
    """detail=False drops the front window's title rule and mini dots, which at 32 px and
    below are a grey smudge rather than a detail - the two-window silhouette and the colour
    are the only things that have to survive down there."""
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    c = colour + (255,)

    # ---- Back window: a thick frame with a solid title bar -------------------
    bx0, by0, bx1, by1 = int(S * 0.055), int(S * 0.085), int(S * 0.735), int(S * 0.690)
    stroke = int(S * 0.075)
    radius = int(S * 0.085)
    bar_h = int(S * 0.135)

    # Drawn as a solid rounded rect with the BODY punched back out, rather than as an outline
    # plus a separate bar: that keeps the frame continuous with the title bar instead of
    # leaving the bar floating above a gap, which is what the reference art does too.
    d.rounded_rectangle([bx0, by0, bx1, by1], radius=radius, fill=c)
    punch(img, [bx0 + stroke, by0 + bar_h, bx1 - stroke, by1 - stroke], radius=int(S * 0.020))
    d = ImageDraw.Draw(img)

    dot_r = int(S * 0.0235)
    dot_y = by0 + bar_h // 2 + int(S * 0.004)
    for i in range(3):
        cx = bx0 + stroke + int(S * 0.038) + i * int(S * 0.063)
        d.ellipse([cx - dot_r, dot_y - dot_r, cx + dot_r, dot_y + dot_r], fill=(0, 0, 0, 0))
    pill_x0 = bx0 + stroke + int(S * 0.265)
    pill_x1 = bx1 - stroke - int(S * 0.035)
    pill_h = int(S * 0.050)
    d.rounded_rectangle([pill_x0, dot_y - pill_h // 2, pill_x1, dot_y + pill_h // 2],
                        radius=pill_h // 2, fill=(0, 0, 0, 0))

    # ---- Gap, then the front window -----------------------------------------
    fx0, fy0, fx1, fy1 = int(S * 0.255), int(S * 0.300), int(S * 0.945), int(S * 0.915)
    gap = int(S * 0.030)
    punch(img, [fx0 - gap, fy0 - gap, fx1 + gap, fy1 + gap], radius=int(S * 0.105))

    d = ImageDraw.Draw(img)
    fstroke = int(S * 0.034)
    fradius = int(S * 0.075)
    d.rounded_rectangle([fx0, fy0, fx1, fy1], radius=fradius, outline=c, width=fstroke)

    # Its own title bar, as a thin rule with three small outlined dots.
    if detail:
        tb_y = fy0 + int(S * 0.095)
        d.line([(fx0 + fstroke, tb_y), (fx1 - fstroke, tb_y)], fill=colour + (90,), width=int(S * 0.010))
        sdot_r = int(S * 0.0165)
        sdot_y = fy0 + int(S * 0.048)
        for i in range(3):
            cx = fx0 + int(S * 0.072) + i * int(S * 0.048)
            d.ellipse([cx - sdot_r, sdot_y - sdot_r, cx + sdot_r, sdot_y + sdot_r],
                      outline=colour + (150,), width=int(S * 0.008))

    # ---- Content blocks: the part that carries the colour at small sizes -----
    inner_l = fx0 + int(S * 0.070)
    inner_r = fx1 - int(S * 0.070)
    hero_t = fy0 + int(S * 0.150)
    hero_b = hero_t + int(S * 0.155)
    d.rectangle([inner_l, hero_t, inner_r, hero_b], fill=c)

    blocks_t = hero_b + int(S * 0.055)
    blocks_b = fy1 - int(S * 0.075)
    span = inner_r - inner_l
    bw = int((span - 2 * int(S * 0.030)) / 3)
    for i in range(3):
        x0 = inner_l + i * (bw + int(S * 0.030))
        fill = lighter(colour, 0.30) + (255,) if i == 1 else c
        d.rectangle([x0, blocks_t, x0 + bw, blocks_b], fill=fill)

    return img


ICO_SIZES = [256, 128, 64, 48, 32, 24, 20, 16]


def write_ico(path, colour):
    """One image per size rather than one image resampled to all of them: the sizes at or
    below 32 px get the simplified drawing, which is the difference between a readable tray
    icon and a coloured smudge."""
    detailed = draw_base(colour, detail=True)
    simple = draw_base(colour, detail=False)
    frames = [(detailed if sz > 32 else simple).resize((sz, sz), Image.LANCZOS) for sz in ICO_SIZES]
    frames[0].save(path, format="ICO", sizes=[(s, s) for s in ICO_SIZES],
                   append_images=frames[1:])


# The taskbar and exe icon is white; the colours are kept for the tray, where they carry the
# mirroring state.
WHITE = (255, 255, 255)
for name, colour in (("app", WHITE), ("app_idle", RED), ("app_warn", ORANGE), ("app_run", GREEN)):
    write_ico(os.path.join(HERE, name + ".ico"), colour)

draw_base(RED).resize((256, 256), Image.LANCZOS).save(os.path.join(HERE, "icon_preview.png"))
print("wrote app.ico, app_idle.ico, app_warn.ico, app_run.ico, icon_preview.png")
