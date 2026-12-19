# Rendu de contrôle du personnage : maillage du jeu + carte de couleurs, vu sous n'importe quel angle.
# Sert à fabrique.py (aperçus) et à variantes.py (aperçu de chaque variante de couleurs).
import struct
import numpy as np


def charger_maillage(chemin):
    """Relit « leo_maillage.bytes » : positions, normales, uv, os, poids, triangles (repère du jeu)."""
    data = open(chemin, 'rb').read()
    magic, n, ni = struct.unpack_from('<4sii', data, 0)
    assert magic == b'DOPM', 'en-tete inattendu'
    o = 12
    P = np.frombuffer(data, '<f4', n * 3, o).reshape(n, 3).astype(np.float64); o += n * 12
    NRM = np.frombuffer(data, '<f4', n * 3, o).reshape(n, 3).astype(np.float64); o += n * 12
    UV = np.frombuffer(data, '<f4', n * 2, o).reshape(n, 2).astype(np.float64); o += n * 8
    os_ = np.frombuffer(data, 'u1', n * 4, o).reshape(n, 4); o += n * 4
    poids = np.frombuffer(data, '<f4', n * 4, o).reshape(n, 4); o += n * 16
    TRI = np.frombuffer(data, '<i4', ni, o).reshape(-1, 3).astype(np.int64)
    return P, NRM, UV, os_, poids, TRI


class Rendu:
    """Projection orthographique avec tampon de profondeur ; faces vues de dos écartées."""

    def __init__(self, P, TRI, UV):
        # Repère du jeu (main gauche, x à droite du personnage, z devant) -> repère main droite.
        self.Q = np.asarray(P, np.float64) * np.array([-1.0, 1.0, 1.0])
        self.T = np.asarray(TRI)[:, [0, 2, 1]]
        self.UV = np.asarray(UV, np.float64)

    def vue(self, tex, lacet=0.0, tangage=0.0, zoom=1.0, cy=0.9, cx=0.0, taille=900, fond=60, faces=None,
            couleurs=None, ombre=0.0):
        """lacet 0 : de face ; 90 : côté gauche du personnage ; 180 : de dos. tangage > 0 : vu d'en haut.
        « faces » : masque des triangles à dessiner. « couleurs » : couleur par sommet à la place de la carte.
        « ombre » : part d'ombrage selon l'orientation (0 : couleurs de la carte telles quelles)."""
        ss = 2
        size = taille * ss
        a, b = np.radians(lacet), np.radians(tangage)
        ry = np.array([[np.cos(a), 0, -np.sin(a)], [0, 1, 0], [np.sin(a), 0, np.cos(a)]])
        rx = np.array([[1, 0, 0], [0, np.cos(b), -np.sin(b)], [0, np.sin(b), np.cos(b)]])
        centre = np.array([0.0, cy, 0.0])
        R = (rx @ ry)
        X = (self.Q - centre) @ R.T
        T = self.T if faces is None else self.T[faces]
        pa, pb, pc = X[T[:, 0]], X[T[:, 1]], X[T[:, 2]]
        nrm = np.cross(pb - pa, pc - pa)
        ln = np.linalg.norm(nrm, axis=1) + 1e-20
        keep = nrm[:, 2] > 0
        T = T[keep]; pa, pb, pc = pa[keep], pb[keep], pc[keep]
        light = np.clip((nrm[keep] / ln[keep, None]) @ np.array([0.25, 0.45, 0.86]), 0, 1)
        scale = size / (1.95 / zoom)
        def scr(p):
            return np.stack([(p[:, 0] - cx) * scale + size / 2, size / 2 - p[:, 1] * scale, p[:, 2]], axis=1)
        sa, sb, sc = scr(pa), scr(pb), scr(pc)
        lo = np.minimum(np.minimum(sa[:, :2], sb[:, :2]), sc[:, :2]); hi = np.maximum(np.maximum(sa[:, :2], sb[:, :2]), sc[:, :2])
        dedans = (hi[:, 0] >= 0) & (lo[:, 0] < size) & (hi[:, 1] >= 0) & (lo[:, 1] < size)
        T = T[dedans]; sa, sb, sc = sa[dedans], sb[dedans], sc[dedans]; light = light[dedans]
        edge = (hi - lo)[dedans].max(1)
        m_all = np.clip(np.ceil(edge * 1.05).astype(int), 1, 400)
        img = np.full((size * size, 3), fond, np.float32)
        zbuf_idx = []; zbuf_d = []; zbuf_c = []
        th, tw = (tex.shape[0], tex.shape[1]) if tex is not None else (0, 0)
        for m in np.unique(m_all):
            sel = np.where(m_all == m)[0]
            i, j = np.meshgrid(np.arange(m + 1), np.arange(m + 1), indexing='ij')
            ok = i + j <= m
            w1 = (i[ok] / m)[None, :, None]; w2 = (j[ok] / m)[None, :, None]; w0 = 1 - w1 - w2
            pas = max(1, 600000 // int(ok.sum()))
            for s0 in range(0, len(sel), pas):
                f = sel[s0:s0 + pas]
                p = sa[f][:, None] * w0 + sb[f][:, None] * w1 + sc[f][:, None] * w2
                xi = np.floor(p[..., 0]).astype(int); yi = np.floor(p[..., 1]).astype(int)
                if couleurs is None:
                    uv = self.UV[T[f, 0]][:, None] * w0 + self.UV[T[f, 1]][:, None] * w1 + self.UV[T[f, 2]][:, None] * w2
                    tx = np.clip((uv[..., 0] * tw).astype(int), 0, tw - 1)
                    ty = np.clip(((1 - uv[..., 1]) * th).astype(int), 0, th - 1)
                    c = tex[ty, tx].astype(np.float32)
                else:
                    c = (couleurs[T[f, 0]][:, None] * w0 + couleurs[T[f, 1]][:, None] * w1 + couleurs[T[f, 2]][:, None] * w2).astype(np.float32)
                if ombre > 0:
                    c = c * (1 - ombre + ombre * (0.35 + 0.65 * light[f]))[:, None, None]
                okp = (xi >= 0) & (xi < size) & (yi >= 0) & (yi < size)
                zbuf_idx.append((yi * size + xi)[okp]); zbuf_d.append(p[..., 2][okp]); zbuf_c.append(c[okp])
        if zbuf_idx:
            idx = np.concatenate(zbuf_idx); d = np.concatenate(zbuf_d); c = np.concatenate(zbuf_c)
            order = np.argsort(d, kind='stable')
            img[idx[order]] = c[order]              # le plus proche est écrit en dernier
        img = img.reshape(size, size, 3).reshape(taille, ss, taille, ss, 3).mean((1, 3))
        return np.clip(img + 0.5, 0, 255).astype(np.uint8)
