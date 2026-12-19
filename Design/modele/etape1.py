# Etape 1 : masques des trois dessins, silhouette du maillage, alignement, coupes pour les articulations.
import numpy as np, trimesh, json
from PIL import Image
from scipy import ndimage as ndi

sheet = Image.open('../propositions/B_stylise_personnage.png').convert('RGB')
boxes = {'face': (60, 0, 950, 1530), 'profil': (1050, 0, 1560, 1530), 'dos': (1700, 0, 2640, 1530)}
masks = {}
for name, box in boxes.items():
    im = np.asarray(sheet.crop(box)).astype(np.float32)
    bg = np.median(np.concatenate([im[:40, :40].reshape(-1, 3), im[:40, -40:].reshape(-1, 3)]), axis=0)
    d = np.sqrt(((im - bg) ** 2).sum(-1))
    m = d > 26
    m = ndi.binary_opening(m, iterations=2)
    lab, n = ndi.label(m)
    sizes = ndi.sum(m, lab, range(1, n + 1))
    m = lab == (1 + int(np.argmax(sizes)))
    m = ndi.binary_fill_holes(m)
    masks[name] = m
    ys, xs = np.where(m)
    print(name, 'fond', bg.round(0), 'boite', xs.min(), xs.max(), ys.min(), ys.max(), 'taille', im.shape)
    Image.fromarray((m * 255).astype(np.uint8)).save(f'masque_{name}.png')

m = trimesh.load('leo_forme.glb', force='mesh')
v = np.asarray(m.vertices); f = np.asarray(m.faces)
pts = np.vstack([v, v[f].mean(1)])
print('bornes', v.min(0).round(3), v.max(0).round(3))
# Coupes horizontales : nombre de morceaux et étendue en x, pour repérer entrejambe, aisselles, épaules.
H = v[:, 1].max() - v[:, 1].min()
res = 0.004
for y in np.linspace(v[:, 1].max() - 0.01, v[:, 1].min() + 0.01, 60):
    sel = pts[np.abs(pts[:, 1] - y) < 0.006]
    if len(sel) == 0: continue
    xs = np.sort(sel[:, 0])
    gaps = np.where(np.diff(xs) > 0.02)[0]
    parts = np.split(xs, gaps + 1)
    desc = ' '.join(f'[{p.min():+.3f},{p.max():+.3f}]' for p in parts)
    zs = sel[:, 2]
    print(f'y={y:+.3f} z[{zs.min():+.3f},{zs.max():+.3f}] {desc}')
