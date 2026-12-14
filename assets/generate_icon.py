from pathlib import Path
from PIL import Image, ImageDraw

def draw_sticky_icon(size: int) -> Image.Image:
    # Render at 4x for crisp antialiasing
    scale = 4
    s = size * scale
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)

    pad = int(s * 0.08)
    x0, y0 = pad, pad
    x1, y1 = s - pad, s - pad
    fold = int((x1 - x0) * 0.24)
    r = int(s * 0.10)

    # Soft shadow
    sh = int(s * 0.03)
    shadow_poly = [
        (x0 + r, y0 + sh),
        (x1 - r, y0 + sh),
        (x1, y0 + r + sh),
        (x1, y1 - fold + sh),
        (x1 - fold, y1 + sh),
        (x0 + r, y1 + sh),
        (x0, y1 - r + sh),
        (x0, y0 + r + sh),
    ]
    d.polygon(shadow_poly, fill=(0, 0, 0, 55))

    # Main warm yellow sticky note body with cut bottom-right corner
    body_poly = [
        (x0 + r, y0),
        (x1 - r, y0),
        (x1, y0 + r),
        (x1, y1 - fold),
        (x1 - fold, y1),
        (x0 + r, y1),
        (x0, y1 - r),
        (x0, y0 + r),
    ]
    d.polygon(body_poly, fill=(255, 224, 102, 255))
    # Round corners cleanly
    d.ellipse([x0, y0, x0 + 2 * r, y0 + 2 * r], fill=(255, 224, 102, 255))
    d.ellipse([x1 - 2 * r, y0, x1, y0 + 2 * r], fill=(255, 224, 102, 255))
    d.ellipse([x0, y1 - 2 * r, x0 + 2 * r, y1], fill=(255, 224, 102, 255))

    # Top header accent bar
    hdr_h = int((y1 - y0) * 0.18)
    d.rectangle([x0 + r, y0, x1 - r, y0 + hdr_h], fill=(245, 194, 48, 255))
    d.pieslice([x0, y0, x0 + 2 * r, y0 + 2 * r], 180, 270, fill=(245, 194, 48, 255))
    d.pieslice([x1 - 2 * r, y0, x1, y0 + 2 * r], 270, 360, fill=(245, 194, 48, 255))
    d.rectangle([x0, y0 + r, x1, y0 + hdr_h], fill=(245, 194, 48, 255))

    # Subtle note lines
    line_color = (176, 136, 30, 145)
    lx0 = x0 + int((x1 - x0) * 0.15)
    lx1 = x1 - int((x1 - x0) * 0.15)
    lw = max(2, int(s * 0.045))
    for i, frac in enumerate([0.38, 0.54, 0.70]):
        ly = y0 + int((y1 - y0) * frac)
        end_x = lx1 if i < 2 else x0 + int((x1 - x0) * 0.58)
        d.rounded_rectangle([lx0, ly, end_x, ly + lw], radius=lw // 2, fill=line_color)

    # Folded corner triangle
    fold_poly = [
        (x1 - fold, y1 - fold),
        (x1, y1 - fold),
        (x1 - fold, y1),
    ]
    d.polygon(fold_poly, fill=(230, 178, 35, 255))

    # Small pin dot in header
    pr = max(3, int(s * 0.045))
    cx = (x0 + x1) // 2
    cy = y0 + hdr_h // 2
    d.ellipse([cx - pr, cy - pr, cx + pr, cy + pr], fill=(140, 92, 10, 220))

    return img.resize((size, size), Image.Resampling.LANCZOS)

out_dir = Path(__file__).resolve().parent
out_ico = out_dir / "StickyDesk.ico"
sizes = [16, 24, 32, 48, 64, 128, 256]
imgs = [draw_sticky_icon(sz) for sz in sizes]
imgs[-1].save(out_ico, format="ICO", sizes=[(sz, sz) for sz in sizes], append_images=imgs[:-1])
print(f"Generated {out_ico} ({out_ico.stat().st_size} bytes)")
