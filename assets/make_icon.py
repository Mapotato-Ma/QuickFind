from PIL import Image, ImageDraw, ImageFilter
import numpy as np
import os

SIZE = 1024

# --- gradient background ---
y, x = np.mgrid[0:SIZE, 0:SIZE].astype(np.float32) / (SIZE - 1)
t = np.clip((x * 0.42 + y * 0.58), 0, 1)
c1 = np.array([108, 156, 255], dtype=np.float32)
c2 = np.array([122, 92, 255], dtype=np.float32)
rgb = c1[None, None, :] * (1 - t[..., None]) + c2[None, None, :] * t[..., None]
alpha = np.full((SIZE, SIZE, 1), 255, dtype=np.float32)
grad = Image.fromarray(np.concatenate([rgb, alpha], axis=2).astype(np.uint8), "RGBA")

# --- rounded square mask ---
mask = Image.new("L", (SIZE, SIZE), 0)
md = ImageDraw.Draw(mask)
md.rounded_rectangle([40, 40, SIZE - 40, SIZE - 40], radius=232, fill=255)

canvas = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
canvas.paste(grad, (0, 0), mask)

# soft inner top highlight
highlight = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
hd = ImageDraw.Draw(highlight)
hd.rounded_rectangle([72, 72, SIZE - 72, SIZE - 72], radius=208, outline=(255, 255, 255, 46), width=6)
canvas = Image.alpha_composite(canvas, highlight)

# --- magnifier shadow ---
shadow = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
sd = ImageDraw.Draw(shadow)
sd.ellipse([246, 236, 632, 622], outline=(20, 30, 80, 120), width=96)
sd.line([558, 560, 742, 744], fill=(20, 30, 80, 120), width=100)
shadow = shadow.filter(ImageFilter.GaussianBlur(26))
canvas = Image.alpha_composite(canvas, shadow)

# --- magnifier ---
lens = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
ld = ImageDraw.Draw(lens)
cx, cy, r = 432, 424, 188
ld.ellipse([cx - r, cy - r, cx + r, cy + r], outline=(255, 255, 255, 255), width=88)
# handle: round-capped line from lens edge
angle = np.deg2rad(45)
x1 = cx + (r + 8) * np.cos(angle)
y1 = cy + (r + 8) * np.sin(angle)
x2 = cx + (r + 212) * np.cos(angle)
y2 = cy + (r + 212) * np.sin(angle)
ld.line([x1, y1, x2, y2], fill=(255, 255, 255, 255), width=92)
for px, py in ((x1, y1), (x2, y2)):
    ld.ellipse([px - 46, py - 46, px + 46, py + 46], fill=(255, 255, 255, 255))
# inner lens tint
ld.ellipse([cx - r + 44, cy - r + 44, cx + r - 44, cy + r - 44], fill=(255, 255, 255, 26))
# small glint
ld.arc([cx - r + 46, cy - r + 46, cx + r - 46, cy + r - 46], 200, 260, fill=(255, 255, 255, 190), width=12)
canvas = Image.alpha_composite(canvas, lens)

# --- sparkle accents ---
spark = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
spd = ImageDraw.Draw(spark)
for (sx, sy, sr) in ((760, 268, 16), (812, 320, 8), (238, 760, 10)):
    spd.ellipse([sx - sr, sy - sr, sx + sr, sy + sr], fill=(255, 255, 255, 210))
canvas = Image.alpha_composite(canvas, spark)

# --- exports ---
out = os.path.dirname(os.path.abspath(__file__))
logo = canvas.resize((256, 256), Image.LANCZOS)
logo.save(os.path.join(out, "logo.png"), "PNG")

sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
frames = []
for s in sizes:
    frames.append(canvas.resize((s, s), Image.LANCZOS))
frames[-1].save(os.path.join(out, "quickfind.ico"), format="ICO", sizes=[(s, s) for s in sizes])
print("icon written", os.path.join(out, "quickfind.ico"))
