# Usage : python rendre_tete.py <buste.glb> <sortie.png>
import sys, numpy as np, trimesh
sys.path.insert(0, r'C:\Dev\TennisPhone\Design\modele')
from PIL import Image
from rendu import Rendu
s = trimesh.load(sys.argv[1])
g = list(s.geometry.values())[0].copy()
g.apply_transform(s.graph.get(s.graph.nodes_geometry[0])[0])
P = np.asarray(g.vertices, np.float64)
P = P - np.array([(P[:, 0].min() + P[:, 0].max()) / 2, P[:, 1].min(), (P[:, 2].min() + P[:, 2].max()) / 2])
P /= P[:, 1].max()
tex = np.asarray(g.visual.material.baseColorTexture.convert('RGB'))
r = Rendu(P * np.array([-1.0, 1.0, 1.0]), np.asarray(g.faces)[:, [0, 2, 1]], np.asarray(g.visual.uv, np.float64))
vues = [(0, 0), (35, 0), (90, 0), (-35, -20), (-90, 0), (180, 0)]
ims = [r.vue(tex, lacet=a, tangage=b, zoom=2.6, cy=0.62, taille=640, ombre=0.25) for a, b in vues]
Image.fromarray(np.vstack([np.hstack(ims[:3]), np.hstack(ims[3:])])).save(sys.argv[2])
