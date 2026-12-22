"""bediz logosu: Göktürk "b" harfi (eşkenar dörtgen; alt kenarları kesişip iki kısa ayak olur), düz kalın çizgilerle.

tamga ailesinin (kamug, yazıt, erk, bediz) deseni: her uygulamanın işareti adının baş harfinin Göktürk karşılığı.
Üretir:
  src/BambuBar.Windows/Assets/bediz.ico     uygulama/kurulum simgesi: açık gri yuvarlak kare üstünde koyu harf, 16-256 px
  src/BambuBar.Windows/Assets/AppIcon.png   aynı kare, 256 px (bildirimler, Hakkında sayfası)
  branding/bediz-1024.png                   aynı kare, 1024 px
  branding/bediz-logo.png                   beyaz harf, saydam (tek renkli kullanım; arayüzde boyanır)
  installer/art/*.png                       kurulum sihirbazının resimleri (açıkta koyu, koyuda beyaz harf)

    python windows/branding/make_logo.py      (Pillow gerekir)
"""
import math
import os

from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
WINDOWS = os.path.dirname(HERE)
ASSETS = os.path.join(WINDOWS, "src", "BambuBar.Windows", "Assets")
ART = os.path.join(WINDOWS, "installer", "art")

# Harfin orta çizgisi, tepe-taban yüksekliği 1: tepe (0, 0), yan köşeler (±HW, HH), alt köşe (0, 2·HH); alt köşeden
# tabana iki ayak iner (ayak orta çizgisi tabanda ±FOOT). Ölçüler tablodaki harften alındı.
HW, HH = 0.29, 0.31             # dörtgenin yarı genişliği ve yarı yüksekliği
FOOT = 0.30                     # ayakların tabandaki açıklığı (yarısı)
T = 0.15                        # çizgi kalınlığı (yazıt 0,17, kamug 0,135: küçük boyda da okunsun)


def _offset_line(p, q, d):
    """p→q doğrusunu soluna d kadar kaydırır (nokta, yön)."""
    dx, dy = q[0] - p[0], q[1] - p[1]
    n = math.hypot(dx, dy)
    nx, ny = dy / n, -dx / n
    return (p[0] + nx * d, p[1] + ny * d), (dx, dy)


def _meet(a, b):
    (p, u), (q, v) = a, b
    det = u[0] * v[1] - u[1] * v[0]
    s = ((q[0] - p[0]) * v[1] - (q[1] - p[1]) * v[0]) / det
    return p[0] + u[0] * s, p[1] + u[1] * s


def _stroke(points, width):
    """Açık çizgiyi sivri (miter) köşelerle, düz uçlarla çokgene çevirir."""
    sides = []
    for d in (width / 2, -width / 2):
        lines = [_offset_line(points[i], points[i + 1], d) for i in range(len(points) - 1)]
        side = [lines[0][0]]
        side += [_meet(lines[i], lines[i + 1]) for i in range(len(lines) - 1)]
        end, (dx, dy) = lines[-1]
        side.append((end[0] + dx, end[1] + dy))
        sides.append(side)
    return sides[0] + sides[1][::-1]


def _rhombus(d):
    """Dörtgenin kenarlarını d kadar dışa (d < 0: içe) kaydırılmış hâli; köşeler sivri kalır."""
    pts = [(0.0, 0.0), (HW, HH), (0.0, 2 * HH), (-HW, HH)]
    lines = [_offset_line(pts[i], pts[(i + 1) % 4], d) for i in range(4)]
    return [_meet(lines[i - 1], lines[i]) for i in range(4)]


def glyph_shapes():
    """(çokgen, dolu mu) listesi, sırayla çizilir: iki ayak (tabanın altına uzar, sonra kırpılır), dörtgen, iç boşluğu
    (ayakların dörtgenin içine taşan ucu da böylece silinir)."""
    bottom = (0.0, 2 * HH)
    shapes = []
    for side in (-1, 1):
        foot = (side * FOOT, 1.0)
        dx, dy = foot[0] - bottom[0], foot[1] - bottom[1]
        start = (bottom[0] - dx * 0.3, bottom[1] - dy * 0.3)       # dörtgenin çizgisinin içinden başlasın
        end = (foot[0] + dx * 0.5, foot[1] + dy * 0.5)
        shapes.append((_stroke([start, end], T), True))
    return shapes + [(_rhombus(T / 2), True), (_rhombus(-T / 2), False)]


def draw_glyph(img, cx, top, height, color, ss=1):
    """Harfi img'ye çizer: yatayda cx'e ortalı, en üst noktası top, toplam yüksekliği height piksel."""
    scale = height * 0.98                        # sivri tepe çizginin üstüne biraz taşar; aşağıda kırpılıp ölçeklenir
    size = int(scale * 2) + 8
    layer = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    ox, oy = size / 2, size * 0.2
    for poly, filled in glyph_shapes():
        d.polygon([(ox + x * scale, oy + y * scale) for x, y in poly], fill=color if filled else (0, 0, 0, 0))
    d.rectangle([0, int(round(oy + scale)), size, size], fill=(0, 0, 0, 0))   # ayaklar tabanda düz biter
    layer = layer.crop(layer.getbbox())
    layer = layer.resize((max(1, round(layer.width * height / layer.height)), max(1, round(height))), Image.LANCZOS)
    img.alpha_composite(layer, (int(round(cx - layer.width / 2)), int(round(top))))


def glyph_image(height, color, ss=8):
    """Yalnızca harf, saydam zeminde, sıkı kırpılmış."""
    h = height * ss
    w = h + 4 * ss
    big = Image.new("RGBA", (w, h + 4 * ss), (0, 0, 0, 0))
    draw_glyph(big, w / 2, 2 * ss, h, color)
    big = big.crop(big.getbbox())
    return big.resize((max(1, round(big.width / ss)), max(1, round(big.height / ss))), Image.LANCZOS)


def tile(size, ss=8):
    """kamug'un simgesi gibi: açık gri, alta doğru koyulaşan yuvarlak kare, ince gri kenar, koyu harf."""
    n = size * ss
    img = Image.new("RGBA", (n, n), (0, 0, 0, 0))
    grad = Image.new("RGBA", (n, n))
    gd = ImageDraw.Draw(grad)
    for yy in range(n):
        v = int(236 - (236 - 191) * yy / max(1, n - 1))
        gd.line([(0, yy), (n, yy)], fill=(v, v, v, 255))
    mask = Image.new("L", (n, n), 0)
    r = int(n * 0.19)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, n - 1, n - 1], r, fill=255)
    img.paste(grad, (0, 0), mask)
    ImageDraw.Draw(img).rounded_rectangle([ss // 2, ss // 2, n - 1 - ss // 2, n - 1 - ss // 2], r,
                                          outline=(150, 150, 150, 255), width=max(1, ss // 2))
    gh = n * (0.62 if size > 24 else 0.72)
    draw_glyph(img, n / 2, (n - gh) / 2, gh, (24, 24, 24, 255))
    return img.resize((size, size), Image.LANCZOS)


def make_ico(path):
    sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
    imgs = [tile(s) for s in sizes]
    imgs[-1].save(path, sizes=[(s, s) for s in sizes], append_images=imgs[:-1])


def make_art():
    """Kurulum sihirbazının resimleri: düz zeminde (beyaz / YouTube siyahı) yalnızca harf, %100-%200 ölçekler."""
    scales = (100, 125, 150, 175, 200)
    # (tür, %100'deki boyut, harf yüksekliği / kısa kenar, harf merkezinin üstten oranı (None = orta))
    kinds = (("small", (58, 58), 0.62, None), ("large", (202, 386), 0.36, 0.30))
    modes = (("light", (15, 15, 15, 255)), ("dark", (255, 255, 255, 255)))
    for old in os.listdir(ART):
        if old.endswith((".bmp", ".png")):
            os.remove(os.path.join(ART, old))
    for mode, color in modes:
        for kind, (W, H), frac, top in kinds:
            for scale in scales:
                w, h = W * scale // 100, H * scale // 100
                lh = int(min(w, h) * frac)
                glyph = glyph_image(lh, color)
                image = Image.new("RGBA", (w, h), (0, 0, 0, 0))
                y = (h - glyph.height) // 2 if top is None else int(h * top - glyph.height / 2)
                image.alpha_composite(glyph, ((w - glyph.width) // 2, y))
                image.save(os.path.join(ART, f"{kind}-{mode}-{scale}.png"))


if __name__ == "__main__":
    make_ico(os.path.join(ASSETS, "bediz.ico"))
    tile(256).save(os.path.join(ASSETS, "AppIcon.png"))
    tile(1024, ss=2).save(os.path.join(HERE, "bediz-1024.png"))
    glyph_image(900, (255, 255, 255, 255)).save(os.path.join(HERE, "bediz-logo.png"))
    make_art()
    print("ok")
