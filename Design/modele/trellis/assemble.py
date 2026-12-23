# Etape 1 : assemble le corps et la tete TRELLIS. Le corps garde son polo et son col ; la tete apporte crane,
# visage et cou, glisses dans le col. Ecrit assemble.npz et assemble_atlas.png (corps a gauche, tete a droite).
# Usage : python assemble.py
import sys, numpy as np, trimesh
sys.path.insert(0, r'C:\Dev\TennisPhone\Design\modele')
from PIL import Image
from scipy.spatial import cKDTree
from rendu import Rendu

REMONTE = 12.0        # la tete est remontee de tant de points de l'image (cou degage)
LEVRE = 2.5           # hauteur de peau gardee au-dessus du col du corps (points)
px = 1 / 477.0        # un point de l'image a l'echelle 520, en hauteurs de corps

def charge(chemin):
    s = trimesh.load(chemin)
    g = list(s.geometry.values())[0].copy()
    g.apply_transform(s.graph.get(s.graph.nodes_geometry[0])[0])
    return np.asarray(g.vertices, np.float64), np.asarray(g.faces), np.asarray(g.visual.uv, np.float64), g.visual.material.baseColorTexture.convert('RGB')

def couleur_faces(P, F, UV, T):
    t = np.asarray(T, np.float32); h, w = t.shape[:2]
    uv = UV[F].mean(1)
    return t[np.clip(((1 - uv[:, 1]) * h).astype(int), 0, h - 1), np.clip((uv[:, 0] * w).astype(int), 0, w - 1)]

def tissu(c):
    r, g, b = c[:, 0], c[:, 1], c[:, 2]
    return ((c.min(1) > 150) & (c.max(1) - c.min(1) < 45)) | ((b > r + 12) & (b > g))

Pc, Fc, UVc, Tc = charge('corps_trellis.glb')
Pb, Fb, UVb, Tb = charge('tete_trellis.glb')
Pc = Pc - np.array([0, Pc[:, 1].min(), 0]); Pc /= Pc[:, 1].max()
Pb = Pb * (130 * px / np.ptp(Pb[:, 0]))
haut = lambda P, d: P[P[:, 1] > P[:, 1].max() - d]
tc, tb = haut(Pc, 0.145), haut(Pb, 0.145)
Pb = Pb + (np.array([tc[:, 0].mean(), Pc[:, 1].max(), tc[:, 2].mean()]) - np.array([tb[:, 0].mean(), Pb[:, 1].max(), tb[:, 2].mean()]))
M, _, cout = trimesh.registration.icp(haut(Pb, 0.15), haut(Pc, 0.17), scale=True, reflection=False, max_iterations=60)
Pb = Pb @ M[:3, :3].T + M[:3, 3] + np.array([0.0, REMONTE * px, 0.0])
print('tete : echelle', round(np.cbrt(abs(np.linalg.det(M[:3, :3]))), 3), 'ecart', round(float(np.sqrt(cout)) * 477, 2), 'points')

top = Pc[:, 1].max()
cou = Pc[(Pc[:, 1] < top - 0.165) & (Pc[:, 1] > top - 0.185)]
axe = np.array([cou[:, 0].mean(), cou[:, 2].mean()])
ray = lambda P: np.hypot(P[:, 0] - axe[0], P[:, 2] - axe[1])
ang = lambda P: np.arctan2(P[:, 0] - axe[0], P[:, 2] - axe[1])

# Bord du col du corps, tout autour du cou : la plus haute face de tissu dans chaque direction.
NB = 90
cF = Pc[Fc].mean(1); colF = couleur_faces(Pc, Fc, UVc, Tc); tisF = tissu(colF)
pres = (ray(cF) < 40 * px) & (cF[:, 1] > top - 0.27) & (cF[:, 1] < top - 0.125)
bins = ((ang(cF) + np.pi) / (2 * np.pi) * NB).astype(int) % NB
bord = np.full(NB, np.nan)
for b in range(NB):
    y = Pc[Fc[pres & tisF & (bins == b)]][..., 1]
    if y.size: bord[b] = y.max()
ok = ~np.isnan(bord); bord = np.interp(np.arange(NB), np.where(ok)[0], bord[ok], period=NB)
bord = np.median(np.stack([np.roll(bord, k) for k in (-1, 0, 1)]), 0) + LEVRE * px
def limite(P):
    a = (ang(P) + np.pi) / (2 * np.pi) * NB - 0.5
    i0 = np.floor(a).astype(int); f = a - i0
    return bord[i0 % NB] * (1 - f) + bord[(i0 + 1) % NB] * f

# Le corps perd sa tete et la peau du cou au-dessus du bord ; la tete garde crane, visage et peau du cou.
# Une face du col ne part que si ses trois sommets depassent le bord : le bord garde une ligne continue, sans dents.
dessus = (ray(Pc) < 42 * px) & (Pc[:, 1] > limite(Pc)) & (Pc[:, 1] > top - 0.27)
ote = (cF[:, 1] > top - 0.125) | dessus[Fc].all(1)
Fc2 = Fc[~ote]
cB = Pb[Fb].mean(1); peauB = ~tissu(couleur_faces(Pb, Fb, UVb, Tb))
y_menton = top - 0.150 + REMONTE * px
garde = (cB[:, 1] > y_menton) | (peauB & (cB[:, 1] > top - 0.27) & (ray(cB) < 40 * px))
Fb2 = Fb[garde]
# Petits morceaux isoles de la tete (eclats de peau sous le col) : retires.
_, soude = np.unique(np.round(Pb, 6), axis=0, return_inverse=True)
mb = trimesh.Trimesh(Pb, soude.reshape(-1)[Fb2], process=False)   # sommets dedoubles aux coutures : soudes pour le voisinage
comp = trimesh.graph.connected_component_labels(mb.face_adjacency, node_count=len(Fb2))
nb = np.bincount(comp); Fb2 = Fb2[nb[comp] > 200]

# Creux dans les cheveux (defauts de la forme generee, sombres et bien visibles de derriere) : les sommets
# nettement sous la surface lissee des cheveux y remontent ; les sillons entre les meches, peu profonds, restent.
_, prem, soude = np.unique(np.round(Pb, 6), axis=0, return_index=True, return_inverse=True); soude = soude.reshape(-1)
mh = trimesh.Trimesh(Pb[prem], soude[Fb2], process=False)
Q = mh.vertices.copy(); nrm = np.asarray(mh.vertex_normals); ar = mh.edges_unique
for it in range(60):
    acc = np.zeros_like(Q); nb = np.zeros(len(Q))
    np.add.at(acc, ar[:, 0], Q[ar[:, 1]]); np.add.at(acc, ar[:, 1], Q[ar[:, 0]]); np.add.at(nb, ar[:, 0], 1); np.add.at(nb, ar[:, 1], 1)
    Q = np.where(nb[:, None] > 0, acc / np.maximum(nb, 1)[:, None], Q)
creux = ((Q - mh.vertices) * nrm).sum(1) / px
cheveux_h = mh.vertices[:, 1] > Pb[:, 1].max() - 30 * px
force = np.clip((creux - 1.0) / 1.0, 0, 1) * cheveux_h
comble = mh.vertices + nrm * ((creux - 0.4) * px * force)[:, None]
print('creux combles :', int((force > 0.5).sum()), 'sommets, jusqu a', round(float(creux[cheveux_h].max()), 1), 'points')
Pb = comble[soude]

# Levre du col : les sommets du corps au-dessus du bord sont rabattus sur le cou de la tete.
cou_b = trimesh.Trimesh(Pb, Fb2[Pb[Fb2].mean(1)[:, 1] < y_menton + 0.01], process=False)
pts, fid = trimesh.sample.sample_surface(cou_b, 150000, seed=1)
arbre = cKDTree(pts)
som = np.unique(Fc2)
hautS = som[(ray(Pc[som]) < 42 * px) & (Pc[som, 1] > limite(Pc[som]) - 0.4 * px) & (Pc[som, 1] > top - 0.27)]
cible = Pc[hautS].copy(); cible[:, 1] = np.minimum(cible[:, 1], limite(cible))
_, k = arbre.query(cible)
Pc[hautS] = pts[k]
print('corps', len(Fc2), 'faces ; tete', len(Fb2), 'faces ; levre', len(hautS), 'sommets')

w = Tc.size[0]
atlas = Image.new('RGB', (w * 2, w)); atlas.paste(Tc, (0, 0)); atlas.paste(Tb.resize((w, w)), (w, 0)); atlas.save('assemble_atlas.png')
UV = np.vstack([UVc * np.array([0.5, 1.0]), UVb * np.array([0.5, 1.0]) + np.array([0.5, 0.0])])
P = np.vstack([Pc, Pb]); F = np.vstack([Fc2, Fb2 + len(Pc)])
# Sommets inutilises retires ; taille 1 (pieds a 0, sommet du crane a 1).
use = np.unique(F); inv = np.full(len(P), -1); inv[use] = np.arange(len(use))
levre = np.zeros(len(P), bool); levre[hautS] = True
cK = Pc[Fc2].mean(1)
levre[np.unique(Fc2[(ray(cK) < 42 * px) & (cK[:, 1] > limite(cK) - 12 * px) & (cK[:, 1] > top - 0.27)])] = True    # peau du corps restee sous le bord : repeinte
P, UV, F = P[use], UV[use], inv[F]; tete = (use >= len(Pc)); levre = levre[use]
ech = 1 / np.ptp(P[:, 1])
P = (P - np.array([0, P[:, 1].min(), 0])) * ech
np.savez('assemble.npz', P=P, F=F, UV=UV, tete=tete, levre=levre, axe=axe * ech, menton=y_menton * ech, point=px * ech)
tex = np.asarray(atlas)
r = Rendu(P * 1.8 * np.array([-1.0, 1.0, 1.0]), F[:, [0, 2, 1]], UV)
corps = [r.vue(tex, lacet=a, zoom=1.0, cy=0.9, taille=560, ombre=0.25) for a in (0, 35, 90, 180)]
buste = [r.vue(tex, lacet=a, tangage=b, zoom=3.6, cy=1.56, taille=560, ombre=0.25) for a, b in ((0, 0), (35, 15), (90, 0), (180, 10))]
Image.fromarray(np.vstack([np.hstack(corps), np.hstack(buste)])).save('assemble.png')
