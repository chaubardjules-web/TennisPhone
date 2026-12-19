# Aperçu d'un maillage : vues de face, de profil et de dos, ombrées par les normales.
import sys, numpy as np, trimesh
from PIL import Image
path, out = sys.argv[1], sys.argv[2]
m = trimesh.load(path, force='mesh')
v = np.asarray(m.vertices, dtype=np.float64); f = np.asarray(m.faces)
print('sommets', len(v), 'faces', len(f), 'bornes', m.bounds.round(3).tolist())
n = np.asarray(m.vertex_normals)
S = 640
lo, hi = v.min(0), v.max(0); c = (lo + hi) / 2; ext = (hi - lo).max() * 1.05
def view(ax_u, sign_u, ax_d, sign_d):
    img = np.full((S, S, 3), 40, np.uint8); zb = np.full((S, S), -1e9)
    # points denses : sommets + centres des faces
    pts = np.vstack([v, v[f].mean(1)]); nn = np.vstack([n, np.asarray(m.face_normals)])
    u = ((pts[:, ax_u] - c[ax_u]) * sign_u / ext + 0.5) * (S - 1)
    w = (0.5 - (pts[:, 1] - c[1]) / ext) * (S - 1)
    d = pts[:, ax_d] * sign_d
    light = np.clip(nn[:, ax_d] * sign_d * 0.75 + nn[:, 1] * 0.25 + 0.15, 0.05, 1)
    order = np.argsort(d)
    ui, wi = u[order].astype(int), w[order].astype(int)
    ok = (ui >= 0) & (ui < S) & (wi >= 0) & (wi < S)
    col = (light[order] * 235).astype(np.uint8)
    img[wi[ok], ui[ok]] = col[ok][:, None]
    return img
views = [view(0, 1, 2, 1), view(2, -1, 0, 1), view(0, -1, 2, -1)]
Image.fromarray(np.hstack(views)).save(out)
