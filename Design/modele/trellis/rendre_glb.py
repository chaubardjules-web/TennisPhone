# Usage : python rendre_glb.py <modele.glb> <sortie.png> [demi-tour]
import sys, numpy as np, trimesh
sys.path.insert(0, r'C:\Dev\TennisPhone\Design\modele')
from PIL import Image
from rendu import Rendu
s = trimesh.load(sys.argv[1])
g = s.to_geometry() if hasattr(s, 'to_geometry') and len(s.geometry) > 1 else list(s.geometry.values())[0]
if len(s.geometry) == 1:
    T = s.graph.get(s.graph.nodes_geometry[0])[0]
    g = g.copy(); g.apply_transform(T)
P = np.asarray(g.vertices, np.float64)
if len(sys.argv) > 3:
    P = P * np.array([-1, 1, -1])
P = P - np.array([(P[:, 0].min() + P[:, 0].max()) / 2, P[:, 1].min(), (P[:, 2].min() + P[:, 2].max()) / 2])
P *= 1.8 / P[:, 1].max()
UV = np.asarray(g.visual.uv, np.float64)
tex = np.asarray(g.visual.material.baseColorTexture.convert('RGB'))
print('sommets', len(P), 'faces', len(g.faces), 'texture', tex.shape, 'largeur', round(np.ptp(P[:, 0]), 2), 'epaisseur', round(np.ptp(P[:, 2]), 2))
r = Rendu(P * np.array([-1.0, 1.0, 1.0]), np.asarray(g.faces)[:, [0, 2, 1]], UV)
corps = [r.vue(tex, lacet=a, zoom=1.0, cy=0.9, taille=560, ombre=0.25) for a in (0, 35, 90, 180)]
tete = [r.vue(tex, lacet=a, tangage=b, zoom=5.0, cy=1.60, taille=560, ombre=0.25) for a, b in ((0, 0), (35, 0), (90, 0), (-35, -20))]
Image.fromarray(np.vstack([np.hstack(corps), np.hstack(tete)])).save(sys.argv[2])
