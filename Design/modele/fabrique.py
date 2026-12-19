# Fabrique le personnage du jeu à partir de la forme 3D générée et de la planche validée :
# nettoyage, allègement, couleurs projetées depuis les dessins, squelette, poids, export pour Unity.
# Usage : python fabrique.py <dossier de sortie Unity>
import sys, json, struct
import numpy as np, trimesh
from PIL import Image
from scipy import ndimage as ndi
from scipy.signal import fftconvolve
import fast_simplification

OUT = sys.argv[1] if len(sys.argv) > 1 else '.'
TARGET_FACES = 46000
HEIGHT = 1.80

# ------------------------------------------------------------------ Maillage
raw = trimesh.load('leo_forme.glb', force='mesh')
main = max(raw.split(only_watertight=False), key=lambda c: len(c.faces))
V0 = np.asarray(main.vertices, dtype=np.float64)
F0 = np.asarray(main.faces)
print('forme nettoyee', len(V0), len(F0))

ymin, ymax = V0[:, 1].min(), V0[:, 1].max()
CX, CZ = -0.013, -0.030
dense = np.vstack([V0, V0[F0].mean(1)])

# ------------------------------------------------------------------ Allègement
reduction = 1.0 - TARGET_FACES / len(F0)
V, F = fast_simplification.simplify(V0.astype(np.float32), F0.astype(np.int32), target_reduction=reduction)
V = V.astype(np.float64); F = F.astype(np.int64)
light = trimesh.Trimesh(V, F, process=False)
print('allege', len(V), len(F), 'etanche', light.is_watertight)
N = np.asarray(light.vertex_normals)
FN = np.asarray(light.face_normals)
FC = V[F].mean(1)

# ------------------------------------------------------------------ Squelette (repère du maillage)
def slice_parts(y, half=0.006):
    sel = dense[np.abs(dense[:, 1] - y) < half]
    xs = np.sort(sel[:, 0])
    gaps = np.where(np.diff(xs) > 0.02)[0]
    return sel, np.split(xs, gaps + 1)


def arm_center(y, side):
    sel, _ = slice_parts(y)
    a = sel[(sel[:, 0] - CX) * side > 0.215] if y > 0.1 else sel[(sel[:, 0] - CX) * side > 0.30]
    return np.array([(a[:, 0].min() + a[:, 0].max()) / 2, y, (a[:, 2].min() + a[:, 2].max()) / 2])


def leg_center(y, side):
    sel, _ = slice_parts(y)
    a = sel[((sel[:, 0] - CX) * side > 0) & (np.abs(sel[:, 0] - CX) < 0.30)]
    return np.array([(a[:, 0].min() + a[:, 0].max()) / 2, y, (a[:, 2].min() + a[:, 2].max()) / 2])


J = {}
HIP_Y, KNEE_Y, ANKLE_Y = -0.02, -0.405, -0.905
WAIST_Y, NECK_Y = 0.13, 0.70
SHOULDER_Y = 0.555
J['pelvis'] = np.array([CX, HIP_Y, CZ])
J['waist'] = np.array([CX, WAIST_Y, CZ])
J['neck'] = np.array([CX, NECK_Y, CZ - 0.004])
J['headTop'] = np.array([CX, ymax, CZ])
for side, tag in ((1, 'L'), (-1, 'R')):   # +x du maillage = gauche du personnage
    knee = leg_center(KNEE_Y, side); ankle = leg_center(ANKLE_Y + 0.06, side); ankle[1] = ANKLE_Y
    top = leg_center(-0.16, side)
    J['hip' + tag] = np.array([top[0] * 0.5 + (CX + side * 0.105) * 0.5, HIP_Y, CZ])
    J['knee' + tag] = knee
    J['ankle' + tag] = ankle
    foot = dense[(dense[:, 1] < -0.94) & ((dense[:, 0] - CX) * side > 0)]
    mean = foot[:, [0, 2]].mean(0)
    cov = np.cov((foot[:, [0, 2]] - mean).T)
    w, vec = np.linalg.eigh(cov)
    axis = vec[:, -1]
    if axis[1] < 0: axis = -axis
    J['toeDir' + tag] = np.array([axis[0], 0.0, axis[1]])
    J['toe' + tag] = np.array([mean[0] + axis[0] * 0.17, ymin, mean[1] + axis[1] * 0.17])
    # Bras : droite ajustée sur les centres de coupes, prolongée jusqu'à l'épaule et la paume.
    ys = np.linspace(-0.05, 0.28, 12)
    cs = np.array([arm_center(y, side) for y in ys])
    px = np.polyfit(cs[:, 1], cs[:, 0], 1); pz = np.polyfit(cs[:, 1], cs[:, 2], 1)
    at = lambda y: np.array([np.polyval(px, y), y, np.polyval(pz, y)])
    shoulder = at(SHOULDER_Y)
    shoulder[0] = CX + side * max(abs(shoulder[0] - CX), 0.2)
    shoulder[2] = cs[-1, 2] * 0.5 + CZ * 0.5
    palm = arm_center(-0.115, side)
    J['shoulder' + tag] = shoulder
    J['palm' + tag] = palm
    mid = (shoulder + palm) / 2
    J['elbow' + tag] = arm_center(mid[1], side)
    tips = dense[((dense[:, 0] - CX) * side > 0.30) & (dense[:, 1] < -0.1) & (dense[:, 1] > -0.4)]
    J['tip' + tag] = np.array([tips[:, 0].mean(), tips[:, 1].min(), tips[:, 2].mean()])

for k in sorted(J):
    print('  ', k, np.round(J[k], 3))

# ------------------------------------------------------------------ Régions et poids
# Os : 0 bassin, 1 buste, 2 tête, 3/4 cuisse G/D, 5/6 tibia G/D, 7/8 pied G/D, 9/10 bras G/D, 11/12 avant-bras G/D.
BONES = ['bassin', 'buste', 'tete', 'cuisseG', 'cuisseD', 'tibiaG', 'tibiaD', 'piedG', 'piedD', 'brasG', 'brasD', 'avantBrasG', 'avantBrasD']
CROTCH_Y = -0.115


def region_of(Q):
    x = Q[:, 0] - CX; y = Q[:, 1]
    region = np.zeros(len(Q), int)
    region[y >= WAIST_Y + 0.03] = 1
    region[y >= NECK_Y] = 2
    for side, off in ((1, 0), (-1, 1)):
        tag = 'L' if side > 0 else 'R'
        s_ = x * side > 0
        leg = s_ & (y < CROTCH_Y) & (np.abs(x) < 0.30)
        hip, knee = J['hip' + tag], J['knee' + tag]
        region[leg] = 3 + off
        d = (knee - hip) / np.linalg.norm(knee - hip)
        region[leg & (((Q - knee) @ d) > 0)] = 5 + off
        region[leg & (y < ANKLE_Y + 0.035)] = 7 + off
        bound = np.where(y > 0.1, 0.212, 0.30)
        arm = s_ & (np.abs(x) > bound) & (y > -0.25) & (y < 0.66)
        sh, el = J['shoulder' + tag], J['elbow' + tag]
        region[arm] = 9 + off
        d = (J['palm' + tag] - sh) / np.linalg.norm(J['palm' + tag] - sh)
        region[arm & (((Q - el) @ d) > 0)] = 11 + off
    return region


Wv = np.zeros((len(V), len(BONES)))
Wv[np.arange(len(V)), region_of(V)] = 1.0
edges = light.edges_unique
for it in range(9):
    acc = Wv.copy()
    np.add.at(acc, edges[:, 0], Wv[edges[:, 1]])
    np.add.at(acc, edges[:, 1], Wv[edges[:, 0]])
    Wv = acc / acc.sum(1, keepdims=True)
vy = V[:, 1]; vx = V[:, 0] - CX
for side, off in ((1, 0), (-1, 1)):
    shoe = (vy < -0.93) & (vx * side > 0)
    Wv[shoe] = 0; Wv[shoe, 7 + off] = 1
head = vy > 0.76
Wv[head] = 0; Wv[head, 2] = 1
dense_region = region_of(dense)

# ------------------------------------------------------------------ Dessins et alignement
sheet = Image.open('../propositions/B_stylise_personnage.png').convert('RGB')
BOXES = {'face': (60, 0, 950, 1530), 'dos': (1700, 0, 2640, 1530), 'profil': (1050, 0, 1560, 1530)}
AXES = {'face': (0, 1.0), 'dos': (0, -1.0), 'profil': (2, 1.0)}
images = {k: np.asarray(sheet.crop(b)).astype(np.float32) for k, b in BOXES.items()}
# Morceaux alignés séparément : bassin et buste ensemble, puis chaque os.
PART_OF_BONE = np.array([0, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11])
NPARTS = 12


def score_map(im):
    """+1 : personnage sûr (couleur franche ou blanc vif) ; -1 : fond ; 0 : ombres et gris douteux."""
    bg = np.median(np.concatenate([im[:40, :40].reshape(-1, 3), im[:40, -40:].reshape(-1, 3)]), axis=0)
    dist = np.sqrt(((im - bg) ** 2).sum(-1))
    chroma = im.max(-1) - im.min(-1)
    g = np.zeros(im.shape[:2], np.float32)
    g[(chroma > 30) | ((chroma <= 30) & (im.mean(-1) > bg.mean() + 28))] = 1.0
    g[dist < 10] = -1.0
    return g, bg


def raster(u, v, shape):
    h, w = shape
    ui, vi = np.round(u).astype(int), np.round(v).astype(int)
    ok = (ui >= 0) & (ui < w) & (vi >= 0) & (vi < h)
    s_ = np.zeros((h, w), bool)
    s_[vi[ok], ui[ok]] = True
    s_ = ndi.binary_closing(s_, iterations=3)
    return ndi.binary_fill_holes(s_)


def fit_global(name, pts, kxs, kys, rows=None):
    im = images[name]
    axis, sign = AXES[name]
    g, _ = score_map(im)
    if rows is not None:
        g = g.copy(); g[rows[1]:] = 0; g[:rows[0]] = 0
    gh = np.where(g > 0, 2.0, g)[::2, ::2]    # couvrir le personnage compte double : ni trop petit, ni trop grand
    best = None
    for kx in kxs:
        for ky in (kys if kys is not None else [kx]):
            a = kx * sign * pts[:, axis] / 2; b = -ky * pts[:, 1] / 2
            a0, b0 = a.min(), b.min()
            sw, sh = int(a.max() - a0) + 8, int(b.max() - b0) + 8
            sil = raster(a - a0 + 4, b - b0 + 4, (sh, sw)).astype(np.float32)
            corr = fftconvolve(gh, sil[::-1, ::-1], mode='full')
            iy, ix = np.unravel_index(np.argmax(corr), corr.shape)
            val = corr[iy, ix]
            ox, oy = 2 * (ix - (sw - 1) - a0 + 4), 2 * (iy - (sh - 1) - b0 + 4)
            if best is None or val > best[0]:
                best = (val, kx, ky, ox, oy)
    print(name, 'alignement global', [round(float(x), 3) for x in best])
    return best[1:]


params = {}; part_offsets = {}
for name in ('face', 'dos'):
    params[name] = fit_global(name, dense, np.arange(660, 735, 5), np.arange(680, 755, 5))
head_pts = dense[dense[:, 1] > 0.66]
params['profil'] = fit_global('profil', head_pts, np.linspace(640, 740, 26), None, rows=(0, 330))
part_offsets['profil'] = np.zeros((NPARTS, 2))


def base_project(name, pts):
    kx, ky, ox, oy = params[name]
    axis, sign = AXES[name]
    return ox + kx * sign * pts[:, axis], oy - ky * pts[:, 1]


# Alignement par morceaux : chaque morceau glisse pour couvrir le personnage que les autres ne couvrent pas.
RANGE = 46
for name in ('face', 'dos'):
    g, _ = score_map(images[name])
    h, w = g.shape
    u0, v0 = base_project(name, dense)
    dpart = PART_OF_BONE[dense_region]
    off = np.zeros((NPARTS, 2))
    sils = [None] * NPARTS
    def sil_of(p):
        sel = dpart == p
        return raster(u0[sel] + off[p, 0], v0[sel] + off[p, 1], (h, w))
    for p in range(NPARTS): sils[p] = sil_of(p)
    for sweep in range(3):
        for p in range(NPARTS):
            others = np.zeros((h, w), bool)
            for q in range(NPARTS):
                if q != p: others |= sils[q]
            target = g * (~others)
            sel = dpart == p
            base = raster(u0[sel], v0[sel], (h, w))
            ys_, xs_ = np.where(base)
            y0, y1, x0, x1 = ys_.min(), ys_.max() + 1, xs_.min(), xs_.max() + 1
            tile = base[y0:y1, x0:x1].astype(np.float32)
            # Fenêtre de l'image autour du morceau, assez large pour tous les décalages essayés.
            pad = RANGE
            T = np.zeros((y1 - y0 + 2 * pad, x1 - x0 + 2 * pad), np.float32)
            sy0, sx0 = y0 - pad, x0 - pad
            yy0, yy1 = max(sy0, 0), min(y1 + pad, h); xx0, xx1 = max(sx0, 0), min(x1 + pad, w)
            T[yy0 - sy0:yy1 - sy0, xx0 - sx0:xx1 - sx0] = target[yy0:yy1, xx0:xx1]
            corr = fftconvolve(T, tile[::-1, ::-1], mode='valid')    # (2*pad+1, 2*pad+1)
            dy, dx = np.mgrid[-pad:pad + 1, -pad:pad + 1]
            val = corr / tile.sum() - 0.0025 * np.sqrt(dx * dx + dy * dy)
            iy, ix = np.unravel_index(np.argmax(val), val.shape)
            off[p] = (dx[iy, ix], dy[iy, ix])
            sils[p] = sil_of(p)
    part_offsets[name] = off
    print(name, 'decalages par morceau', off.astype(int).tolist())


def project(name, pts, weights=None, regions=None):
    """Position dans le dessin. « weights » : poids par os (décalage fondu) ; sinon « regions » : os de chaque point."""
    u, v = base_project(name, pts)
    off = part_offsets[name][PART_OF_BONE]            # par os
    if weights is not None:
        d = weights @ off
    else:
        d = off[regions]
    return u + d[:, 0], v + d[:, 1]


# Contrôle : contour du maillage aligné, en rouge sur chaque dessin. Et cartes de couleurs sûres.
ctrl = []; charts = {}
for name in ('face', 'dos', 'profil'):
    im = images[name]
    pts = dense if name != 'profil' else head_pts
    reg = dense_region if name != 'profil' else dense_region[dense[:, 1] > 0.66]
    u, v = project(name, pts, regions=reg)
    sil = raster(u, v, im.shape[:2])
    edge = sil ^ ndi.binary_erosion(sil, iterations=2)
    c = im.copy(); c[edge] = (255, 0, 0)
    ctrl.append(c)
    g, bg = score_map(im)
    inner = ndi.binary_erosion(sil, iterations=5)    # le liseré clair du bord du dessin n'est pas repris
    near_edge = inner & ~ndi.binary_erosion(sil, iterations=9)
    neutral = (im.max(-1) - im.min(-1)) < 14
    darker = im.mean(-1) < bg.mean() + 6
    trusted = inner & ~(near_edge & neutral & darker)
    _, (iy, ix) = ndi.distance_transform_edt(~trusted, return_indices=True)
    charts[name] = im[iy, ix]
wtot = sum(c.shape[1] for c in ctrl)
canvas = np.zeros((1530, wtot, 3), np.uint8); x = 0
for c in ctrl:
    canvas[:, x:x + c.shape[1]] = c.astype(np.uint8); x += c.shape[1]
Image.fromarray(canvas).resize((wtot // 2, 765), Image.LANCZOS).save('controle_alignement.png')

# Tête : une seule carte déroulée autour de l'axe de la tête (angle en travers, hauteur en long).
# Chaque point de la carte prend sa couleur dans les trois dessins, fondus selon l'angle : pas de couture.
HEAD_Y0, HEAD_Y1 = 0.705, 0.99
HEAD_AX, HEAD_AZ = CX, -0.03
TH0, TH1 = -200.0, 200.0                     # 20° de marge de chaque côté pour les faces à cheval sur la nuque
HEAD_W, HEAD_H = 1100, 512
hp = dense[dense[:, 1] > HEAD_Y0 - 0.02]
h_th = np.degrees(np.arctan2(hp[:, 0] - HEAD_AX, hp[:, 2] - HEAD_AZ))
h_r = np.hypot(hp[:, 0] - HEAD_AX, hp[:, 2] - HEAD_AZ)
RW, RH = 180, 96                             # carte du rayon extérieur de la tête
rmap = np.full((RH, RW), -1.0)
ti = np.clip(((h_th + 180.0) / 360.0 * RW).astype(int), 0, RW - 1)
yi = np.clip(((hp[:, 1] - HEAD_Y0) / (HEAD_Y1 - HEAD_Y0) * RH).astype(int), 0, RH - 1)
np.maximum.at(rmap, (yi, ti), h_r)
hole = rmap < 0
_, (hy, hx) = ndi.distance_transform_edt(hole, return_indices=True)
rmap = rmap[hy, hx]
rmap = ndi.gaussian_filter(np.concatenate([rmap, rmap, rmap], axis=1), (1.0, 1.5))[:, RW:2 * RW]
tt, yy = np.meshgrid(np.linspace(TH0, TH1, HEAD_W), np.linspace(HEAD_Y1, HEAD_Y0, HEAD_H))
tw = (tt + 180.0) % 360.0 - 180.0
rr = ndi.map_coordinates(rmap, [(yy - HEAD_Y0) / (HEAD_Y1 - HEAD_Y0) * RH - 0.5, (tw + 180.0) / 360.0 * RW - 0.5],
                         order=1, mode='grid-wrap')
pts_h = np.stack([HEAD_AX + rr * np.sin(np.radians(tw)), yy, HEAD_AZ + rr * np.cos(np.radians(tw))], axis=-1).reshape(-1, 3)
reg_h = np.full(len(pts_h), 2)

def sample(name, pts):
    u, v = project(name, pts, regions=reg_h)
    im = charts[name]
    ui = np.clip(np.round(u).astype(int), 0, im.shape[1] - 1); vi = np.clip(np.round(v).astype(int), 0, im.shape[0] - 1)
    return im[vi, ui]

def smooth(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)

ab = np.abs(tw).reshape(-1)
w_front = 1 - smooth(40, 72, ab)
w_back = smooth(108, 138, ab)
w_side = 1 - w_front - w_back
head_chart = (sample('face', pts_h) * w_front[:, None] + sample('profil', pts_h) * w_side[:, None]
              + sample('dos', pts_h) * w_back[:, None]).reshape(HEAD_H, HEAD_W, 3)
Image.fromarray(head_chart.astype(np.uint8)).save('apercu_carte_tete.png')

order = ('face', 'dos', 'profil')
offsets = {}; x = 0
for name in order:
    offsets[name] = x; x += charts[name].shape[1]
HEAD_X = x
ATLAS_W, ATLAS_H = x + HEAD_W, 1530
atlas = np.zeros((ATLAS_H, ATLAS_W, 3), np.uint8)
atlas[:, :HEAD_X] = np.concatenate([charts[n] for n in order], axis=1).astype(np.uint8)
atlas[:HEAD_H, HEAD_X:] = head_chart.astype(np.uint8)
atlas[HEAD_H:, HEAD_X:] = head_chart[-1:].astype(np.uint8).mean(axis=1, keepdims=True)

# ------------------------------------------------------------------ Choix du dessin pour chaque face
def depth_map(name, pts, farthest_sign, depth_axis):
    """Profondeur visible depuis une vue : valeur extrême de l'axe de profondeur en chaque pixel (demi-résolution)."""
    u, v = project(name, pts, regions=dense_region)
    h, w = images[name].shape[0] // 2, images[name].shape[1] // 2
    ui, vi = (u / 2).astype(int), (v / 2).astype(int)
    ok = (ui >= 0) & (ui < w) & (vi >= 0) & (vi < h)
    d = pts[:, depth_axis] * farthest_sign
    m = np.full((h, w), -1e9)
    np.maximum.at(m, (vi[ok], ui[ok]), d[ok])
    return ndi.maximum_filter(m, size=3)


def visible(name, centers, farthest_sign, depth_axis, dmap, tol=0.02):
    u, v = project(name, centers, regions=face_region)
    h, w = dmap.shape
    ui = np.clip((u / 2).astype(int), 0, w - 1); vi = np.clip((v / 2).astype(int), 0, h - 1)
    return centers[:, depth_axis] * farthest_sign >= dmap[vi, ui] - tol


face_region = region_of(FC)
d_front = depth_map('face', dense, 1.0, 2)
d_back = depth_map('dos', dense, -1.0, 2)
vis_front = visible('face', FC, 1.0, 2, d_front)
vis_back = visible('dos', FC, -1.0, 2, d_back)
s_front = np.clip(FN[:, 2], 0, 1) * vis_front
s_back = np.clip(-FN[:, 2], 0, 1) * vis_back
# Le profil ne sert qu'à la tête ; le même dessin sert aux deux côtés.
is_head = FC[:, 1] > 0.70
s_side = np.zeros(len(F))
scores = np.stack([s_front, s_back, s_side], axis=1)
choice = np.argmax(scores, axis=1)
none = scores.max(1) <= 0
choice[none] = np.where(FN[none, 2] >= 0, 0, 1)
# Lissage : une face isolée prend le dessin de ses voisines.
adj = light.face_adjacency
for _ in range(2):
    votes = np.zeros((len(F), 3))
    np.add.at(votes, (adj[:, 0], choice[adj[:, 1]]), 1)
    np.add.at(votes, (adj[:, 1], choice[adj[:, 0]]), 1)
    votes[np.arange(len(F)), choice] += 1.5
    choice = np.argmax(votes, axis=1)
# Tête : le dessin est choisi par l'angle autour de la tête (face, côtés, dos), sans tenir compte
# des normales : les limites sont nettes et le visage vient en entier du dessin de face.
head_faces = V[F][:, :, 1].min(1) > HEAD_Y0 + 0.012
vth = np.degrees(np.arctan2(V[:, 0] - HEAD_AX, V[:, 2] - HEAD_AZ))
fth = vth[F]
straddle = (fth.max(1) - fth.min(1)) > 180
choice[head_faces] = 3
choice[head_faces & straddle] = 4
print('faces par dessin', np.bincount(choice, minlength=5))

# Sommets dédoublés aux coutures entre dessins.
corner_v = F.reshape(-1)
corner_c = np.repeat(choice, 3)
keys = corner_v * 5 + corner_c
uniq, inv = np.unique(keys, return_inverse=True)
nv = uniq // 5; nc = uniq % 5
P = V[nv]; NN = N[nv]
UV = np.zeros((len(uniq), 2))
for ci, name in enumerate(order):
    sel = nc == ci
    u, v = project(name, P[sel], weights=Wv[nv][sel])
    UV[sel, 0] = (offsets[name] + np.clip(u, 1, charts[name].shape[1] - 2)) / ATLAS_W
    UV[sel, 1] = 1.0 - np.clip(v, 1, ATLAS_H - 2) / ATLAS_H
for ci in (3, 4):
    sel = nc == ci
    th = vth[nv][sel]
    if ci == 4:
        th = np.where(th < 0, th + 360.0, th)          # la face entière du même côté de la couture
        th = np.where(th > TH1, th - 360.0, th)
    u = (th - TH0) / (TH1 - TH0) * (HEAD_W - 1)
    v = (HEAD_Y1 - P[sel][:, 1]) / (HEAD_Y1 - HEAD_Y0) * (HEAD_H - 1)
    UV[sel, 0] = (HEAD_X + np.clip(u, 1, HEAD_W - 2)) / ATLAS_W
    UV[sel, 1] = 1.0 - np.clip(v, 1, HEAD_H - 2) / ATLAS_H
TRI = inv.reshape(-1, 3)
print('sommets finaux', len(P))

W = Wv[nv]
idx = np.argsort(-W, axis=1)[:, :4]
wts = np.take_along_axis(W, idx, axis=1)
wts[wts < 0.02] = 0
wts /= wts.sum(1, keepdims=True)

# ------------------------------------------------------------------ Passage au repère du jeu
# Mètres, pieds au sol, x vers la droite du personnage, z devant lui (repère main gauche d'Unity).
S = HEIGHT / (ymax - ymin)
def to_game(p):
    p = np.atleast_2d(p)
    return np.stack([-(p[:, 0] - CX) * S, (p[:, 1] - ymin) * S, (p[:, 2] - CZ) * S], axis=1)
def dir_game(d):
    return [float(-d[0]), float(d[1]), float(d[2])]

Pg = to_game(P)
Ng = np.stack([-NN[:, 0], NN[:, 1], NN[:, 2]], axis=1)
TRIg = TRI[:, [0, 2, 1]]
# Dans le jeu : D = droite du personnage (+x), G = gauche. Dans le maillage, « L » était +x du fichier = gauche.
joints = {}
for k, val in J.items():
    if k.startswith('toeDir'):
        joints[k] = dir_game(val)
    else:
        joints[k] = [float(c) for c in to_game(val)[0]]
meta = {'height': HEIGHT, 'bones': BONES, 'vertexCount': int(len(Pg)), 'indexCount': int(TRIg.size),
        'joints': [{'name': k, 'x': v[0], 'y': v[1], 'z': v[2]} for k, v in sorted(joints.items())]}

blob = struct.pack('<4sii', b'DOPM', len(Pg), TRIg.size)
blob += Pg.astype('<f4').tobytes() + Ng.astype('<f4').tobytes() + UV.astype('<f4').tobytes()
blob += idx.astype('u1').tobytes() + wts.astype('<f4').tobytes() + TRIg.astype('<i4').tobytes()
open(f'{OUT}/leo_maillage.bytes', 'wb').write(blob)
json.dump(meta, open(f'{OUT}/leo_squelette.json', 'w'), indent=1)
Image.fromarray(atlas).save('leo_couleurs.png')
open(f'{OUT}/leo_couleurs.bytes', 'wb').write(open('leo_couleurs.png', 'rb').read())    # PNG lu par le jeu au lancement
Image.fromarray(atlas).save('leo_couleurs.png')
print('ecrit', len(blob), 'octets', 'atlas', atlas.shape)

# ------------------------------------------------------------------ Aperçu
tex = atlas.astype(np.float32)
samples, fidx = trimesh.sample.sample_surface(trimesh.Trimesh(Pg, TRIg, process=False), 900000)
tri = TRIg[fidx]
a, b, c = Pg[tri[:, 0]], Pg[tri[:, 1]], Pg[tri[:, 2]]
v0, v1, v2 = b - a, c - a, samples - a
d00 = (v0 * v0).sum(1); d01 = (v0 * v1).sum(1); d11 = (v1 * v1).sum(1); d20 = (v2 * v0).sum(1); d21 = (v2 * v1).sum(1)
den = d00 * d11 - d01 * d01 + 1e-20
bv = (d11 * d20 - d01 * d21) / den; bw = (d00 * d21 - d01 * d20) / den; bu = 1 - bv - bw
uv = UV[tri[:, 0]] * bu[:, None] + UV[tri[:, 1]] * bv[:, None] + UV[tri[:, 2]] * bw[:, None]
px = np.clip((uv[:, 0] * ATLAS_W).astype(int), 0, ATLAS_W - 1); py = np.clip(((1 - uv[:, 1]) * ATLAS_H).astype(int), 0, ATLAS_H - 1)
col = tex[py, px]
bone_col = np.array([[230, 60, 60], [60, 160, 230], [240, 220, 60], [80, 200, 90], [200, 90, 200], [250, 150, 40], [40, 200, 200],
                     [150, 150, 150], [90, 90, 90], [240, 120, 160], [120, 100, 240], [160, 230, 80], [230, 180, 120]], np.float32)
wcol_v = (wts[:, :, None] * bone_col[idx]).sum(1)
wcol = wcol_v[tri[:, 0]] * bu[:, None] + wcol_v[tri[:, 1]] * bv[:, None] + wcol_v[tri[:, 2]] * bw[:, None]
SZ = 900
def view(colors, ax_u, sign_u, ax_d, sign_d, zoom=1.0, cy=0.9):
    img = np.full((SZ, SZ, 3), 60, np.uint8)
    u = (samples[:, ax_u] * sign_u / (1.95 / zoom) + 0.5) * SZ
    w_ = (0.5 - (samples[:, 1] - cy) / (1.95 / zoom)) * SZ
    order_ = np.argsort(samples[:, ax_d] * sign_d)
    ui, wi = u[order_].astype(int), w_[order_].astype(int)
    ok = (ui >= 0) & (ui < SZ) & (wi >= 0) & (wi < SZ)
    img[wi[ok], ui[ok]] = colors[order_][ok].astype(np.uint8)
    return img
row1 = np.hstack([view(col, 0, -1, 2, 1), view(col, 2, -1, 0, 1), view(col, 0, 1, 2, -1), view(col, 2, 1, 0, -1)])
Image.fromarray(row1).save('apercu_couleurs.png')
row2 = np.hstack([view(col, 0, -1, 2, 1, 4.2, 1.6), view(col, 2, -1, 0, 1, 4.2, 1.6), view(col, 0, 1, 2, -1, 4.2, 1.6), view(col, 2, 1, 0, -1, 4.2, 1.6)])
Image.fromarray(row2).save('apercu_tete.png')
# Squelette par-dessus les poids.
img = view(wcol, 0, -1, 2, 1)
from PIL import ImageDraw
pim = Image.fromarray(np.hstack([img, view(wcol, 2, -1, 0, 1), view(wcol, 0, 1, 2, -1)])); dr = ImageDraw.Draw(pim)
def pt(name, panel=0):
    p = np.array(joints[name])
    if panel == 0: uu = (p[0] * -1 / 1.95 + 0.5) * SZ
    else: uu = (p[2] * -1 / 1.95 + 0.5) * SZ + SZ
    return (uu, (0.5 - (p[1] - 0.9) / 1.95) * SZ)
chains = [['pelvis', 'waist', 'neck', 'headTop']] + [[f'hip{t}', f'knee{t}', f'ankle{t}', f'toe{t}'] for t in 'LR'] + [[f'shoulder{t}', f'elbow{t}', f'palm{t}', f'tip{t}'] for t in 'LR']
for panel in (0, 1):
    for ch in chains:
        dr.line([pt(n, panel) for n in ch], fill=(255, 255, 255), width=3)
        for n in ch:
            q = pt(n, panel); dr.ellipse([q[0] - 5, q[1] - 5, q[0] + 5, q[1] + 5], fill=(0, 0, 0))
pim.save('apercu_squelette.png')
