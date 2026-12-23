# Etape 3 : teintes recalees sur le dessin valide, yeux et bouche repris du dessin dans la carte du visage,
# image finale (corps | tete, et la carte du visage dessous). Ecrit modele.npz et modele_couleurs.png.
import numpy as np
from PIL import Image
from scipy import ndimage

A_W, A_H, COTE, MARGE = 3072, 1936, 1536, 8          # image finale ; carte du visage en (MARGE, COTE + MARGE)
d = np.load('assemble.npz'); P, F, UV, tete = d['P'], d['F'], d['UV'], d['tete']
v = np.load('visage.npz'); dans, uvc, pos, plein = v['dans'], v['uv'], v['pos'], v['plein']
W_C, H_C, ECH = int(v['W']), int(v['H']), float(v['ECH'])
src = np.asarray(Image.open('assemble_atlas.png').convert('RGB'), np.float32)

# ---- Teintes : peau, blancs et le reste recoivent chacun leur gain, fondus selon la couleur du point.
def gains(im, peau, blanc, autre):
    r, g, b = im[..., 0], im[..., 1], im[..., 2]
    mx, mn = im.max(-1), im.min(-1)
    wp = np.clip((r - b - 25) / 30, 0, 1) * np.clip((r - g) / 14, 0, 1) * np.clip((r - 95) / 40, 0, 1)
    wb = np.clip((mn - 135) / 30, 0, 1) * np.clip(1 - (mx - mn - 22) / 25, 0, 1)
    wb = wb * (1 - wp); wa = 1 - np.clip(wp + wb, 0, 1)
    gain = wp[..., None] * np.array(peau, np.float32) + wb[..., None] * np.array(blanc, np.float32) + wa[..., None] * np.array(autre, np.float32)
    return np.clip(im * gain, 0, 255)
corps = gains(src[:, :2048], (1.32, 1.22, 1.12), (1.22, 1.22, 1.22), (1.22, 1.22, 1.15))
chef = gains(src[:, 2048:], (1.15, 1.14, 1.08), (1.13, 1.13, 1.13), (1.05, 1.05, 1.05))
# Fond des creux des cheveux : presque noir dans la texture generee, et bien visible de derriere. Les faces du
# dessus du crane nettement plus sombres que les cheveux (leur mediane) sont repeintes pres de cette mediane ;
# les sillons entre les meches, moins sombres, restent.
pt = float(d['point'])
def remplir(Fx, x0, tex_, couleur, marge=0.2, seulement=None):
    """Peint les triangles « Fx » dans une texture de 2048 points (x0 : decalage de la piece dans la carte)."""
    for f in Fx:
        a_, b_, c_ = UV[f] * np.array([4096, -2048]) + np.array([-x0, 2048])
        xa, xb = int(min(a_[0], b_[0], c_[0])) - 2, int(max(a_[0], b_[0], c_[0])) + 3
        ya, yb = int(min(a_[1], b_[1], c_[1])) - 2, int(max(a_[1], b_[1], c_[1])) + 3
        gx, gy = np.meshgrid(np.arange(xa, xb) + 0.5, np.arange(ya, yb) + 0.5)
        den = (b_[1] - c_[1]) * (a_[0] - c_[0]) + (c_[0] - b_[0]) * (a_[1] - c_[1])
        if abs(den) < 1e-9: continue
        w0 = ((b_[1] - c_[1]) * (gx - c_[0]) + (c_[0] - b_[0]) * (gy - c_[1])) / den
        w1 = ((c_[1] - a_[1]) * (gx - c_[0]) + (a_[0] - c_[0]) * (gy - c_[1])) / den
        m = (w0 >= -marge) & (w1 >= -marge) & (1 - w0 - w1 >= -marge)
        yy, xx = np.clip(gy[m].astype(int), 0, 2047), np.clip(gx[m].astype(int), 0, 2047)
        if seulement is not None:
            g = seulement(tex_[yy, xx]); yy, xx = yy[g], xx[g]
        tex_[yy, xx] = couleur
Ft = F[tete[F].all(1)]
cT = P[Ft].mean(1)
uvm = UV[Ft].mean(1)
colT = chef[np.clip(((1 - uvm[:, 1]) * 2048).astype(int), 0, 2047), np.clip((uvm[:, 0] * 4096 - 2048).astype(int), 0, 2047)]
dessus = (cT[:, 1] > P[:, 1].max() - 30 * pt) & (colT[:, 0] > colT[:, 2] + 8) & (colT.max(1) < 150)
mediane = np.median(colT[dessus], 0)
sombres = dessus & (colT.max(1) < 0.6 * mediane.max())
# Chaque face repeinte prend la teinte des cheveux clairs les plus proches sur le crane (pas une teinte unique).
from scipy.spatial import cKDTree
clairs = dessus & (colT.max(1) > 0.9 * mediane.max())
arbre = cKDTree(cT[clairs]); _, vois = arbre.query(cT[sombres], k=12)
teintes = colT[clairs][vois].mean(1) * 0.92
for f, teinte in zip(Ft[sombres], teintes):
    remplir([f], 2048, chef, teinte, seulement=lambda c: c.max(1) < 0.8 * teinte.max())
print('cheveux : teinte mediane', mediane.round(0), '; faces repeintes', int(sombres.sum()))
# ---- Levre du col : les faces du corps rabattues sur le cou perdent leur peau d'origine (en eclats) et
# deviennent l'interieur du col, bleu sombre, qui vient toucher le cou.
menton = float(d['menton']); levre = d['levre']
def couleur_faces(tex_, Fx, x0):
    uvm = UV[Fx].mean(1)
    return tex_[np.clip(((1 - uvm[:, 1]) * 2048).astype(int), 0, 2047), np.clip((uvm[:, 0] * 4096 - x0).astype(int), 0, 2047)]
Fcol = F[~tete[F].any(1) & (P[F].mean(1)[:, 1] > menton - 0.035) & (P[F].mean(1)[:, 1] < menton - 0.005)]
cc = couleur_faces(corps, Fcol, 0); cc = cc[(cc[:, 2] > cc[:, 0] + 25)]
teinte_cou = np.median(cc, 0) * 0.72          # interieur du col, dans l'ombre
print('interieur du col', teinte_cou.round(0))
masque_l = np.zeros((2048, 2048), bool)
for f in np.where(levre[F].any(1) & ~tete[F].any(1))[0]:
    a, b, c = UV[F[f]] * np.array([4096, -2048]) + np.array([0, 2048])
    x0, x1 = int(min(a[0], b[0], c[0])) - 2, int(max(a[0], b[0], c[0])) + 3
    y0, y1 = int(min(a[1], b[1], c[1])) - 2, int(max(a[1], b[1], c[1])) + 3
    gx, gy = np.meshgrid(np.arange(x0, x1) + 0.5, np.arange(y0, y1) + 0.5)
    den = (b[1] - c[1]) * (a[0] - c[0]) + (c[0] - b[0]) * (a[1] - c[1])
    if abs(den) < 1e-9: continue
    w0 = ((b[1] - c[1]) * (gx - c[0]) + (c[0] - b[0]) * (gy - c[1])) / den
    w1 = ((c[1] - a[1]) * (gx - c[0]) + (a[0] - c[0]) * (gy - c[1])) / den
    m = (w0 >= -0.15) & (w1 >= -0.15) & (1 - w0 - w1 >= -0.15)
    masque_l[np.clip(gy[m].astype(int), 0, 2047), np.clip(gx[m].astype(int), 0, 2047)] = True
peau_l = masque_l & (corps[..., 0] > corps[..., 2] + 30) & (corps[..., 0] > corps[..., 1] + 8)
corps[ndimage.binary_dilation(peau_l, iterations=2) & masque_l] = teinte_cou
src2 = np.concatenate([corps, chef], 1)

# ---- Carte du visage recuite avec ces teintes (meme deroule que visage.py : on relit la texture aux memes points).
# visage.npz garde la position 3D de chaque pixel ; la couleur est relue par le plus proche point de surface.
img = v['img'].copy()
img = gains(img, (1.09, 1.04, 0.96), (1.13, 1.13, 1.13), (1.05, 1.05, 1.05))      # le visage, eclaire de face, sortait plus pale que le corps

# ---- Yeux, sourcils et bouche du dessin. Reperes : carte (pixels) et dessin (tete_face.png).
dessin = np.asarray(Image.open('tete_face.png').convert('RGB'), np.float32)
C = dict(oeilG=(160, 163), oeilD=(292, 158), sourcilG=(148, 122), sourcilD=(298, 116), coinG=(150, 289), coinD=(304, 285), bouche=(226, 297))
D = dict(oeilG=(445, 404), oeilD=(592.5, 404), sourcilG=(440, 367), sourcilD=(592, 365), coinG=(447, 540), coinD=(597, 534), bouche=(520, 546))
def p3(nom):
    x, y = C[nom]; return pos[int(y), int(x)]
X = pos[..., 0]; Y = pos[..., 1]
def lire_dessin(xd, yd):
    xd = np.clip(xd, 0, dessin.shape[1] - 1.001); yd = np.clip(yd, 0, dessin.shape[0] - 1.001)
    x0, y0 = xd.astype(int), yd.astype(int); fx, fy = (xd - x0)[..., None], (yd - y0)[..., None]
    return dessin[y0, x0] * (1 - fx) * (1 - fy) + dessin[y0, x0 + 1] * fx * (1 - fy) + dessin[y0 + 1, x0] * (1 - fx) * fy + dessin[y0 + 1, x0 + 1] * fx * fy
def ellipse(cx, cy, rx, ry, doux=0.45):
    gy, gx = np.mgrid[0:H_C, 0:W_C]
    dd = np.sqrt(((gx - cx) / rx) ** 2 + ((gy - cy) / ry) ** 2)
    return np.clip((1 - dd) / doux, 0, 1)
def pose(masque, xd, yd, nom):
    global img
    m = masque * plein
    col = lire_dessin(xd, yd)
    bord = (m > 0.05) & (m < 0.5)
    k = (img[bord].mean(0) + 1) / (col[bord].mean(0) + 1)          # le dessin prend la teinte de la peau autour
    print(nom, 'gain de teinte', k.round(2))
    m3 = (m * m * (3 - 2 * m))[..., None]
    img = img * (1 - m3) + np.clip(col * k, 0, 255) * m3
# Yeux et sourcils : echelle en travers d'apres l'ecart des yeux, en hauteur d'apres l'ecart oeil-sourcil.
eG, eD = p3('oeilG'), p3('oeilD'); sG, sD = p3('sourcilG'), p3('sourcilD')
ax = (D['oeilD'][0] - D['oeilG'][0]) / (eD[0] - eG[0])
ay = ((D['oeilG'][1] - D['sourcilG'][1]) + (D['oeilD'][1] - D['sourcilD'][1])) / ((sG[1] - eG[1]) + (sD[1] - eD[1]))
print('yeux : echelles', round(ax), round(ay))
ech_oeil = (ax + ay) / 2          # chaque oeil est pose sur le sien, sans deformation
for nom, e, cx_, cy_ in (('G', eG, 154, 143), ('D', eD, 295, 138)):
    xd = D['oeil' + nom][0] + (X - e[0]) * ech_oeil; yd = D['oeil' + nom][1] - (Y - e[1]) * ech_oeil
    pose(ellipse(cx_, cy_, 74, 50), xd, yd, 'oeil ' + nom)
# Bouche : echelle d'apres l'ecart des coins, la meme en hauteur.
cG, cD = p3('coinG'), p3('coinD')
am = (D['coinD'][0] - D['coinG'][0]) / (cD[0] - cG[0])
xm, ym = (cG[0] + cD[0]) / 2, (cG[1] + cD[1]) / 2
xd = (D['coinG'][0] + D['coinD'][0]) / 2 + (X - xm) * am; yd = (D['coinG'][1] + D['coinD'][1]) / 2 - (Y - ym) * am
print('bouche : echelle', round(am))
pose(ellipse(226, 296, 112, 40), xd, yd, 'bouche')
# Les trous de la carte prennent la couleur du voisin le plus proche (pas de bord sombre de loin), puis nettete.
_, (iy, ix) = ndimage.distance_transform_edt(~plein, return_indices=True)
img = img[iy, ix]
flou = ndimage.gaussian_filter(img, (1.2, 1.2, 0))
img = np.clip(img + 0.6 * (img - flou), 0, 255)

# ---- Image finale.
atlas = np.zeros((A_H, A_W, 3), np.float32); atlas[:] = (120, 120, 120)
def reduit(a):
    return np.asarray(Image.fromarray(a.astype(np.uint8)).resize((COTE, COTE), Image.LANCZOS), np.float32)
atlas[:COTE, :COTE] = reduit(corps); atlas[:COTE, COTE:] = reduit(chef)
bande = np.asarray(Image.fromarray(img.astype(np.uint8)).resize((W_C + 2 * MARGE, H_C + 2 * MARGE), Image.NEAREST), np.float32)
atlas[COTE:COTE + H_C + 2 * MARGE, :W_C + 2 * MARGE] = bande
atlas[COTE + MARGE:COTE + MARGE + H_C, MARGE:MARGE + W_C] = img
Image.fromarray(atlas.astype(np.uint8)).save('modele_couleurs.png')

# ---- Maillage : les faces du visage recoivent des sommets a elles, places dans la carte.
uv = np.stack([UV[:, 0], 1 - (1 - UV[:, 1]) * COTE / A_H], 1)
fv = np.unique(F[dans]); nouv = np.full(len(P), -1); nouv[fv] = len(P) + np.arange(len(fv))
uvv = np.stack([(MARGE + uvc[fv, 0]) / A_W, 1 - (COTE + MARGE + uvc[fv, 1]) / A_H], 1)
P2 = np.vstack([P, P[fv]]); UV2 = np.vstack([uv, uvv]); F2 = F.copy(); F2[dans] = nouv[F[dans]]
visage = np.zeros(len(P2), bool); visage[len(P):] = True
tete2 = np.concatenate([tete, tete[fv]])
use = np.unique(F2); inv = np.full(len(P2), -1); inv[use] = np.arange(len(use))
np.savez('modele.npz', P=P2[use], F=inv[F2], UV=UV2[use], tete=tete2[use], visage=visage[use],
         reperes=np.array([[MARGE + C[k][0], COTE + MARGE + C[k][1]] for k in ('sourcilG', 'sourcilD', 'oeilG', 'oeilD', 'coinG', 'coinD', 'bouche')], np.float64))
Image.fromarray(img.astype(np.uint8)).resize((W_C * 2, H_C * 2), Image.LANCZOS).save('visage_final.png')
print('sommets', len(use), 'faces', len(F2))
