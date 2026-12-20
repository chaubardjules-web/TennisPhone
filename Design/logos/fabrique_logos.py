"""Prépare les deux logos des bandeaux, en clair sur fond transparent.

- Deloitte Digital : à partir du logo noir sur fond transparent ; le noir devient blanc, le point
  vert reste vert (c'est la version sur fond sombre fournie par le joueur, en plus net).
- Pierre Fabre : à partir de la version blanche sur fond bleu ; le bleu du fond devient transparent.

Sortie : Assets/TennisPhone/Resources/Textures/logo_deloitte_digital.png et logo_pierre_fabre.png.
Le script affiche le bleu du fond, à reporter dans SignBuilder (couleur du bandeau Pierre Fabre).
"""
from pathlib import Path

import numpy as np
from PIL import Image

ICI = Path(__file__).resolve().parent
SORTIE = ICI.parents[1] / "Assets" / "TennisPhone" / "Resources" / "Textures"


def cadre(alpha, marge):
    ys, xs = np.where(alpha > 12)
    return max(0, xs.min() - marge), max(0, ys.min() - marge), min(alpha.shape[1], xs.max() + 1 + marge), min(alpha.shape[0], ys.max() + 1 + marge)


# Deloitte Digital : noir -> blanc, vert conservé.
src = np.asarray(Image.open(ICI / "deloitte_digital_source.png").convert("RGBA")).astype(np.float32)
rgb, alpha = src[..., :3], src[..., 3]
vert = np.clip((rgb[..., 1] - np.maximum(rgb[..., 0], rgb[..., 2])) / 60.0, 0, 1)[..., None]
clair = np.full_like(rgb, 255.0) * (1 - vert) + np.array([134.0, 188.0, 37.0]) * vert
x0, y0, x1, y1 = cadre(alpha, 16)
out = np.dstack([clair, alpha])[y0:y1, x0:x1].clip(0, 255).astype(np.uint8)
Image.fromarray(out, "RGBA").save(SORTIE / "logo_deloitte_digital.png")
print("Deloitte Digital", out.shape[1], "x", out.shape[0])

# Pierre Fabre : blanc sur bleu -> blanc sur transparent.
src = np.asarray(Image.open(ICI / "pierre_fabre_sombre_source.png").convert("RGB")).astype(np.float32)
bleu = np.median(src[:40, :40].reshape(-1, 3), axis=0)
alpha = np.clip(((src - bleu) / (255.0 - bleu)).mean(axis=2), 0, 1) * 255.0
x0, y0, x1, y1 = cadre(alpha, 10)
blanc = np.full((y1 - y0, x1 - x0, 3), 255.0)
out = np.dstack([blanc, alpha[y0:y1, x0:x1]]).clip(0, 255).astype(np.uint8)
image = Image.fromarray(out, "RGBA")
image = image.resize((image.width * 2, image.height * 2), Image.LANCZOS)
image.save(SORTIE / "logo_pierre_fabre.png")
print("Pierre Fabre", image.width, "x", image.height, "bleu du fond #%02X%02X%02X" % tuple(int(round(v)) for v in bleu))
