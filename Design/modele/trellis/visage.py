# Etape 2 : carte du visage. Les faces du visage sont deroulees autour de l'axe de la tete (angle en travers,
# hauteur en long) dans une carte a part, cuite depuis la texture TRELLIS : le jeu y deplace sourcils, yeux et bouche.
# Ecrit visage.npz (faces du visage, uv dans la carte, positions cuites) et visage_carte.png.
import numpy as np
from PIL import Image
d = np.load('assemble.npz'); P, F, UV, tete = d['P'], d['F'], d['UV'], d['tete']
menton, pt = float(d['menton']), float(d['point'])
tex = np.asarray(Image.open('assemble_atlas.png').convert('RGB'), np.float32)
H_CARTE, ECH = 384, None
crane = P[tete & (P[:, 1] > menton)]
cx, cz = np.median(crane[:, 0]), (crane[:, 2].min() + crane[:, 2].max()) / 2
haut_tete = crane[:, 1].max()
Y0, Y1 = menton - 8 * pt, menton + 52 * pt          # sous le menton -> dans le bandeau
TH = np.radians(80)
R0 = np.percentile(np.hypot(crane[:, 0] - cx, crane[:, 2] - cz), 60)
ECH = H_CARTE / (Y1 - Y0)
W_CARTE = int(np.ceil(2 * TH * R0 * ECH / 4) * 4)
print('axe', round(cx, 4), round(cz, 4), 'rayon', round(R0, 4), 'carte', W_CARTE, H_CARTE)
def carte(Q):
    th = np.arctan2(Q[:, 0] - cx, Q[:, 2] - cz)
    return np.stack([W_CARTE / 2 + th * R0 * ECH, (Y1 - Q[:, 1]) * ECH], 1), th
cf = P[F].mean(1); (_, thf) = carte(cf)
n = np.cross(P[F[:, 1]] - P[F[:, 0]], P[F[:, 2]] - P[F[:, 0]]); n /= np.linalg.norm(n, axis=1, keepdims=True) + 1e-20
radial = np.stack([np.sin(thf), np.zeros(len(F)), np.cos(thf)], 1)
uvp = carte(P)[0]
dans = tete[F].all(1) & (np.abs(thf) < TH) & (P[F][..., 1].min(1) > Y0) & (P[F][..., 1].max(1) < Y1) & ((n * radial).sum(1) > 0.12)
dans &= (np.abs(uvp[F][..., 0] - W_CARTE / 2).max(1) < W_CARTE / 2 - 2)
print('faces du visage', int(dans.sum()))
# Cuisson : chaque triangle est rempli dans la carte ; le plus loin de l'axe l'emporte.
img = np.zeros((H_CARTE, W_CARTE, 3), np.float32); pos = np.zeros((H_CARTE, W_CARTE, 3), np.float32)
prof = np.full((H_CARTE, W_CARTE), -1.0, np.float32)
th_, tw_ = tex.shape[:2]
def lire(uv):
    x = np.clip(uv[:, 0] * tw_ - 0.5, 0, tw_ - 1.001); y = np.clip((1 - uv[:, 1]) * th_ - 0.5, 0, th_ - 1.001)
    x0, y0 = x.astype(int), y.astype(int); fx, fy = (x - x0)[:, None], (y - y0)[:, None]
    return tex[y0, x0] * (1 - fx) * (1 - fy) + tex[y0, x0 + 1] * fx * (1 - fy) + tex[y0 + 1, x0] * (1 - fx) * fy + tex[y0 + 1, x0 + 1] * fx * fy
for f in np.where(dans)[0]:
    a, b, c = uvp[F[f]]
    x0, x1 = int(np.floor(min(a[0], b[0], c[0]))), int(np.ceil(max(a[0], b[0], c[0])))
    y0, y1 = int(np.floor(min(a[1], b[1], c[1]))), int(np.ceil(max(a[1], b[1], c[1])))
    x0, y0, x1, y1 = max(x0, 0), max(y0, 0), min(x1, W_CARTE - 1), min(y1, H_CARTE - 1)
    if x1 < x0 or y1 < y0: continue
    gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
    den = (b[1] - c[1]) * (a[0] - c[0]) + (c[0] - b[0]) * (a[1] - c[1])
    if abs(den) < 1e-12: continue
    w0 = ((b[1] - c[1]) * (gx - c[0]) + (c[0] - b[0]) * (gy - c[1])) / den
    w1 = ((c[1] - a[1]) * (gx - c[0]) + (a[0] - c[0]) * (gy - c[1])) / den
    w2 = 1 - w0 - w1
    m = (w0 >= -0.02) & (w1 >= -0.02) & (w2 >= -0.02)
    if not m.any(): continue
    w = np.stack([w0[m], w1[m], w2[m]], 1)
    p3 = w @ P[F[f]]
    rr = np.hypot(p3[:, 0] - cx, p3[:, 2] - cz).astype(np.float32)
    yy, xx = (gy[m] - 0.5).astype(int), (gx[m] - 0.5).astype(int)
    mieux = rr > prof[yy, xx]
    yy, xx = yy[mieux], xx[mieux]
    prof[yy, xx] = rr[mieux]; img[yy, xx] = lire(w[mieux] @ UV[F[f]]); pos[yy, xx] = p3[mieux]
plein = prof > 0
np.savez('visage.npz', dans=dans, uv=uvp, img=img, pos=pos, plein=plein, cx=cx, cz=cz, R0=R0, ECH=ECH, Y1=Y1, W=W_CARTE, H=H_CARTE)
Image.fromarray(np.clip(img, 0, 255).astype(np.uint8)).resize((W_CARTE * 2, H_CARTE * 2), Image.LANCZOS).save('visage_carte.png')
print('rempli', round(plein.mean() * 100), '%')
