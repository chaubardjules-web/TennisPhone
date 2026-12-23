# Variantes de couleurs du personnage : meme carte, meme maillage, autre peau, autres cheveux, autre short.
# A relancer apres exporte.py. Usage : python variantes.py <dossier Resources/Models>
# Lit <dossier>/leo_couleurs.bytes (variante « a ») et jeu.npz (ecrit par exporte.py). Ecrit
# <dossier>/leo_couleurs_b.bytes ... _e.bytes (images PNG) et, ici, apercu_variante_<b..e>.png et apercu_masques.png.
# Meme methode que Design/modele/variantes.py (familles de couleurs, recoloration en lumiere lineaire) ; ce qui
# change : la tete est reconnue par le maillage (piece greffee, hauteur, avant ou arriere), plus par une image de zones.
import sys, os, io
import numpy as np
from PIL import Image
from scipy import ndimage as ndi
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..'))
from rendu import Rendu

OUT = sys.argv[1] if len(sys.argv) > 1 else '.'
ICI = os.path.dirname(os.path.abspath(__file__))

VARIANTES = {
    'b': dict(nom='peau mate, cheveux noirs, short noir',
              peau=((184, 128, 86), 1.0), cheveux=((30, 28, 30), 0.9), short=((33, 33, 37), 0.9)),
    'c': dict(nom='peau brun fonce, cheveux noirs, short vert foret',
              peau=((112, 71, 48), 0.9), cheveux=((24, 22, 23), 0.85), short=((30, 84, 54), 1.0)),
    'd': dict(nom='peau claire rosee, cheveux blond sable, short bordeaux',
              peau=((226, 166, 136), 0.9), cheveux=((198, 166, 118), 0.55), short=((116, 30, 48), 1.0), rasage=0.85),
    'e': dict(nom='peau brune, cheveux auburn fonce, short gris anthracite',
              peau=((160, 104, 68), 0.95), cheveux=((82, 40, 29), 0.9), short=((64, 66, 71), 0.9)),
}


def lin(c):
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def srgb(c):
    c = np.clip(c, 0, 1)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - 0.055)


def tsv(rgb):
    """Teinte (degrés), saturation, valeur."""
    mx = rgb.max(-1); mn = rgb.min(-1); d = mx - mn
    s = d / np.maximum(mx, 1e-6)
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    dd = np.maximum(d, 1e-6)
    h = np.where(mx == r, ((g - b) / dd) % 6, np.where(mx == g, (b - r) / dd + 2, (r - g) / dd + 4)) * 60
    return np.where(d < 1e-6, 0, h), s, mx


def marche(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


# ------------------------------------------------------------------ Lecture
img = np.asarray(Image.open(f'{OUT}/leo_couleurs.bytes').convert('RGB')).astype(np.float32) / 255
H, W = img.shape[:2]
j = np.load(f'{ICI}/jeu.npz'); P, TRI, UV, tete_s, visage_s = j['P'], j['TRI'], j['UV'], j['tete'], j['visage']
m = np.load(f'{ICI}/modele.npz'); reperes = m['reperes']          # sourcils G D, yeux G D, coins G D, bouche (pixels)

# Ce que chaque pixel de la carte montre : piece (corps ou tete), hauteur et direction autour de la tete.
tete_axe = P[tete_s & (P[:, 1] > 1.58)]
ax_x, ax_z = np.median(tete_axe[:, 0]), (tete_axe[:, 2].min() + tete_axe[:, 2].max()) / 2
angle = np.degrees(np.arctan2(P[:, 0] - ax_x, P[:, 2] - ax_z))
attr = np.stack([tete_s.astype(np.float32), P[:, 1], np.abs(angle)], 1)
carte = np.zeros((H, W, 3), np.float32); utile = np.zeros((H, W), bool)
uvp = np.stack([UV[:, 0] * W, (1 - UV[:, 1]) * H], axis=1)[TRI]
pas = np.clip(np.ceil((uvp.max(1) - uvp.min(1)).max(1) * 1.3).astype(int), 1, 300)
for mm in np.unique(pas):
    i, k = np.meshgrid(np.arange(mm + 1), np.arange(mm + 1), indexing='ij')
    ok = i + k <= mm
    B = np.stack([1 - (i[ok] + k[ok]) / mm, i[ok] / mm, k[ok] / mm], axis=1)
    sel = pas == mm
    p = np.einsum('pk,fkd->fpd', B, uvp[sel]).reshape(-1, 2)
    a_ = np.einsum('pk,fkd->fpd', B, attr[TRI[sel]]).reshape(-1, 3)
    yy, xx = np.clip(p[:, 1].astype(int), 0, H - 1), np.clip(p[:, 0].astype(int), 0, W - 1)
    carte[yy, xx] = a_; utile[yy, xx] = True
_, (iy, ix) = ndi.distance_transform_edt(~utile, return_indices=True)
carte = carte[iy, ix]
zone_tete = carte[..., 0] > 0.5                                     # des cheveux sont possibles
carte_tete = np.zeros((H, W), bool); carte_tete[1536:, :460] = True   # la carte du visage
oeilG, oeilD = reperes[2], reperes[3]

# ------------------------------------------------------------------ Matieres
# Trois familles de couleurs : bleu marine (short, liserés), neutre (tissus blancs, gris, noirs : jamais
# touchés), chaud (peau et cheveux). Un pixel franc appartient à une famille ; un pixel de bord est un mélange
# des deux familles les plus proches, dosé d'après leurs couleurs locales : pas de frange de l'ancienne couleur.
h, s, v = tsv(img)
coeurs = [
    (h >= 195) & (h <= 255) & (s >= 0.40),                                    # marine
    (s <= 0.08) | ((h >= 180) & (h <= 270) & (s <= 0.16)),                    # neutre
    ((h <= 50) | (h >= 345)) & (s >= 0.33),                                   # chaud
]
MARINE, NEUTRE, CHAUD = 0, 1, 2
dist = np.zeros((3, H, W), np.float32); locale = np.zeros((3, H, W, 3), np.float32)
for k in range(3):
    coeur = ndi.binary_erosion(coeurs[k], np.ones((3, 3), bool))
    poids = ndi.gaussian_filter(coeur.astype(np.float32), 2.0)
    douce = np.stack([ndi.gaussian_filter(img[..., c] * coeur, 2.0) for c in range(3)], axis=-1) / np.maximum(poids, 1e-4)[..., None]
    d, (iy, ix) = ndi.distance_transform_edt(~coeur, return_indices=True)
    dist[k] = d; locale[k] = douce[iy, ix]
    del douce, iy, ix
ordre = np.argsort(dist, axis=0)
ka, kb = ordre[0], ordre[1]                                                    # famille la plus proche, la suivante
da = np.take_along_axis(dist, ka[None], 0)[0]; db = np.take_along_axis(dist, kb[None], 0)[0]
la = np.take_along_axis(locale, ka[None, ..., None], 0)[0]; lb = np.take_along_axis(locale, kb[None, ..., None], 0)[0]
ecart = la - lb
part_a = np.clip(((img - lb) * ecart).sum(-1) / np.maximum((ecart * ecart).sum(-1), 1e-4), 0, 1)
part_a = np.where(da == 0, 1.0, part_a)                                        # pixel franc
part_a = part_a + (1 - part_a) * marche(8, 14, db)                             # l'autre famille est loin : pas de mélange
del ecart, ordre
part = np.zeros((3, H, W), np.float32)
np.put_along_axis(part, ka[None], part_a[None], 0)
np.put_along_axis(part, kb[None], (1 - part_a)[None], 0)


def composante(k):
    """Couleur de la famille « k » dans chaque pixel : le pixel lui-même s'il est franc, sinon le pixel
    débarrassé de l'autre famille, sinon (famille minoritaire) la couleur locale de la famille."""
    autre = np.where((ka == k)[..., None], lb, la)
    m = part[k][..., None]
    exacte = np.clip((img - (1 - m) * autre) / np.maximum(m, 0.4), 0, 1)
    w = marche(0.4, 0.7, m)
    return (w * exacte + (1 - w) * locale[k]).astype(np.float32)


c_marine = composante(MARINE); c_chaud = composante(CHAUD)
del la, lb, locale

# Cheveux ou peau : seulement sur la tete. Les cheveux sont sombres ; la barbe de trois jours est un melange
# peau-cheveux, dose par la clarte ; une ombre de peau (narine, oreille) est plus saturee que les cheveux.
_, sc, vc = tsv(c_chaud)
chaud_franc = part[CHAUD] > 0.9
# Yeux : autour de chaque oeil (reperes de la carte du visage), rien ne change sauf la peau franche :
# ni l'iris, ni le blanc de l'oeil, ni le trait des cils.
yy, xx = np.mgrid[0:H, 0:W]
yeux = np.zeros((H, W), np.float32)
for ox, oy in (oeilG, oeilD):
    r = np.sqrt(((xx - ox) / 40.0) ** 2 + ((yy - oy) / 19.0) ** 2)
    yeux = np.maximum(yeux, 1 - marche(0.8, 1.0, r))
ym = (oeilG[1] + oeilD[1]) / 2
# Barbe de trois jours : bas du visage dans la carte, et machoire, joues et cou sur le reste de la tete
# (sous le nez, cote visage ; la nuque et les pattes gardent leurs cheveux).
barbe = (carte_tete * marche(60, 80, yy - ym)).astype(np.float32)
machoire = np.maximum(barbe, (zone_tete & ~carte_tete) * marche(1.625, 1.605, carte[..., 1]) * marche(112, 98, carte[..., 2])).astype(np.float32)
del yy, xx
# Part de poils dans chaque pixel chaud.
cheveux = 1 - marche(0.30, 0.62, vc)
cheveux *= 1 - marche(0.58, 0.66, sc) * marche(0.40, 0.46, vc)
sombre = zone_tete & chaud_franc & (vc <= 0.42)
masse = marche(0.6, 0.85, ndi.gaussian_filter(sombre.astype(np.float32), 3.0)) * (1 - machoire)   # au milieu des cheveux : reflets compris
cheveux = cheveux + (1 - cheveux) * masse
cheveux *= 1 - marche(10, 24, ndi.distance_transform_edt(~sombre))
cheveux *= (1 - 0.45 * machoire) * zone_tete * (1 - yeux)
peau_sure = marche(0.38, 0.48, sc) * marche(0.42, 0.52, vc)
chaud = part[CHAUD] * (1 - yeux * (1 - peau_sure))
m_peau = (chaud * (1 - cheveux)).astype(np.float32)
m_cheveux = (chaud * cheveux).astype(np.float32)
m_short = part[MARINE]

# Couleur moyenne de départ de chaque matière (moyenne géométrique, en lumière linéaire, sur les pixels montrés).
def depart(masque, couleur):
    sel = utile & (masque > 0.9)
    return np.exp(np.log(np.maximum(lin(couleur[sel]), 1e-4)).mean(0))


base = {'peau': depart(m_peau, c_chaud), 'cheveux': depart(m_cheveux, c_chaud), 'short': depart(m_short, c_marine)}
# Barbe de trois jours, bord des sourcils, naissance des cheveux : le pixel est un mélange de peau et de poils.
# Chaque part est recolorée pour ce qu'elle est : les poils à la couleur des cheveux, la peau dessous en peau.
# Dans la masse des cheveux, le pixel garde son propre ombrage ; ailleurs, les poils ont une couleur unie, sombre.
poil = srgb(base['cheveux'] * 0.6).astype(np.float32)
c_cheveux = (masse[..., None] * c_chaud + (1 - masse[..., None]) * poil).astype(np.float32)
dose = np.minimum(cheveux, 0.6)[..., None]
c_peau = np.clip((c_chaud - dose * poil) / (1 - dose), 0, 1).astype(np.float32)
del dose
for k_, b_ in base.items():
    print('depart', k_, (srgb(b_) * 255).round().astype(int))
Image.fromarray((np.stack([m_cheveux, m_peau, m_short], axis=-1) * 255).astype(np.uint8)).resize((W // 2, H // 2), Image.BILINEAR).save(f'{ICI}/apercu_masques.png')


LUMIERE = np.array([0.2126, 0.7152, 0.0722])


def recolore(couleur, depart_lin, cible, contraste, par_canal):
    """Même ombrage, autre couleur, en lumière linéaire : chaque canal garde son rapport à la moyenne de la
    matière (peau, cheveux : les ombres gardent leur chaleur) ou, pour un tissu, seule la clarté le garde
    (un gris reste gris, sans reflets bleus hérités du bleu marine)."""
    x = np.maximum(lin(couleur), 1e-4)
    clarte = ((x @ LUMIERE) / (depart_lin @ LUMIERE))[..., None]
    # Peau, cheveux : moitie rapport par canal (les ombres gardent leur chaleur), moitie clarte seule
    # (les reflets, moins colores que la moyenne, ne virent pas au jaune sous une autre carnation).
    rapport = np.sqrt((x / depart_lin) * clarte) if par_canal else clarte
    y = lin(np.array(cible) / 255.0) * rapport ** contraste
    y = np.where(y > 0.8, 0.8 + 0.2 * np.tanh((y - 0.8) / 0.2), y)             # les reflets ne saturent pas
    return srgb(y).astype(np.float32)


def blanc_du_jeu(c):
    """Part de « tissu blanc » que le shader du jeu teinte à la couleur de l'équipe (Character.shader)."""
    return np.clip((c.min(-1) - 0.55) / 0.2, 0, 1) * np.clip(1 - (c.max(-1) - c.min(-1)) / 0.16, 0, 1)


rendu = Rendu(P, TRI, UV)
blanc_base = np.maximum(blanc_du_jeu(img), blanc_du_jeu(lin(img)))
for lettre, var in VARIANTES.items():
    res = img.copy()
    # « rasage » : part de la barbe de trois jours rendue à la peau. Une barbe blonde, recolorée, ferait une
    # tache jaune sur la mâchoire : le blond est rasé de près.
    rase = var.get('rasage', 0.0) * np.maximum(barbe, machoire)
    m_cheveux_v = m_cheveux * (1 - rase)
    m_peau_v = m_peau + m_cheveux * rase
    for masque, couleur, cle in ((m_peau_v, c_peau, 'peau'), (m_cheveux_v, c_cheveux, 'cheveux'), (m_short, c_marine, 'short')):
        cible, contraste = var[cle]
        res += masque[..., None] * (recolore(couleur, base[cle], cible, contraste, cle != 'short') - couleur)
    res = np.clip(res, 0, 1)
    # La peau ne doit jamais passer pour un tissu blanc aux yeux du jeu : assez de couleur dans les reflets.
    mx = res.max(-1, keepdims=True); chroma = mx[..., 0] - res.min(-1)
    pale = (m_peau > 0.5) & (chroma < 0.2) & (mx[..., 0] > 0.6)
    res[pale] = (mx - (mx - res) * (0.2 / np.maximum(chroma, 0.02))[..., None])[pale]
    res = np.clip(res, 0, 1)
    sortie = (res * 255 + 0.5).astype(np.uint8)
    # Contrôles chiffrés : les tissus blancs n'ont pas bougé ; rien d'autre n'est devenu « blanc » pour le jeu.
    r8 = sortie.astype(np.float32) / 255
    blanc = np.maximum(blanc_du_jeu(r8), blanc_du_jeu(lin(r8)))
    intact = part[NEUTRE] > 0.99
    print(lettre, var['nom'], '| ecart max sur les tissus neutres', int(np.abs(sortie[intact].astype(int) - (img[intact] * 255 + 0.5).astype(np.uint8)).max()),
          '| pixels montres devenus blancs pour le jeu', int((utile & (blanc > 0.3) & (blanc_base < 0.1)).sum()))
    tampon = io.BytesIO(); Image.fromarray(sortie).save(tampon, format='PNG')
    open(f'{OUT}/leo_couleurs_{lettre}.bytes', 'wb').write(tampon.getvalue())
    Image.fromarray(np.hstack([rendu.vue(sortie, 0), rendu.vue(sortie, 180),
                               rendu.vue(sortie, 0, zoom=4.2, cy=1.62), rendu.vue(sortie, 50, zoom=4.2, cy=1.62), rendu.vue(sortie, 110, zoom=4.2, cy=1.62)])).save(f'{ICI}/apercu_variante_{lettre}.png')
print('fini')
