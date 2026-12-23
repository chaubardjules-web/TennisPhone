"""Prépare les deux logos des bandeaux, en clair sur fond transparent.

- Deloitte Digital : à partir du logo noir sur fond transparent ; le noir devient blanc, le point
  vert reste vert (c'est la version sur fond sombre fournie par le joueur, en plus net).
- Pierre Fabre : à partir de la version blanche sur fond bleu ; le bleu du fond devient transparent.

Sortie : Assets/TennisPhone/Resources/Textures/logo_deloitte_digital.png et logo_pierre_fabre.png.
Le script affiche le bleu du fond, à reporter dans SignBuilder (couleur du bandeau Pierre Fabre).
"""
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter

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


# Polaris : logo en dégradé bleu nuit -> lilas sur fond crème, fourni en petite taille (486 px).
# Le dessin est agrandi huit fois puis ses bords sont resserrés, pour rester net sur un bandeau.
# Deux sorties : blanc sur transparent (bandeaux et pancartes violets) et dégradé (panneaux clairs).
def polaris():
    src = np.asarray(Image.open(ICI / "polaris_source.png").convert("RGB")).astype(np.float32)
    fond = np.median(src[:30, :30].reshape(-1, 3), axis=0)
    ecart = np.abs(src - fond).sum(axis=2)
    ys, xs = np.where(ecart > 60)
    x0, x1, y0, y1 = xs.min() - 6, xs.max() + 7, ys.min() - 6, ys.max() + 7
    zone, ecart = src[y0:y1, x0:x1], ecart[y0:y1, x0:x1]

    # Couleur du dégradé à chaque colonne : celle des points les plus francs, lissée.
    teinte = np.zeros((zone.shape[1], 3), np.float32)
    connu = np.zeros(zone.shape[1], bool)
    for x in range(zone.shape[1]):
        colonne = ecart[:, x]
        if colonne.max() > 150:
            teinte[x] = np.median(zone[:, x][colonne >= colonne.max() * 0.9], axis=0)
            connu[x] = True
    # Le dégradé est régulier : une courbe lisse passée par les colonnes pleines (fût d'une lettre).
    indices = np.arange(zone.shape[1])
    franc = connu & ((ecart > ecart.max(axis=0, keepdims=True) * 0.9).sum(axis=0) >= 30)
    for c in range(3):
        teinte[:, c] = np.interp(indices, indices[franc], teinte[franc, c])
        teinte[:, c] = np.convolve(np.pad(teinte[:, c], 30, mode="edge"), np.ones(61) / 61, mode="valid")

    plein = np.abs(teinte - fond).sum(axis=1)[None, :]
    alpha = np.clip(ecart / plein, 0, 1)
    grand = Image.fromarray((alpha * 255).astype(np.uint8), "L").resize((alpha.shape[1] * 8, alpha.shape[0] * 8), Image.BICUBIC)
    # Un léger flou avant de resserrer : il gomme les dents laissées par la compression de l'image.
    a = np.asarray(grand.filter(ImageFilter.GaussianBlur(3.2))).astype(np.float32) / 255.0
    fin = np.asarray(grand.filter(ImageFilter.GaussianBlur(1.2))).astype(np.float32) / 255.0

    # Bords resserrés : le mot (traits épais) franchement, la devise (traits fins) plus doucement.
    devise = int((194 - y0 - 1.5) * 8)
    net = np.clip((a - 0.38) / 0.24, 0, 1)
    net[devise:] = np.clip((fin[devise:] - 0.22) / 0.3, 0, 1)
    # Hors de la devise, rien : les poussières de l'image d'origine ne passent pas.
    colonnes = np.where((fin[devise:] > 0.3).sum(axis=0) >= 24)[0]
    net[devise:, :colonnes.min() - 20] = 0
    net[devise:, colonnes.max() + 70:] = 0
    net = net * net * (3 - 2 * net)
    alpha8 = (net * 255).astype(np.uint8)

    blanc = np.dstack([np.full(a.shape + (3,), 255, np.uint8), alpha8])
    Image.fromarray(blanc, "RGBA").save(SORTIE / "logo_polaris.png")
    couleurs = np.repeat(teinte, 8, axis=0)[None, :, :].repeat(a.shape[0], axis=0)
    # La devise est d'un lilas uni.
    couleurs[devise:] = np.array([155.0, 107.0, 217.0])
    Image.fromarray(np.dstack([couleurs.clip(0, 255).astype(np.uint8), alpha8]), "RGBA").save(SORTIE / "logo_polaris_couleur.png")
    print("Polaris", a.shape[1], "x", a.shape[0])


polaris()
