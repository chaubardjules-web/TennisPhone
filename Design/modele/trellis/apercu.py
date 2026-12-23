# Apercu du modele assemble (modele.npz + modele_couleurs.png). Usage : python apercu.py <sortie.png> [image de couleurs]
import sys, numpy as np
sys.path.insert(0, r'C:\Dev\TennisPhone\Design\modele')
from PIL import Image
from rendu import Rendu
d = np.load('modele.npz')
tex = np.asarray(Image.open(sys.argv[2] if len(sys.argv) > 2 else 'modele_couleurs.png').convert('RGB'))
r = Rendu(d['P'] * 1.8 * np.array([-1.0, 1.0, 1.0]), d['F'][:, [0, 2, 1]], d['UV'])
corps = [r.vue(tex, lacet=a, zoom=1.0, cy=0.9, taille=640, ombre=0.2) for a in (0, 35, 90, 180)]
tete = [r.vue(tex, lacet=a, tangage=b, zoom=5.0, cy=1.63, taille=640, ombre=0.2) for a, b in ((0, 0), (30, 0), (60, 0), (-30, -20))]
Image.fromarray(np.vstack([np.hstack(corps), np.hstack(tete)])).save(sys.argv[1])
