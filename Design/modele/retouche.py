# Retouche de la carte de couleurs du personnage, après fabrique.py et avant variantes.py.
#
# La face et le dos viennent de deux dessins ; entre les deux (joue devant l'oreille, côtés du cou, col),
# leurs projections se recouvraient mal : traînées, taches claires, morceaux de col sur la peau. Ces bandes
# latérales sont refaites à partir des zones propres qui les encadrent :
#   1. sur la carte de la tête, la joue entre le bord du visage et l'oreille est un fondu, ligne par ligne,
#      de l'un à l'autre, avec le grain de la peau et de la barbe pris sur le visage ;
#   2. autour du cou, chaque point des flancs reçoit le fondu de la colonne de face et de la colonne de dos
#      prises à la même distance du bord du col (le col monte plus haut derrière que devant) ;
#   3. hors du visage, les marches d'escalier laissées par le petit dessin d'origine sont adoucies.
#
# Usage : python retouche.py <dossier de sortie Unity>     (puis : python variantes.py <même dossier>)
# Lit leo_couleurs_avant_retouche.png (copie de la carte sortie de fabrique.py, faite au premier passage),
# écrit <dossier>/leo_couleurs.bytes et leo_couleurs.png.
import sys, os, shutil
import numpy as np
from PIL import Image
from scipy import ndimage as ndi
from rendu import charger_maillage

OUT = sys.argv[1] if len(sys.argv) > 1 else '.'
ICI = os.path.dirname(os.path.abspath(__file__))
AVANT = f'{ICI}/leo_couleurs_avant_retouche.png'
if not os.path.exists(AVANT):
    Image.open(f'{OUT}/leo_couleurs.bytes').convert('RGB').save(AVANT)
img = np.asarray(Image.open(AVANT).convert('RGB')).astype(np.float32)
H, W = img.shape[:2]
P, NRM, UV, _, _, TRI = charger_maillage(f'{OUT}/leo_maillage.bytes')
rng = np.random.default_rng(11)


def marche(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def flou(a, sigma):
    return np.stack([ndi.gaussian_filter(a[..., c], sigma) for c in range(a.shape[-1])], axis=-1)


# ------------------------------------------------------------------ 1. Joues, sur la carte de la tête
# Carte de la tête : 1100 x 512 points en haut à droite de l'image ; le milieu du visage est à x = 550,
# 2,75 points par degré autour de la tête.
HX, HW, HH = W - 1100, 1100, 512
tete = img[:HH, HX:HX + HW].copy()
grain = tete - flou(tete, 2.5)
blanc = ndi.binary_dilation(tete.min(-1) > 175, iterations=9)          # bandeau : on n'y touche pas


def tuile(x0, y0, taille, hauteur, largeur):
    """Grain d'un carré propre du visage, répété (retourné une fois sur deux) sur toute une zone."""
    motif = grain[y0:y0 + taille, x0:x0 + taille]
    lignes = []
    for i in range(hauteur // taille + 1):
        rang = [motif[::(-1) ** ((i + j) % 2), ::(-1) ** (j % 2)] for j in range(largeur // taille + 1)]
        lignes.append(np.concatenate(rang, axis=1))
    return np.concatenate(lignes, axis=0)[:hauteur, :largeur]


def joue(xa, xb, miroir):
    """Refait la bande entre l'oreille (colonne xa) et le bord propre du visage (colonne xb)."""
    g, d = (min(xa, xb), max(xa, xb))
    y0, y1 = 228, HH
    lisse = flou(tete, 3.0)
    peau = np.median(tete[330:390, 455:500].reshape(-1, 3), axis=0)
    grain_peau = tuile(457 if not miroir else 600, 335, 42, y1 - y0, d - g + 1)
    grain_barbe = tuile(470 if not miroir else 585, 442, 42, y1 - y0, d - g + 1)
    for y in range(y0, y1):
        # Côté oreille : devant la patte de cheveux tant qu'elle est là, et après le bandeau s'il descend
        # jusque-là. Partir de la patte elle-même étirerait sa couleur jusqu'à l'oeil.
        pas = 1 if xb > xa else -1
        cote = xa + 38 * pas if y < 356 else xa
        while cote != xb and blanc[y, cote]:
            cote += pas
        if abs(xb - cote) < 14:
            continue
        ca = lisse[y, cote - 3 * pas: cote + pas: pas].mean(0) if 0 <= cote - 3 * pas < HW else lisse[y, cote]
        cb = lisse[y, xb: xb + 4 * pas: pas].mean(0)
        xs = np.arange(min(cote, xb), max(cote, xb) + 1)
        t = marche(0, 1, (xs - cote) / (xb - cote))[:, None]
        fondu = ca * (1 - t) + cb * t
        # Grain : celui de la barbe là où la couleur est plus sombre que la peau, celui de la joue ailleurs.
        sombre = marche(18, 60, (peau.mean() - fondu.mean(-1)))[:, None]
        gr = grain_peau[y - y0, xs - g] * (1 - sombre) + grain_barbe[y - y0, xs - g] * sombre
        # Raccord doux avec ce qui reste de part et d'autre.
        bord = np.minimum(marche(0, 7, np.abs(xs - cote)), marche(0, 7, np.abs(xs - xb)))[:, None]
        haut = marche(y0, y0 + 10, y) * (0.55 + 0.45 * marche(340, 372, y))     # tempe : retouche plus légère
        tete[y, xs] = tete[y, xs] * (1 - bord * haut) + (fondu + gr * 0.9) * bord * haut


joue(340, 453, False)
joue(760, 647, True)

# ------------------------------------------------------------------ 3. Marches d'escalier, hors du visage
# (avant le cou, qui se raccorde à la carte de la tête)
yy, xx = np.mgrid[0:HH, 0:HW]
visage = marche(1.25, 0.85, np.hypot((xx - 550) / 118.0, (yy - 335) / 200.0))[..., None]
adouci = flou(tete, 1.15)
adouci = adouci + 0.45 * (adouci - flou(adouci, 2.2))                    # un peu de netteté rendue
tete = tete * visage + adouci * (1 - visage)
img[:HH, HX:HX + HW] = tete

# ------------------------------------------------------------------ 2. Flancs du cou et du col
# Position, sur le personnage, de chaque point de la carte montré par le haut du corps.
centres = P[TRI].mean(1)
faces = np.where((centres[:, 1] > 1.30) & (centres[:, 1] < 1.66) & (np.abs(centres[:, 0]) < 0.17))[0]
bande = (P[:, 1] > 1.50) & (P[:, 1] < 1.56) & (np.abs(P[:, 0]) < 0.12)
AX, AZ = P[bande, 0].mean(), P[bande, 2].mean()                          # axe du cou
uvp = np.stack([UV[:, 0] * W, (1 - UV[:, 1]) * H], axis=1)[TRI[faces]]
pos3 = P[TRI[faces]]
pas = np.clip(np.ceil((uvp.max(1) - uvp.min(1)).max(1) * 2.2).astype(int), 2, 500)
somme = np.zeros((H * W, 3)); compte = np.zeros(H * W)
for m in np.unique(pas):
    i, j = np.meshgrid(np.arange(m + 1), np.arange(m + 1), indexing='ij')
    ok = i + j <= m
    B = np.stack([1 - (i[ok] + j[ok]) / m, i[ok] / m, j[ok] / m], axis=1)
    sel = pas == m
    p = np.einsum('pk,fkd->fpd', B, uvp[sel]).reshape(-1, 2)
    q = np.einsum('pk,fkd->fpd', B, pos3[sel]).reshape(-1, 3)
    case = np.clip(p[:, 1].astype(int), 0, H - 1) * W + np.clip(p[:, 0].astype(int), 0, W - 1)
    for c in range(3):
        somme[:, c] += np.bincount(case, weights=q[:, c], minlength=H * W)
    compte += np.bincount(case, minlength=H * W)
vus = np.where(compte > 0)[0]
pts = somme[vus] / compte[vus, None]
angle = np.degrees(np.arctan2(pts[:, 0] - AX, pts[:, 2] - AZ))           # 0 : devant ; + : vers x positif
rayon = np.hypot(pts[:, 0] - AX, pts[:, 2] - AZ)
haut = pts[:, 1]
coul = img.reshape(-1, 3)[vus]

DEVANT, DERRIERE = 42.0, 138.0        # la bande refaite, en degrés de part et d'autre du visage
BAS, HAUT = 1.34, 1.60                # hauteurs utiles
PAS = 0.001
niveaux = np.arange(BAS, HAUT, PAS)
PAS_ANGLE = 3.0
angles = np.arange(DEVANT - 15.0, DERRIERE + 15.01, PAS_ANGLE)
D0, D1 = -0.13, 0.11                  # hauteurs gardées de part et d'autre du bord du col
ecarts = np.arange(D0, D1, PAS)


def profil(a0, demi=2.6):
    """Couleur le long d'une colonne du cou (à cet angle), du bas vers le haut."""
    pres = (np.abs(angle - a0) < demi) & (rayon < 0.14) & (haut > BAS) & (haut < HAUT)
    k = ((haut[pres] - BAS) / PAS).astype(int)
    n = np.bincount(k, minlength=len(niveaux)).astype(float)[:len(niveaux)]
    col = np.stack([np.bincount(k, weights=coul[pres][:, c], minlength=len(niveaux))[:len(niveaux)] for c in range(3)], axis=1)
    connu = n > 0
    col[connu] /= n[connu, None]
    for c in range(3):
        col[:, c] = np.interp(np.arange(len(niveaux)), np.where(connu)[0], col[connu, c])
        col[:, c] = ndi.gaussian_filter1d(col[:, c], 1.2)
    return col


def bord_du_col(col):
    """Rang du haut du col : en descendant depuis la mâchoire, la peau (rouge bien au-dessus du bleu) s'arrête
    pour de bon (un centimètre sans peau)."""
    peau = (col[:, 0] - col[:, 2]) > 38
    depart = int((1.575 - BAS) / PAS)
    for k in range(depart, 12, -1):
        if not peau[k - 10:k + 1].any():
            return k + 1
    return int((1.50 - BAS) / PAS)


if os.environ.get('RETOUCHE_PROFILS'):
    bandes = []
    for a0 in (-135, -100, -70, -40, 40, 70, 100, 135):
        pr = profil(float(a0))[::-1]
        bandes.append(np.repeat(pr[:, None, :], 40, axis=1)); bandes.append(np.zeros((len(pr), 6, 3)))
    planche = np.concatenate(bandes, axis=1)
    for y in np.arange(1.36, 1.60, 0.02):
        planche[len(niveaux) - 1 - int((y - BAS) / PAS), ::4] = (255, 0, 255)
    Image.fromarray(np.clip(planche, 0, 255).astype(np.uint8)).resize((planche.shape[1] * 3, planche.shape[0] * 3), Image.NEAREST).save(os.environ['RETOUCHE_PROFILS'])

nouveau = img.reshape(-1, 3).copy()
journal = []
zone = np.zeros(len(vus), bool)
for cote in (-1.0, 1.0):
    # Une colonne tous les trois degrés ; le bord du col, relevé sur chacune, suit une courbe régulière.
    colonnes = [profil(cote * a0) for a0 in angles]
    bords = np.array([bord_du_col(c) for c in colonnes], float)
    bords = ndi.median_filter(bords, 5, mode='nearest')
    for _ in range(2):                                                    # courbe du second degré, sans les écarts
        ajust = np.polyval(np.polyfit(angles, bords, 2), angles)
        bords = np.where(np.abs(bords - ajust) > 6, ajust, bords)
    bords = np.polyval(np.polyfit(angles, bords, 3), angles)
    journal.append((cote, [round(BAS + b * PAS, 3) for b in bords[::8]]))

    # Chaque colonne relue à partir de son bord de col : les cols sont alignés, on peut les comparer.
    alignes = np.zeros((len(angles), len(ecarts), 3))
    for i, col in enumerate(colonnes):
        k = np.clip(bords[i] + ecarts / PAS, 0, len(niveaux) - 1.001)
        k0 = k.astype(int); f = (k - k0)[:, None]
        alignes[i] = col[k0] * (1 - f) + col[k0 + 1] * f
    # D'une colonne à ses voisines, la valeur médiane écarte les traînées et les morceaux déplacés ;
    # un léger lissage finit le fondu.
    # Au-dessus du bord, seuls les points chauds comptent (peau, cheveux de la nuque) ; au-dessous, seuls les
    # tissus. Sans ce tri, un morceau de col égaré sur la peau donnerait un brun qui n'est ni l'un ni l'autre,
    # et que les variantes de couleurs prendraient pour des cheveux.
    tissu = alignes[..., 2] >= alignes[..., 0] - 12
    dessus = (ecarts > 0)[None, :]
    faux = np.where(dessus, tissu, ~tissu & (alignes[..., 0] - alignes[..., 2] > 38))
    tries = np.where(faux[..., None], np.nan, alignes)
    demi = 3
    propres = np.empty_like(alignes)
    for i in range(len(angles)):
        fen = tries[max(0, i - demi): i + demi + 1]
        import warnings
        with warnings.catch_warnings():
            warnings.simplefilter('ignore')
            propres[i] = np.nanmedian(fen, axis=0)
    # Là où toute la fenêtre était fausse : la valeur valable la plus proche, le long de la colonne.
    for i in range(len(angles)):
        for c in range(3):
            v = propres[i, :, c]
            bon = np.isfinite(v)
            if bon.any() and not bon.all():
                for cote_haut in (False, True):
                    sel = (ecarts > 0) == cote_haut
                    b2 = bon & sel
                    if b2.any():
                        v[sel & ~bon] = np.interp(np.where(sel & ~bon)[0], np.where(b2)[0], v[b2])
                bon = np.isfinite(v)
                v[~bon] = np.interp(np.where(~bon)[0], np.where(bon)[0], v[bon]) if bon.any() else alignes[i, ~bon, c]
    propres = ndi.gaussian_filter1d(propres, 1.6, axis=0, mode='nearest')
    haut_p = ndi.gaussian_filter1d(propres, 0.8, axis=1, mode='nearest')
    propres = np.where((np.abs(ecarts) < 0.002)[None, :, None], propres, haut_p)      # bord du col net

    a = angle * cote
    cible = (a > DEVANT - 8) & (a < DERRIERE) & (haut > BAS + 0.01) & (haut < HAUT - 0.005) & (rayon < 0.135)
    ia = np.clip((a[cible] - angles[0]) / PAS_ANGLE, 0, len(angles) - 1.001)
    i0 = ia.astype(int); fa = ia - i0
    bord = bords[i0] * (1 - fa) + bords[i0 + 1] * fa
    ie = np.clip(((haut[cible] - BAS) / PAS - bord - D0 / PAS), 0, len(ecarts) - 1.001)
    e0 = ie.astype(int); fe = (ie - e0)[:, None]
    fa = fa[:, None]
    fondu = ((propres[i0, e0] * (1 - fe) + propres[i0, e0 + 1] * fe) * (1 - fa)
             + (propres[i0 + 1, e0] * (1 - fe) + propres[i0 + 1, e0 + 1] * fe) * fa)
    # Raccords : vers la face et le dos (en angle), vers les épaules (en bas), vers la mâchoire (en haut).
    # Le col de face (ses pointes et ses liserés, bien dessinés) est gardé : sous le bord du col, la retouche
    # ne commence qu'une quinzaine de degrés plus loin.
    # Sur la peau, au contraire, elle commence un peu plus tôt : un morceau de col égaré y traînait.
    sous_col = marche(-0.001, -0.007, (haut[cible] - BAS) - bord * PAS)
    debut = (DEVANT - 8) + 24 * sous_col
    w = np.minimum(marche(0, 9, a[cible] - debut), marche(DERRIERE, DERRIERE - 9, a[cible]))
    w = w * marche(BAS + 0.01, BAS + 0.03, haut[cible]) * marche(HAUT - 0.005, HAUT - 0.03, haut[cible])
    w = (w * marche(0.135, 0.12, rayon[cible]))[:, None]
    nouveau[vus[cible]] = coul[cible] * (1 - w) + fondu * w
    zone |= cible

# ------------------------------------------------------------------ 4. Couture sous la mâchoire
# La carte de la tête s'arrête sous la mâchoire ; le cou est peint autrement. Le long de cette couture,
# d'un triangle à l'autre, la barbe et la peau du cou se rencontraient en dents de scie. Les couleurs y sont
# fondues sur la surface même du personnage (quelques millimètres), comme un coup d'estompe.
from scipy.spatial import cKDTree

uv_c = np.stack([UV[:, 0] * W, (1 - UV[:, 1]) * H], axis=1)[TRI[faces]].mean(1)
dans_carte = (uv_c[:, 0] >= HX) & (uv_c[:, 1] < HH)
cle = np.round(P * 5000).astype(np.int64)                                  # sommets dédoublés : même position
cle = cle[:, 0] * 1000003 + cle[:, 1] * 1009 + cle[:, 2]
aretes = {}
for f, tri in enumerate(TRI[faces]):
    for a_, b_ in ((0, 1), (1, 2), (2, 0)):
        k = tuple(sorted((int(cle[tri[a_]]), int(cle[tri[b_]]))))
        aretes.setdefault(k, []).append((f, tri[a_], tri[b_]))
jalons = []
for liste in aretes.values():
    if len({bool(dans_carte[f]) for f, _, _ in liste}) == 2:
        _, va, vb = liste[0]
        n = max(2, int(np.linalg.norm(P[va] - P[vb]) / 0.002))
        jalons.append(P[va][None] * np.linspace(0, 1, n)[:, None] + P[vb][None] * (1 - np.linspace(0, 1, n))[:, None])
if jalons:
    jalons = np.concatenate(jalons)
    actuel = nouveau[vus]
    dist, _ = cKDTree(jalons).query(pts, distance_upper_bound=0.012)
    pres = np.where(np.isfinite(dist))[0]
    arbre = cKDTree(pts[pres])
    cibles = pres[dist[pres] < 0.009]
    voisins = arbre.query_ball_point(pts[cibles], 0.0065)
    fondus = np.empty((len(cibles), 3))
    for n_, (i, vs) in enumerate(zip(cibles, voisins)):
        v = pres[vs]
        w = np.exp(-((pts[v] - pts[i]) ** 2).sum(1) / (2 * 0.003 ** 2))
        fondus[n_] = (actuel[v] * w[:, None]).sum(0) / w.sum()
    part = marche(0.009, 0.004, dist[cibles])[:, None]
    nouveau[vus[cibles]] = actuel[cibles] * (1 - part) + fondus * part
    zone[cibles] = True
    print('couture sous la machoire :', len(cibles), 'points fondus')

# Les points voisins que le maillage ne montre pas prennent la couleur du plus proche : pas de liseré ancien
# quand la carte est lue entre deux points.
refait = np.zeros(H * W, bool)
refait[vus[zone]] = True
refait = refait.reshape(H, W)
montre = (compte > 0).reshape(H, W)
tous = np.zeros((H, W), bool)
uv_tous = np.stack([UV[:, 0] * W, (1 - UV[:, 1]) * H], axis=1)[TRI]
pas_t = np.clip(np.ceil((uv_tous.max(1) - uv_tous.min(1)).max(1) * 1.5).astype(int), 1, 400)
for m in np.unique(pas_t):
    i, j = np.meshgrid(np.arange(m + 1), np.arange(m + 1), indexing='ij')
    ok = i + j <= m
    B = np.stack([1 - (i[ok] + j[ok]) / m, i[ok] / m, j[ok] / m], axis=1)
    p = np.einsum('pk,fkd->fpd', B, uv_tous[pas_t == m]).reshape(-1, 2)
    tous[np.clip(p[:, 1].astype(int), 0, H - 1), np.clip(p[:, 0].astype(int), 0, W - 1)] = True
marge = ndi.binary_dilation(refait, iterations=3) & ~tous
d, (iy, ix) = ndi.distance_transform_edt(~refait, return_indices=True)
sortie = nouveau.reshape(H, W, 3)
sortie[marge] = sortie[iy[marge], ix[marge]]

res = Image.fromarray(np.clip(sortie + 0.5, 0, 255).astype(np.uint8))
res.save(f'{ICI}/leo_couleurs.png')
res.save(f'{OUT}/leo_couleurs.png')
os.replace(f'{OUT}/leo_couleurs.png', f'{OUT}/leo_couleurs.bytes')
print('bord du col (cote, devant, derriere) :', journal)
print('points refaits autour du cou :', int(refait.sum()), '- carte', W, 'x', H)
