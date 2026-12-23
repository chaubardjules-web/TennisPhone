# Etape 4 : squelette, poids, export pour Unity (meme format et memes os que Design/modele/fabrique.py).
# Usage : python exporte.py <dossier Resources/Models>
# Ecrit leo_maillage.bytes (avec une couleur par sommet : rouge = tissu qui peut prendre la couleur de l'equipe),
# leo_squelette.json, leo_couleurs.bytes ; ici, apercu_os.png.
import sys, json, struct
import numpy as np, trimesh
sys.path.insert(0, r'C:\Dev\TennisPhone\Design\modele')
from PIL import Image
from rendu import Rendu

OUT = sys.argv[1] if len(sys.argv) > 1 else '.'
HEIGHT = 1.80
d = np.load('modele.npz'); Pn, F, UV, tete, visage = d['P'], d['F'], d['UV'], d['tete'], d['visage']
# Repere de travail : celui de fabrique.py (pieds vers -1, sommet du crane vers 0,97), pour garder ses reperes.
YMIN, HT = -1.0004, 1.9743
bas = Pn[Pn[:, 1] < 0.1]
xc = (bas[:, 0].min() + bas[:, 0].max()) / 2
zc = np.median(Pn[(Pn[:, 1] > 0.45) & (Pn[:, 1] < 0.75)][:, 2])
V = np.stack([(Pn[:, 0] - xc) * HT, YMIN + Pn[:, 1] * HT, (Pn[:, 2] - zc) * HT], 1)
ymin, ymax = V[:, 1].min(), V[:, 1].max()
CX, CZ = 0.0, 0.0
# Sommets soudes par position (ils sont dedoubles aux coutures de la texture) : poids et normales s'y calculent.
_, premier, soude = np.unique(np.round(V, 5), axis=0, return_index=True, return_inverse=True); soude = soude.reshape(-1)
Vs = V[premier]; Fs = soude[F]
light = trimesh.Trimesh(Vs, Fs, process=False)
dense = np.vstack([Vs, Vs[Fs].mean(1)])
print('sommets', len(V), 'soudes', len(Vs), 'faces', len(F))

# ------------------------------------------------------------------ Squelette
def borne_bras(y):
    return np.where(y > 0.33, 0.215, np.where(y > 0.1, 0.245, 0.30))
def slice_parts(y, half=0.008):
    return dense[np.abs(dense[:, 1] - y) < half]
def arm_center(y, side):
    sel = slice_parts(y)
    a = sel[(sel[:, 0] - CX) * side > float(borne_bras(np.array(y)))]
    return np.array([(a[:, 0].min() + a[:, 0].max()) / 2, y, (a[:, 2].min() + a[:, 2].max()) / 2])
def leg_center(y, side):
    sel = slice_parts(y)
    a = sel[((sel[:, 0] - CX) * side > 0) & (np.abs(sel[:, 0] - CX) < 0.30)]
    return np.array([(a[:, 0].min() + a[:, 0].max()) / 2, y, (a[:, 2].min() + a[:, 2].max()) / 2])

J = {}
HIP_Y, KNEE_Y, ANKLE_Y = -0.05, -0.46, -0.895
WAIST_Y, NECK_Y = 0.13, 0.70
SHOULDER_Y = 0.56
CROTCH_Y = -0.16
J['pelvis'] = np.array([CX, HIP_Y, CZ])
J['waist'] = np.array([CX, WAIST_Y, CZ])
J['neck'] = np.array([CX, NECK_Y, CZ - 0.004])
J['headTop'] = np.array([CX, ymax, CZ])
for side, tag in ((1, 'L'), (-1, 'R')):   # +x du maillage = gauche du personnage
    knee = leg_center(KNEE_Y, side); ankle = leg_center(ANKLE_Y + 0.06, side); ankle[1] = ANKLE_Y
    top = leg_center(CROTCH_Y - 0.045, side)
    J['hip' + tag] = np.array([top[0] * 0.5 + (CX + side * 0.105) * 0.5, HIP_Y, CZ])
    J['knee' + tag] = knee
    J['ankle' + tag] = ankle
    foot = dense[(dense[:, 1] < -0.94) & ((dense[:, 0] - CX) * side > 0)]
    mean = foot[:, [0, 2]].mean(0)
    w, vec = np.linalg.eigh(np.cov((foot[:, [0, 2]] - mean).T))
    axis = vec[:, -1]
    if axis[1] < 0: axis = -axis
    J['toeDir' + tag] = np.array([axis[0], 0.0, axis[1]])
    J['toe' + tag] = np.array([mean[0] + axis[0] * 0.17, ymin, mean[1] + axis[1] * 0.17])
    ys = np.linspace(-0.02, 0.28, 12)
    cs = np.array([arm_center(y, side) for y in ys])
    px = np.polyfit(cs[:, 1], cs[:, 0], 1); pz = np.polyfit(cs[:, 1], cs[:, 2], 1)
    at = lambda y: np.array([np.polyval(px, y), y, np.polyval(pz, y)])
    shoulder = at(SHOULDER_Y)
    shoulder[0] = CX + side * max(abs(shoulder[0] - CX), 0.2)
    shoulder[2] = cs[-1, 2] * 0.5 + CZ * 0.5
    palm = arm_center(-0.10, side)
    J['shoulder' + tag] = shoulder
    J['palm' + tag] = palm
    mid = (shoulder + palm) / 2
    J['elbow' + tag] = arm_center(mid[1], side)
    tips = dense[((dense[:, 0] - CX) * side > 0.30) & (dense[:, 1] < -0.1) & (dense[:, 1] > -0.4)]
    J['tip' + tag] = np.array([tips[:, 0].mean(), tips[:, 1].min(), tips[:, 2].mean()])
for k in sorted(J):
    print('  ', k, np.round(J[k], 3))

# ------------------------------------------------------------------ Regions et poids
BONES = ['bassin', 'buste', 'tete', 'cuisseG', 'cuisseD', 'tibiaG', 'tibiaD', 'piedG', 'piedD', 'brasG', 'brasD', 'avantBrasG', 'avantBrasD']
def region_of(Q):
    x = Q[:, 0] - CX; y = Q[:, 1]
    region = np.zeros(len(Q), int)
    region[y >= WAIST_Y + 0.03] = 1
    for side, off in ((1, 0), (-1, 1)):
        tag = 'L' if side > 0 else 'R'
        s_ = x * side > 0
        leg = s_ & (y < CROTCH_Y) & (np.abs(x) < 0.30)
        hip, knee = J['hip' + tag], J['knee' + tag]
        region[leg] = 3 + off
        dd = (knee - hip) / np.linalg.norm(knee - hip)
        region[leg & (((Q - knee) @ dd) > 0)] = 5 + off
        region[leg & (y < ANKLE_Y + 0.035)] = 7 + off
        arm = s_ & (np.abs(x) > borne_bras(y)) & (y > -0.25) & (y < 0.66)
        sh, el = J['shoulder' + tag], J['elbow' + tag]
        region[arm] = 9 + off
        dd = (J['palm' + tag] - sh) / np.linalg.norm(J['palm' + tag] - sh)
        region[arm & (((Q - el) @ dd) > 0)] = 11 + off
    return region
tete_s = np.zeros(len(Vs), bool); np.logical_or.at(tete_s, soude, tete)
Ws = np.zeros((len(Vs), len(BONES)))
Ws[np.arange(len(Vs)), region_of(Vs)] = 1.0
edges = light.edges_unique
for it in range(9):
    acc = Ws.copy()
    np.add.at(acc, edges[:, 0], Ws[edges[:, 1]])
    np.add.at(acc, edges[:, 1], Ws[edges[:, 0]])
    Ws = acc / acc.sum(1, keepdims=True)
vy = Vs[:, 1]; vx = Vs[:, 0] - CX
for side, off in ((1, 0), (-1, 1)):
    shoe = (vy < -0.93) & (vx * side > 0)
    Ws[shoe] = 0; Ws[shoe, 7 + off] = 1
# Tete et cou (la piece greffee) : os de la tete, fondu vers le buste en descendant dans le col. Le bord du col
# du corps, rabattu sur le cou, suit le meme fondu.
pres_cou = (np.hypot(vx, Vs[:, 2] - CZ) < 0.16) & (vy > 0.60)
k = np.clip((vy - 0.635) / (0.705 - 0.635), 0, 1); k = k * k * (3 - 2 * k)
for sel, force in ((tete_s, 1.0), (pres_cou & ~tete_s, 0.85)):
    kk = k[sel] * force
    reste = np.zeros((int(sel.sum()), len(BONES))); reste[:, 1] = 1
    Ws[sel] = reste * (1 - kk[:, None]) + np.eye(len(BONES))[2][None, :] * kk[:, None]
W = Ws[soude]
N = np.asarray(light.vertex_normals)[soude]

# ------------------------------------------------------------------ Couleur par sommet
# Rouge : 1 = tissu qui peut prendre la couleur de l'equipe ; 0 = visage (blanc des yeux) et chaussures.
rouge = np.ones(len(V))
rouge[visage] = 0
rouge *= np.clip((V[:, 1] - (-0.915)) / 0.02, 0, 1)
couleurs = np.zeros((len(V), 4), np.uint8); couleurs[:, 0] = np.round(rouge * 255); couleurs[:, 3] = 255

idx = np.argsort(-W, axis=1)[:, :4]
wts = np.take_along_axis(W, idx, axis=1)
wts[wts < 0.02] = 0
wts /= wts.sum(1, keepdims=True)

# ------------------------------------------------------------------ Passage au repere du jeu
S = HEIGHT / (ymax - ymin)
def to_game(p):
    p = np.atleast_2d(p)
    return np.stack([-(p[:, 0] - CX) * S, (p[:, 1] - ymin) * S, (p[:, 2] - CZ) * S], axis=1)
Pg = to_game(V)
Ng = np.stack([-N[:, 0], N[:, 1], N[:, 2]], axis=1)
TRIg = F[:, [0, 2, 1]]
joints = {}
for kname, val in J.items():
    joints[kname] = [float(-val[0]), float(val[1]), float(val[2])] if kname.startswith('toeDir') else [float(c) for c in to_game(val)[0]]
meta = {'height': HEIGHT, 'bones': BONES, 'vertexCount': int(len(Pg)), 'indexCount': int(TRIg.size),
        'joints': [{'name': kname, 'x': v[0], 'y': v[1], 'z': v[2]} for kname, v in sorted(joints.items())]}
blob = struct.pack('<4sii', b'DOPM', len(Pg), TRIg.size)
blob += Pg.astype('<f4').tobytes() + Ng.astype('<f4').tobytes() + UV.astype('<f4').tobytes()
blob += idx.astype('u1').tobytes() + wts.astype('<f4').tobytes() + TRIg.astype('<i4').tobytes() + couleurs.tobytes()
open(f'{OUT}/leo_maillage.bytes', 'wb').write(blob)
json.dump(meta, open(f'{OUT}/leo_squelette.json', 'w'), indent=1)
open(f'{OUT}/leo_couleurs.bytes', 'wb').write(open('modele_couleurs.png', 'rb').read())
np.savez('jeu.npz', P=Pg, TRI=TRIg, UV=UV, W=W, rouge=rouge, visage=visage, tete=tete)
print('ecrit', len(blob), 'octets')

# ------------------------------------------------------------------ Apercu : os dominant par couleur, articulations.
pal = np.array([[200, 200, 200], [120, 160, 255], [255, 220, 120], [255, 120, 120], [120, 255, 140], [200, 60, 60], [40, 180, 80],
                [120, 40, 40], [20, 100, 40], [255, 150, 255], [120, 255, 255], [170, 60, 200], [40, 150, 170]], np.float64)
col = W @ pal
r = Rendu(Pg, TRIg, UV)
ims = [r.vue(None, lacet=a, zoom=1.0, cy=0.9, taille=700, couleurs=col, ombre=0.3) for a in (0, 90, 180)]
im = Image.fromarray(np.hstack(ims))
from PIL import ImageDraw
dr = ImageDraw.Draw(im)
sc = 700 / 1.95
for kname, v in joints.items():
    if kname.startswith('toeDir'): continue
    x = 350 - v[0] * sc; y = 350 - (v[1] - 0.9) * sc       # vue de face : le rendu retourne x
    dr.ellipse([x - 4, y - 4, x + 4, y + 4], outline=(0, 0, 0), fill=(255, 255, 255))
im.save('apercu_os.png')
