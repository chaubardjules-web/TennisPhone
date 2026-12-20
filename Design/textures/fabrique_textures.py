# Prépare les images du stade à partir des planches générées (dossier source) :
# public découpé en spectateurs (assis et bras levés), rideau d'arbres, ciel.
# Usage : python fabrique_textures.py <dossier Resources/Textures>
import sys, os
import numpy as np
from PIL import Image
from scipy import ndimage as ndi

OUT = sys.argv[1]
os.makedirs(OUT, exist_ok=True)
CELL_W, CELL_H, COLS, ROWS = 204, 512, 10, 2
ATLAS_W = 2048
HEAD_ROW = 0.25          # le haut de la tête est à 25 % du haut de la case ; le bas de la case est à hauteur d'assise
WIDTH_IN_P = 1.25        # largeur d'une case, en écarts entre deux spectateurs


def load(name):
    return np.asarray(Image.open(f'source/{name}.png').convert('RGB')).astype(np.float32)


def key(a):
    """Opacité : 0 sur le fond rose-violet, 1 sur le sujet."""
    r, g, b = a[..., 0], a[..., 1], a[..., 2]
    pink = np.minimum(r, b) - g
    return 1 - np.clip((pink - 45) / 55, 0, 1)


def clean(rgb, alpha):
    """Retire le reflet rose des bords et prolonge les couleurs dans la zone transparente."""
    solid = alpha > 0.97
    _, (iy, ix) = ndi.distance_transform_edt(~solid, return_indices=True)
    out = rgb.copy()
    edge = ~solid
    out[edge] = rgb[iy[edge], ix[edge]]
    return out


def grid(alpha, band):
    """Écart et décalage d'une grille régulière posée dans les creux entre les spectateurs."""
    H, W = alpha.shape
    cover = alpha[int(H * band[0]):int(H * band[1])].mean(0)
    cover = np.convolve(cover, np.ones(31) / 31, mode='same')
    best = None
    for P in np.arange(230, 345, 1.0):
        for off in np.arange(0, P, 4.0):
            xs = np.arange(off, W - 1, P).astype(int)
            score = cover[xs].mean()
            if best is None or score < best[0]:
                best = (score, P, off)
    return best[1], best[2]


def people(name, band):
    a = load(name)
    alpha = key(a)
    rgb = clean(a, alpha)
    H, W = alpha.shape
    P, off = grid(alpha, band)
    cuts = np.arange(off, W + P, P)
    found = []
    for x0, x1 in zip(cuts[:-1], cuts[1:]):
        if x0 < 0 or x1 > W - 1:
            continue                                  # coupé par le bord de l'image
        cx = (x0 + x1) / 2
        mid = alpha[:, int(cx - 0.18 * P):int(cx + 0.18 * P)].max(1)
        rows = np.where(mid > 0.5)[0]
        found.append((cx, rows.min()))
    print(name, 'ecart', P, 'decalage', off, 'personnes', len(found), [(int(c), int(t)) for c, t in found])
    return rgb, alpha, P, found


def cell(rgb, alpha, P, cx, top, half_width):
    """Case d'un spectateur : centré, haut de la tête à hauteur fixe, même échelle pour tous."""
    s = CELL_W / (WIDTH_IN_P * P)                      # pixels de case par pixel de planche
    out = np.zeros((CELL_H, CELL_W, 4), np.float32)
    ys = (np.arange(CELL_H) - HEAD_ROW * CELL_H) / s + top
    xs = (np.arange(CELL_W) - CELL_W / 2) / s + cx
    yy, xx = np.meshgrid(ys, xs, indexing='ij')
    inside = (yy >= 0) & (yy <= alpha.shape[0] - 1) & (np.abs(xx - cx) <= half_width * P)
    for c in range(3):
        out[..., c] = ndi.map_coordinates(rgb[..., c], [yy, xx], order=1, mode='nearest')
    out[..., 3] = ndi.map_coordinates(alpha, [yy, xx], order=1, mode='constant') * inside * 255
    return out


pairs = [('a2', 'a3'), ('c2', 'c3')]

seated, cheering = [], []
for s_name, c_name in pairs:
    s_rgb, s_alpha, s_P, s_people = people(s_name, (0.55, 0.78))
    c_rgb, c_alpha, c_P, c_people = people(c_name, (0.50, 0.70))
    # Même ordre de gauche à droite dans les deux planches : on apparie par rang, en partant
    # de la personne la plus proche du centre de l'image.
    mid_s = int(np.argmin([abs(c - s_rgb.shape[1] / 2) for c, _ in s_people]))
    mid_c = int(np.argmin([abs(c - c_rgb.shape[1] / 2) for c, _ in c_people]))
    matched = [(mid_s + k, mid_c + k) for k in range(-10, 11)
               if 0 <= mid_s + k < len(s_people) and 0 <= mid_c + k < len(c_people)]
    # Bras levés : une main passe parfois devant le milieu et fausse le haut de la tête. La tête
    # garde sa place d'une planche à l'autre, à l'échelle près : on repart de la planche assise.
    ratio = c_P / s_P
    shift = np.percentile([c_people[j][1] - s_people[i][1] * ratio for i, j in matched], 75)
    for i, j in matched:
        seated.append(cell(s_rgb, s_alpha, s_P, s_people[i][0], s_people[i][1], 0.5))
        cheering.append(cell(c_rgb, c_alpha, c_P, c_people[j][0], s_people[i][1] * ratio + shift, 0.62))

print('spectateurs', len(seated))
for name, cells in (('public_assis', seated), ('public_debout', cheering)):
    atlas = np.zeros((CELL_H * ROWS, ATLAS_W, 4), np.float32)
    for k in range(COLS * ROWS):
        c = cells[k % len(cells)]
        r, q = divmod(k, COLS)
        atlas[r * CELL_H:(r + 1) * CELL_H, q * CELL_W:(q + 1) * CELL_W] = c
    # Couleurs prolongées dans le transparent : pas de liseré quand l'image est réduite.
    solid = atlas[..., 3] > 128
    _, (iy, ix) = ndi.distance_transform_edt(~solid, return_indices=True)
    rgb = atlas[..., :3][iy, ix]
    Image.fromarray(np.dstack([rgb, atlas[..., 3:]]).clip(0, 255).astype(np.uint8)).save(f'{OUT}/{name}.png')
    a = atlas[..., 3:] / 255
    Image.fromarray((atlas[..., :3] * a + 60 * (1 - a)).clip(0, 255).astype(np.uint8)).save(f'apercu_{name}.png')

# Arbres : le fond rose devient transparent ; le bas de l'image est tout en feuillage.
a = load('b2')
alpha = key(a)
alpha = ndi.binary_opening(alpha > 0.5, iterations=2).astype(np.float32)
alpha = ndi.gaussian_filter(alpha, 1.2)
rgb = clean(a, (alpha > 0.5).astype(np.float32))
solid = alpha > 0.5
_, (iy, ix) = ndi.distance_transform_edt(~solid, return_indices=True)
rgb = rgb[iy, ix]
rows = np.where(alpha.mean(1) > 0.02)[0]
print('arbres : premiere ligne de feuillage', rows.min(), 'sur', alpha.shape[0])
im = Image.fromarray(np.dstack([rgb, alpha * 255]).clip(0, 255).astype(np.uint8)).crop((0, max(0, rows.min() - 20), a.shape[1], a.shape[0]))
print('arbres', im.size)
im.resize((2048, 1024), Image.LANCZOS).save(f'{OUT}/arbres.png')

# Ciel.
# Le bleu violet de la planche est ramené vers un bleu nuit, moins vif et plus sombre ; l'orange du bas reste.
import colorsys
sky = np.asarray(Image.open('source/b3.png').convert('RGB').resize((2048, 1024), Image.LANCZOS)).astype(np.float32) / 255
hsv = np.asarray(Image.fromarray((sky * 255).astype(np.uint8)).convert('HSV')).astype(np.float32)
h, sat, val = hsv[..., 0] / 255 * 360, hsv[..., 1] / 255, hsv[..., 2] / 255
cold = np.clip((h - 195) / 25, 0, 1) * np.clip((330 - h) / 30, 0, 1)        # bleus et violets
h2 = h * (1 - cold) + 216 * cold
s2 = sat * (1 - 0.3 * cold)
v2 = val * (1 - 0.06 * cold)
out = np.dstack([h2 / 360 * 255, s2 * 255, v2 * 255]).clip(0, 255).astype(np.uint8)
Image.fromarray(out, 'HSV').convert('RGB').save(f'{OUT}/ciel.png')
print('ecrit dans', OUT)

# Le public en une seule image, lue par le shader « TennisPhone/Crowd » : bras levés en haut,
# assis en bas, dans la même grille.
bas = Image.open(f'{OUT}/public_assis.png').convert('RGBA')
haut = Image.open(f'{OUT}/public_debout.png').convert('RGBA')
ensemble = Image.new('RGBA', (bas.width, bas.height * 2), (0, 0, 0, 0))
ensemble.paste(haut, (0, 0))
ensemble.paste(bas, (0, bas.height))
ensemble.save(f'{OUT}/public.png')
