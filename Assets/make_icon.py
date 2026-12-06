"""Gera Assets/app.ico (vários tamanhos) e Assets/logo_round.png a partir da arte original.

Uso: python make_icon.py <arte.png|webp> <pasta Assets>
A arte é o quadrado preto arredondado com a caneta sobre fundo claro; o fundo vira transparente.
"""
import sys
from PIL import Image, ImageDraw, ImageFilter

SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]
BOX = (82, 78, 1918, 1914)   # quadrado preto na arte 2000x2000 (medido)
RADIUS = 470                 # canto arredondado do quadrado


def masked(art, shape):
    """Recorta a arte no formato dado (máscara com borda suave), fundo transparente."""
    mask = Image.new("L", art.size, 0)
    d = ImageDraw.Draw(mask)
    if shape == "round":
        cx, cy = (BOX[0] + BOX[2]) / 2, (BOX[1] + BOX[3]) / 2
        r = (BOX[2] - BOX[0]) / 2 - 20
        d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=255)
        crop = (round(cx - r), round(cy - r), round(cx + r), round(cy + r))
    else:
        d.rounded_rectangle(BOX, radius=RADIUS, fill=255)
        crop = BOX
    out = art.convert("RGBA")
    out.putalpha(mask.filter(ImageFilter.GaussianBlur(1.5)))
    return out.crop(crop)


if __name__ == "__main__":
    art = Image.open(sys.argv[1]).convert("RGB").resize((2000, 2000), Image.LANCZOS)
    assets = sys.argv[2]
    sq = masked(art, "square")
    imgs = [sq.resize((s, s), Image.LANCZOS) for s in SIZES]
    imgs[-1].save(f"{assets}/app.ico", format="ICO", sizes=[(s, s) for s in SIZES], append_images=imgs[:-1],
                 bitmap_format="bmp")  # PNG nos quadros quebra o System.Drawing.Icon (bandeja)
    masked(art, "round").resize((128, 128), Image.LANCZOS).save(f"{assets}/logo_round.png")
