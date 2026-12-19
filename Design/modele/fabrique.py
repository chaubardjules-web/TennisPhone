# Fabrique le personnage du jeu à partir de la forme 3D générée et de la planche validée :
# nettoyage, allègement, couleurs projetées depuis les dessins, squelette, poids, export pour Unity.
# Usage : python fabrique.py <dossier de sortie Unity>
# Écrit dans ce dossier leo_maillage.bytes, leo_squelette.json et leo_couleurs.bytes ; ici, les images de contrôle
# (apercu_*.png, controle_alignement.png), la carte leo_couleurs.png et leo_zones.png (lu par variantes.py, à
# relancer ensuite pour les variantes de couleurs).
import sys, json, struct, time
import numpy as np, trimesh
from PIL import Image
from scipy import ndimage as ndi
from scipy.signal import fftconvolve
from scipy.spatial import cKDTree
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import connected_components
import fast_simplification
from rendu import Rendu

OUT = sys.argv[1] if len(sys.argv) > 1 else '.'
T0 = time.time()
def etape(nom):
    print(f'[{time.time() - T0:5.0f} s] {nom}', flush=True)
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

etape('dessins et alignement')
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


def fond_du_dessin(im, bg, ligne_sol):
    """Fond du dessin : pixels de la couleur du fond reliés au bord de l'image ; sous « ligne_sol » (les
    chevilles), les gris plus sombres aussi : l'ombre au sol. Le liseré clair autour du personnage n'en est pas."""
    ecart = np.sqrt(((im - bg) ** 2).sum(-1))
    terne = (im.max(-1) - im.min(-1)) < 14
    clair = im.mean(-1)
    ombre = terne & (clair < bg.mean() + 8) & (clair > 60)
    ombre[:ligne_sol] = False
    proche = (ecart < 26) | ombre
    lab, _ = ndi.label(proche)
    bord = np.unique(np.concatenate([lab[0], lab[-1], lab[:, 0], lab[:, -1]]))
    return np.isin(lab, bord[bord > 0])


# Contrôle : contour du maillage aligné, en rouge sur chaque dessin. Et cartes de couleurs sûres.
# « charts » : cartes du corps (le fond et le liseré du dessin n'y sont jamais repris).
# « charts_tete » : cartes d'origine, lues seulement pour dérouler la tête.
# « prof » : distance en pixels au fond du dessin. « flou » : dessin adouci, sans le fond.
LISERE = 4
ctrl = []; charts = {}; charts_tete = {}; prof = {}; flou = {}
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
    charts_tete[name] = im[iy, ix]
    if name == 'profil':
        charts[name] = charts_tete[name]
        continue
    ligne_sol = int(base_project(name, np.array([[0.0, ANKLE_Y + 0.035, 0.0]]))[1][0])
    prof[name] = ndi.distance_transform_edt(~fond_du_dessin(im, bg, ligne_sol))
    trusted &= prof[name] >= LISERE
    _, (iy, ix) = ndi.distance_transform_edt(~trusted, return_indices=True)
    charts[name] = im[iy, ix]
    poids_flou = ndi.gaussian_filter(trusted.astype(np.float32), 2.0)
    flou[name] = np.stack([ndi.gaussian_filter(im[..., k] * trusted, 2.0) for k in range(3)], axis=-1) / np.maximum(poids_flou, 1e-3)[..., None]
    flou[name] = np.where(poids_flou[..., None] > 0.05, flou[name], charts[name])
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
    im = charts_tete[name]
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

etape('choix du dessin pour chaque face')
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
# Corps : dessin de face pour les faces tournées vers l'avant, de dos pour les autres. La tête a sa carte.
adj = light.face_adjacency
head_faces = V[F][:, :, 1].min(1) > HEAD_Y0 + 0.012
vth = np.degrees(np.arctan2(V[:, 0] - HEAD_AX, V[:, 2] - HEAD_AZ))
fth = vth[F]
straddle = (fth.max(1) - fth.min(1)) > 180

# ------------------------------------------------------------------ Faces mal vues par les dessins
# Flancs, dessous de bras, mains, dessus d'épaules, entrejambe : le dessin de face ou de dos y est vu en
# enfilade (couleurs étirées), caché, ou tombe sur le liseré et le fond du dessin. Ces faces ne lisent plus
# les dessins. Elles sont rangées, par morceaux d'un seul tenant (peu de sommets dédoublés), dans la partie
# libre de la carte, sous la tête, et chaque pixel y reçoit une couleur lisse : celle des points bien vus du
# même membre, à la même hauteur le long du membre (une manche reste une manche, un ourlet reste à sa place),
# fondue entre le dessin de face et le dessin de dos selon l'orientation de la surface.
RASANT = 0.35          # |normale·z| en dessous duquel le dessin est trop étiré
BORD = 5.0             # distance minimale (pixels) entre une face lue dans un dessin et le fond du dessin
ETIRE = 5.0            # « même hauteur » : un écart le long du membre compte cinq fois plus qu'en travers
VOISINS = 16           # sources fondues pour chaque pixel cuit
FONDU = 0.012          # rayon (unités du maillage) en dessous duquel les sources comptent autant
LISSAGE = 4            # rayon (pixels) du lissage des morceaux cuits ; les bords nets (ourlets) sont gardés
PAS_SOURCE = 0.004     # écart entre deux points sources
HAUTEUR = 0.004        # écart de hauteur (unités) toléré ; au-delà, une source ne vaut vite plus pour « la même hauteur »
MARGE = 5              # pixels autour de chaque morceau cuit
BANDE = 24             # pixels laissés sous la carte de la tête

vues = {}
for ci, (name, sign, dmap) in enumerate((('face', 1.0, d_front), ('dos', -1.0, d_back))):
    pu, pv = project(name, V, weights=Wv)
    ih, iw = images[name].shape[:2]
    ui = np.clip(np.round(pu).astype(int), 0, iw - 1); vi = np.clip(np.round(pv).astype(int), 0, ih - 1)
    dedans = (pu >= 0) & (pu <= iw - 1) & (pv >= 0) & (pv <= ih - 1)
    mh, mw = dmap.shape
    vu = V[:, 2] * sign >= dmap[np.clip((pv / 2).astype(int), 0, mh - 1), np.clip((pu / 2).astype(int), 0, mw - 1)] - 0.02
    vues[ci] = (np.where(dedans, prof[name][vi, ui], 0.0), vu, flou[name][vi, ui])
vis_f = (vis_front, vis_back)


def bien_vue(ci, rasant, bord):
    sign = 1.0 if ci == 0 else -1.0
    fond_px, vu, _ = vues[ci]
    return (FN[:, 2] * sign >= rasant) & vis_f[ci] & vu[F].all(1) & (fond_px[F].min(1) >= bord)


def composantes(aretes):
    e = adj[aretes]
    g = coo_matrix((np.ones(len(e)), (e[:, 0], e[:, 1])), shape=(len(F), len(F)))
    return connected_components(g, directed=False)[1]


cand = np.where(FN[:, 2] >= 0, 0, 1)
bonne = np.where(cand == 0, bien_vue(0, RASANT, BORD), bien_vue(1, RASANT, BORD))
passable = np.where(cand == 0, bien_vue(0, 0.22, 2.5), bien_vue(1, 0.22, 2.5))
# État de chaque face : 0 dessin de face, 1 dessin de dos, 2 mal vue, 3 tête.
corps = ~head_faces
for ci, sign in ((0, 1.0), (1, -1.0)):
    de_ce_cote = corps & (cand == ci)
    print('  ', order[ci], ':', int(de_ce_cote.sum()), 'faces ; rasantes', int((de_ce_cote & (FN[:, 2] * sign < RASANT)).sum()),
          '; cachees', int((de_ce_cote & ~(vis_f[ci] & vues[ci][1][F].all(1))).sum()),
          '; trop pres du fond du dessin', int((de_ce_cote & (vues[ci][0][F].min(1) < BORD)).sum()))
etat = np.where(bonne, cand, 2)
etat[head_faces] = 3
rows = np.arange(len(F))
for _ in range(2):      # pas de mouchetis : une face suit ses voisines
    votes = np.zeros((len(F), 4))
    np.add.at(votes, (adj[:, 0], etat[adj[:, 1]]), 1)
    np.add.at(votes, (adj[:, 1], etat[adj[:, 0]]), 1)
    vers_mal = (etat < 2) & (votes[:, 2] >= 2)
    vers_bien = (etat == 2) & passable & (votes[rows, cand] >= 2)
    etat[vers_mal] = 2; etat[vers_bien] = cand[vers_bien]
comp = composantes(etat[adj[:, 0]] == etat[adj[:, 1]])
etat[(etat < 2) & (np.bincount(comp)[comp] < 12)] = 2      # îlots de faces lues dans un dessin
mal = etat == 2

etape('morceaux')
# Morceaux : faces mal vues voisines et tournées du même côté (±x, ±y, ±z).
axe = np.argmax(np.abs(FN), axis=1)
cote = axe * 2 + (FN[rows, axe] < 0)
cote[~mal] = 6
for _ in range(3):
    votes = np.zeros((len(F), 7))
    np.add.at(votes, (adj[:, 0], cote[adj[:, 1]]), 1)
    np.add.at(votes, (adj[:, 1], cote[adj[:, 0]]), 1)
    votes[rows, cote] += 1.5
    votes[:, 6] = -1
    cote = np.where(mal, np.argmax(votes, axis=1), 6)
entre_mal = mal[adj[:, 0]] & mal[adj[:, 1]]
comp = composantes(entre_mal & (cote[adj[:, 0]] == cote[adj[:, 1]]))
# Les tout petits morceaux rejoignent le voisin avec lequel ils partagent le plus d'arêtes.
taille = np.bincount(comp).astype(np.int64)
parent = np.arange(len(taille))
def racine(i):
    while parent[i] != i:
        parent[i] = parent[parent[i]]; i = parent[i]
    return i
e = adj[entre_mal & (comp[adj[:, 0]] != comp[adj[:, 1]])]
liens = {}
for a_, b_ in comp[e]:
    liens.setdefault(a_, []).append(b_); liens.setdefault(b_, []).append(a_)
for c_ in sorted((c for c in np.unique(comp[mal]) if taille[c] < 10), key=lambda c: taille[c]):
    r = racine(c_)
    if taille[r] >= 10 or c_ not in liens: continue
    autres = [racine(x) for x in liens[c_]]
    autres = [x for x in autres if x != r]
    if not autres: continue
    ids, nb = np.unique(autres, return_counts=True)
    but = ids[np.argmax(nb)]
    parent[r] = but; taille[but] += taille[r]
    liens.setdefault(but, []).extend(liens[c_])
comp = np.array([racine(c) for c in range(len(parent))])[comp]
ids, morceau_mal = np.unique(comp[mal], return_inverse=True)
NM = len(ids)
morceau = np.full(len(F), -1); morceau[mal] = morceau_mal
print('faces mal vues', int(mal.sum()), 'sur', int((~head_faces).sum()), 'du corps ;', NM, 'morceaux')

# Repère plat de chaque morceau : vu selon sa normale moyenne, grand axe debout.
aire = light.area_faces
E1 = np.zeros((NM, 3)); E2 = np.zeros((NM, 3)); M0 = np.zeros((NM, 2)); DIM = np.zeros((NM, 2))
for m in range(NM):
    fm = np.where(morceau == m)[0]
    nrm = (FN[fm] * aire[fm, None]).sum(0)
    if np.linalg.norm(nrm) < 0.2 * aire[fm].sum():
        k = np.bincount(cote[fm], minlength=6).argmax()
        nrm = np.zeros(3); nrm[k // 2] = -1.0 if k % 2 else 1.0
    nrm /= np.linalg.norm(nrm)
    haut = np.array([0.0, 1.0, 0.0]) if abs(nrm[1]) < 0.9 else np.array([0.0, 0.0, 1.0])
    a1 = np.cross(haut, nrm); a1 /= np.linalg.norm(a1); a2 = np.cross(nrm, a1)
    pts = V[np.unique(F[fm])]
    c2 = np.stack([pts @ a1, pts @ a2], axis=1)
    if len(pts) > 3:
        w_, vec = np.linalg.eigh(np.cov((c2 - c2.mean(0)).T))
        g = vec[:, -1]                                   # grand axe -> vertical
        a1, a2 = -g[1] * a1 + g[0] * a2, g[0] * a1 + g[1] * a2
        c2 = np.stack([pts @ a1, pts @ a2], axis=1)
    E1[m], E2[m] = a1, a2
    M0[m] = c2.min(0); DIM[m] = c2.max(0) - c2.min(0)

# Rangement en étagères dans la partie libre de la carte, à la plus grande échelle qui tient.
CUIT_Y = HEAD_H + BANDE
CUIT_W, CUIT_H = HEAD_W, ATLAS_H - CUIT_Y
ordre_m = np.argsort(-DIM[:, 1])
ech = 560.0
while True:
    wpx = np.ceil(DIM[:, 0] * ech).astype(int) + 2 * MARGE + 1
    hpx = np.ceil(DIM[:, 1] * ech).astype(int) + 2 * MARGE + 1
    pos = np.zeros((NM, 2), int); x_, y_, rang = 0, 0, 0; tient = wpx.max() <= CUIT_W
    for m in ordre_m:
        if x_ + wpx[m] > CUIT_W:
            x_ = 0; y_ += rang; rang = 0
        pos[m] = (x_, y_); x_ += wpx[m]; rang = max(rang, hpx[m])
    if tient and y_ + rang <= CUIT_H: break
    ech *= 0.95
print('morceaux cuits a', round(ech), 'pixels par unite')


def dans_la_carte(m, pts):
    """Position (pixels de la carte) de points 3D rangés dans le morceau « m » (un indice par point)."""
    x = pos[m, 0] + MARGE + ((pts * E1[m]).sum(1) - M0[m, 0]) * ech
    y = pos[m, 1] + MARGE + ((pts * E2[m]).sum(1) - M0[m, 1]) * ech
    return HEAD_X + x, CUIT_Y + y


def treillis(pas):
    """Points réguliers dans des triangles : pour chaque finesse, les triangles concernés et les poids de leurs points."""
    for m in np.unique(pas):
        i, j = np.meshgrid(np.arange(m + 1), np.arange(m + 1), indexing='ij')
        ok = i + j <= m
        w1 = i[ok] / m; w2 = j[ok] / m
        yield np.where(pas == m)[0], np.stack([1 - w1 - w2, w1, w2], axis=1)


def aux_points(B, valeurs):
    """Valeurs par sommet (faces, 3, d) -> valeurs aux points du treillis (faces * points, d)."""
    return np.einsum('pk,fkd->fpd', B, valeurs).reshape(-1, valeurs.shape[-1])


# Membres : tronc (bassin, buste, tête) puis chaque os ; axe le long duquel la « hauteur » se mesure.
MEMBRE_OS = np.array([0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10])
NMEMBRES = 11
Wm = np.zeros((len(V), NMEMBRES))
for os_, m in enumerate(MEMBRE_OS):
    Wm[:, m] += Wv[:, os_]
axes_m = [np.array([0.0, 1.0, 0.0])]
for a_, b_ in (('hip', 'knee'), ('knee', 'ankle'), (None, None), ('shoulder', 'elbow'), ('elbow', 'palm')):
    for tag in ('L', 'R'):
        d = np.array([0.0, 1.0, 0.0]) if a_ is None else J[b_ + tag] - J[a_ + tag]
        axes_m.append(d / np.linalg.norm(d))

etape('sources')
# Sources : semis serré de points sur les faces lues dans un dessin, avec la couleur qu'elles y montrent.
# Le bas de la tête sert aux deux dessins : le cou cuit se raccorde à la carte de la tête.
arete3 = np.maximum(np.maximum(np.linalg.norm(V[F[:, 0]] - V[F[:, 1]], axis=1), np.linalg.norm(V[F[:, 1]] - V[F[:, 2]], axis=1)),
                    np.linalg.norm(V[F[:, 2]] - V[F[:, 0]], axis=1))
bas_tete = np.where(head_faces & ~straddle & (FC[:, 1] < HEAD_Y0 + 0.05))[0]
tete_pts = []; tete_col = []
for f, B in treillis(np.clip(np.ceil(arete3[bas_tete] / PAS_SOURCE).astype(int), 1, 40)):
    ff = bas_tete[f]
    pts = aux_points(B, V[F[ff]])
    th = aux_points(B, vth[F[ff]][..., None])[:, 0]
    hu = np.clip((th - TH0) / (TH1 - TH0) * (HEAD_W - 1), 0, HEAD_W - 1).astype(int)
    hv = np.clip((HEAD_Y1 - pts[:, 1]) / (HEAD_Y1 - HEAD_Y0) * (HEAD_H - 1), 0, HEAD_H - 1).astype(int)
    tete_pts.append(pts); tete_col.append(head_chart[hv, hu])
sources = []
for ci, name in ((0, 'face'), (1, 'dos')):
    lues = np.where(etat == ci)[0]
    s_pts = list(tete_pts); s_col = list(tete_col); s_mem = [np.zeros(len(p), int) for p in tete_pts]
    for f, B in treillis(np.clip(np.ceil(arete3[lues] / PAS_SOURCE).astype(int), 1, 40)):
        ff = lues[f]
        pts = aux_points(B, V[F[ff]]); wos = aux_points(B, Wv[F[ff]])
        pu, pv = project(name, pts, weights=wos)
        im = flou[name]
        s_pts.append(pts); s_mem.append(np.argmax(aux_points(B, Wm[F[ff]]), axis=1))
        s_col.append(im[np.clip(np.round(pv).astype(int), 0, im.shape[0] - 1), np.clip(np.round(pu).astype(int), 0, im.shape[1] - 1)])
    sources.append((np.concatenate(s_pts), np.concatenate(s_col).astype(np.float64), np.concatenate(s_mem)))
print('points sources', [len(s[0]) for s in sources])

etape('cibles')
# Cibles : chaque pixel des morceaux cuits, avec sa place sur le corps, son orientation et ses membres.
fm = np.where(mal)[0]
mm = morceau[fm]
coins = np.stack([np.stack(dans_la_carte(mm, V[F[fm, k]]), axis=1) for k in range(3)], axis=1)      # (faces, 3, 2)
etendue = (coins.max(1) - coins.min(1)).max(1)
NPIX = CUIT_W * CUIT_H
cumul = np.zeros((NPIX, 6 + NMEMBRES)); compte = np.zeros(NPIX)
for f, B in treillis(np.clip(np.ceil(etendue * 1.5).astype(int), 2, 80)):
    ff = fm[f]
    p = aux_points(B, coins[f])
    xi = np.clip(np.floor(p[:, 0]).astype(int) - HEAD_X, 0, CUIT_W - 1); yi = np.clip(np.floor(p[:, 1]).astype(int) - CUIT_Y, 0, CUIT_H - 1)
    case = yi * CUIT_W + xi
    vals = np.concatenate([aux_points(B, V[F[ff]]), aux_points(B, N[F[ff]]), aux_points(B, Wm[F[ff]])], axis=1)
    for k in range(vals.shape[1]):
        cumul[:, k] += np.bincount(case, weights=vals[:, k], minlength=NPIX)
    compte += np.bincount(case, minlength=NPIX)
pix = np.where(compte > 0)[0]
cumul = cumul[pix] / compte[pix, None]
c_pts = cumul[:, :3]; c_nrm = cumul[:, 3:6] / (np.linalg.norm(cumul[:, 3:6], axis=1, keepdims=True) + 1e-9); c_mem = cumul[:, 6:]
c_face = smooth(-0.5, 0.5, c_nrm[:, 2])
c_mem = np.where(c_mem >= np.minimum(0.15, c_mem.max(1, keepdims=True)), c_mem, 0.0)      # les membres qui comptent
c_mem /= c_mem.sum(1, keepdims=True)
print('pixels cuits', len(pix))

etape('couleurs cuites')
# Couleur d'un pixel cuit : les sources les plus proches du même membre « à la même hauteur », dans le dessin
# de face et dans celui de dos, fondues selon l'orientation de la surface et la distance aux sources.
# Là où la surface coupe l'axe du membre (dessus d'épaule, dessous d'ourlet, semelle, bout des doigts),
# la hauteur ne veut plus rien dire : les sources les plus proches tout court.
def desaccord(c1, c2):
    """0 : même matière (à l'éclairage près) ; 1 : matières différentes. Se juge sur la teinte, pas sur la clarté."""
    n1 = c1 / (c1.max(1, keepdims=True) + 16.0); n2 = c2 / (c2.max(1, keepdims=True) + 16.0)
    return smooth(0.25, 0.5, np.linalg.norm(n1 - n2, axis=1))


def plus_proches(pts_src, col_src, pts, etirement, d):
    """Couleur fondue des sources voisines, distance à la plus proche et écart de hauteur (le long de l'axe)
    avec elle. Quand les voisines sont de matières différentes (liseré marine et tissu blanc), seules celles
    de la matière la plus présente sont fondues : pas de gris entre deux."""
    etire = lambda q: q + (etirement - 1.0) * (q @ d)[:, None] * d
    dist, k = cKDTree(etire(pts_src)).query(etire(pts), k=VOISINS, workers=-1)
    wk = 1.0 / (dist ** 2 + FONDU ** 2)
    cs = col_src[k]
    moyenne = (cs * wk[..., None]).sum(1) / wk.sum(1, keepdims=True)
    type_ = cs[np.arange(len(cs)), np.argmin(((cs - moyenne[:, None]) ** 2).sum(-1), axis=1)]     # la voisine la plus proche de la moyenne
    wk = wk * (1 - desaccord(cs.reshape(-1, 3), np.repeat(type_, VOISINS, axis=0)).reshape(len(cs), VOISINS)) + 1e-9
    return (cs * wk[..., None]).sum(1) / wk.sum(1, keepdims=True), dist[:, 0], np.abs((pts_src[k[:, 0]] - pts) @ d)


par_membre = []
for m in range(NMEMBRES):
    cible = np.where(c_mem[:, m] > 0)[0]
    if not len(cible): continue
    d = axes_m[m]
    en_travers = smooth(0.45, 0.75, np.abs(c_nrm[cible] @ d))
    cols = []; poids = []
    for ci in (0, 1):
        s_pts, s_col, s_mem = sources[ci]
        src = np.where(s_mem == m)[0]
        if len(src) < VOISINS:           # membre sans rien de bien vu dans ce dessin : tout le dessin sert
            src = np.arange(len(s_pts))
        col = np.zeros((len(cible), 3)); dist = np.zeros(len(cible)); decalage = np.zeros(len(cible))
        for etirement, part in ((ETIRE, 1.0 - en_travers), (1.0, en_travers)):
            qui = part > 0
            if qui.any():
                c_, d_, h_ = plus_proches(s_pts[src], s_col[src], c_pts[cible[qui]], etirement, d)
                col[qui] += c_ * part[qui, None]; dist[qui] += d_ * part[qui]
                if etirement > 1: decalage[qui] += h_ * part[qui]
        t = c_face[cible] if ci == 0 else 1.0 - c_face[cible]
        # Un dessin qui n'a rien de bien vu à cette hauteur du membre (poignet mal aligné dans le dessin de dos)
        # se tait : l'autre dessin, qui a le bracelet à la bonne hauteur, parle pour tout le tour.
        cols.append(col); poids.append(np.maximum(t, 0.05) * np.exp(-(np.maximum(decalage - HAUTEUR, 0) / HAUTEUR) ** 2) / (dist + 0.02) + 1e-12)
    part = poids[0] / (poids[0] + poids[1])                    # part du dessin de face
    # Cette part est adoucie de proche en proche dans le morceau : pas de fine rayure là où, sur une ligne ou deux,
    # un seul des dessins a une source à la bonne hauteur.
    etale = np.zeros(NPIX); pese = np.zeros(NPIX)
    etale[pix[cible]] = part; pese[pix[cible]] = 1.0
    etale = ndi.gaussian_filter(etale.reshape(CUIT_H, CUIT_W), 2.5); pese = ndi.gaussian_filter(pese.reshape(CUIT_H, CUIT_W), 2.5)
    part = (etale / np.maximum(pese, 1e-6)).ravel()[pix[cible]]
    # Dessins en désaccord (col plus haut derrière que devant, ourlets décalés) : bascule franche de l'un à
    # l'autre au milieu du flanc, plutôt qu'un mélange de deux couleurs qui n'existe dans aucun des deux.
    # (La peau est plus sombre dans le dessin de dos : ce n'est pas un désaccord.)
    net = desaccord(cols[0], cols[1])
    part = part * (1 - net) + smooth(0.4, 0.6, part) * net
    melange = cols[0] * part[:, None] + cols[1] * (1 - part)[:, None]
    par_membre.append((m, cible, melange))
# Près d'une articulation, deux membres comptent : leurs couleurs se fondent si elles s'accordent ; sinon
# (manche blanche du buste contre peau du bras) seul le membre principal parle.
principal = np.argmax(c_mem, axis=1)
teinte_p = np.zeros((len(pix), 3))
for m, cible, melange in par_membre:
    qui = principal[cible] == m
    teinte_p[cible[qui]] = melange[qui]
teinte = np.zeros((len(pix), 3)); total_m = np.zeros(len(pix))
for m, cible, melange in par_membre:
    w_ = c_mem[cible, m] * (1 - desaccord(melange, teinte_p[cible]))
    teinte[cible] += melange * w_[:, None]; total_m[cible] += w_
teinte /= total_m[:, None]
zone = np.zeros((NPIX, 3)); zone[pix] = teinte
zone = zone.reshape(CUIT_H, CUIT_W, 3); peint = (compte > 0).reshape(CUIT_H, CUIT_W)
# Lissage qui garde les bords nets : un pixel se fond avec ses voisins de couleur proche (plus de fines rayures
# d'une hauteur à l'autre, les ourlets restent francs). Les morceaux sont assez écartés pour ne pas se mêler.
somme = np.zeros_like(zone); total = np.zeros((CUIT_H, CUIT_W))
for dy in range(-LISSAGE, LISSAGE + 1):
    for dx in range(-LISSAGE, LISSAGE + 1):
        autre = np.roll(zone, (dy, dx), axis=(0, 1)); la = np.roll(peint, (dy, dx), axis=(0, 1))
        w_ = np.exp(-(dx * dx + dy * dy) / (2 * 2.5 ** 2) - ((autre - zone) ** 2).sum(-1) / (2 * 18.0 ** 2)) * la
        somme += autre * w_[..., None]; total += w_
zone = np.where(peint[..., None], somme / np.maximum(total, 1e-9)[..., None], 0.0)
_, (iy, ix) = ndi.distance_transform_edt(~peint, return_indices=True)    # le vide prend la couleur voisine
atlas[CUIT_Y:, HEAD_X:] = np.clip(zone[iy, ix] + 0.5, 0, 255).astype(np.uint8)

# Pour variantes.py : 255 = carte de la tête (le visage que le jeu montre) ; 128 = ailleurs où des cheveux sont
# possibles (têtes des dessins, haut du cou cuit) ; 0 = corps.
zones = np.zeros((ATLAS_H, ATLAS_W), np.uint8)
for name in order:
    ligne_cou = int(base_project(name, np.array([[0.0, HEAD_Y0 - 0.02, 0.0]]))[1][0])
    zones[:ligne_cou, offsets[name]:offsets[name] + charts[name].shape[1]] = 128
zones[:CUIT_Y, HEAD_X:] = 255
cou_cuit = np.zeros(NPIX, bool); cou_cuit[pix] = c_pts[:, 1] >= HEAD_Y0 - 0.03
zones[CUIT_Y:, HEAD_X:] = np.where(cou_cuit.reshape(CUIT_H, CUIT_W)[iy, ix], 128, 0)
Image.fromarray(zones).save('leo_zones.png')

etape('sommets')
# Dessin (ou morceau cuit) de chaque face : 0 face, 1 dos, 3 et 4 tête, 5 et plus : morceaux cuits.
choice = etat.copy()
choice[head_faces] = 3
choice[head_faces & straddle] = 4
choice[mal] = 5 + morceau[mal]
NCODE = 5 + NM
print('faces par dessin', np.bincount(np.minimum(choice, 5), minlength=6))

# Sommets dédoublés aux coutures entre dessins.
corner_v = F.reshape(-1)
corner_c = np.repeat(choice, 3)
keys = corner_v * NCODE + corner_c
uniq, inv = np.unique(keys, return_inverse=True)
nv = uniq // NCODE; nc = uniq % NCODE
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
sel = nc >= 5
u, v = dans_la_carte(nc[sel] - 5, P[sel])
UV[sel, 0] = u / ATLAS_W
UV[sel, 1] = 1.0 - v / ATLAS_H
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
etape('apercus')
# Couleurs : le maillage du jeu et sa carte, de face, côté gauche, de dos, côté droit ; puis la tête.
rendu = Rendu(Pg, TRIg, UV)
Image.fromarray(np.hstack([rendu.vue(atlas, a) for a in (0, 90, 180, 270)])).save('apercu_couleurs.png')
Image.fromarray(np.hstack([rendu.vue(atlas, a, zoom=4.2, cy=1.6) for a in (0, 90, 180, 270)])).save('apercu_tete.png')
# Ce que les dessins voient mal : trois quarts, dessus, dessous, puis le tronc sans les bras vu de côté,
# le bras gauche et la jambe gauche vus de l'intérieur (ce qui se découvre quand le personnage bouge).
os_face = idx[TRIg[:, 0], 0]
bras_g = np.isin(os_face, (9, 11)); bras = np.isin(os_face, (9, 10, 11, 12)); jambe_g = np.isin(os_face, (3, 5, 7))
Image.fromarray(np.vstack([
    np.hstack([rendu.vue(atlas, 45), rendu.vue(atlas, 225), rendu.vue(atlas, 20, 62), rendu.vue(atlas, 200, -62)]),
    np.hstack([rendu.vue(atlas, 90, faces=~bras, zoom=1.6, cy=1.12), rendu.vue(atlas, 270, faces=bras_g, zoom=1.9, cy=1.12),
               rendu.vue(atlas, 110, 25, zoom=1.9, cy=1.12), rendu.vue(atlas, 270, faces=jambe_g, zoom=1.7, cy=0.5)]),
])).save('apercu_flancs.png')
# Zones : gris clair = dessin de face, gris foncé = dessin de dos, jaune = tête, couleurs = morceaux cuits.
teintes = np.array([[205, 205, 205], [120, 120, 120], [0, 0, 0], [235, 215, 90], [235, 215, 90]], np.float32)
graine = np.random.default_rng(3)
teintes = np.vstack([teintes, graine.integers(40, 255, (NM, 3)) * np.array([1.0, 0.45, 1.0])])
Image.fromarray(np.hstack([rendu.vue(None, a, couleurs=teintes[nc], ombre=0.5) for a in (0, 90, 180, 270)])).save('apercu_zones.png')

etape('squelette')
samples, fidx = trimesh.sample.sample_surface(trimesh.Trimesh(Pg, TRIg, process=False), 900000)
tri = TRIg[fidx]
a, b, c = Pg[tri[:, 0]], Pg[tri[:, 1]], Pg[tri[:, 2]]
v0, v1, v2 = b - a, c - a, samples - a
d00 = (v0 * v0).sum(1); d01 = (v0 * v1).sum(1); d11 = (v1 * v1).sum(1); d20 = (v2 * v0).sum(1); d21 = (v2 * v1).sum(1)
den = d00 * d11 - d01 * d01 + 1e-20
bv = (d11 * d20 - d01 * d21) / den; bw = (d00 * d21 - d01 * d20) / den; bu = 1 - bv - bw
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
etape('fini')
