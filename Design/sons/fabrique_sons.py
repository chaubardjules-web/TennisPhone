"""Prépare les enregistrements du jeu à partir des fichiers produits avec ElevenLabs.

Entrée : un dossier de fichiers bruts (mp3), nommés comme dans les tables ci-dessous.
Sortie : Assets/TennisPhone/Resources/Audio/*.mp3

- Bruitages et musiques : copiés tels quels, sous leur nom définitif (les prises ratées,
  muettes ou clairsemées, ne sont pas reprises).
- Clameurs : le début, trop lent à monter, est coupé.
- Murmure du stade : la partie qui contient un bruit isolé est retirée.
- Voix de l'arbitre : chaque planche de six phrases est découpée aux silences.

Usage : python fabrique_sons.py <dossier des fichiers bruts> [rebonds, séparés par des virgules]
Demande ffmpeg, numpy et scipy.
"""
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

import numpy as np
from scipy.io import wavfile

RACINE = Path(__file__).resolve().parents[2]
SORTIE = RACINE / "Assets" / "TennisPhone" / "Resources" / "Audio"

# nom définitif -> fichier brut
COPIES = {
    "frappe_plate_1": "frappe_plate_1",
    "frappe_plate_2": "frappe_plate_2",
    "frappe_plate_3": "frappe_plate_3",
    "frappe_plate_4": "frappe_plate_4",
    "frappe_lift_1": "frappe_lift_1",
    "frappe_lift_2": "frappe_lift_2",
    "frappe_lift_3": "frappe_lift_3",
    "frappe_slice_1": "frappe_slice_4",
    "frappe_slice_2": "frappe_slice_6",
    "frappe_slice_3": "frappe_slice_7",
    "service_1": "service_1",
    "service_2": "service_2",
    "service_3": "service_3",
    "filet_1": "filet_1",
    "filet_2": "filet_2",
    "bande_1": "bande_1",
    "bande_2": "bande_4",
    "dans_le_vide_1": "dans_le_vide_2",
    "dans_le_vide_2": "dans_le_vide_4",
    "lancer_1": "lancer_1",
    "lancer_2": "lancer_2",
    "point_gagne": "point_gagne_1",
    "point_perdu": "point_perdu_1",
    "jeu_gagne": "jeu_gagne",
    "jeu_perdu": "jeu_perdu",
    "musique_accueil": "musique_accueil",
    "musique_victoire": "musique_victoire",
    "musique_defaite": "musique_defaite",
    "public_petit_1": "public_petit_1",
    "public_petit_2": "public_petit_3",
    "public_oh_1": "public_oh_1",
    "public_oh_2": "public_oh_2",
    "public_ah_1": "public_ah_1",
    "public_ah_2": "public_ah_2",
}

# Rebonds : les prises retenues (la ligne de commande peut en donner d'autres).
REBONDS = ["rebond_8", "rebond_9", "rebond_10", "rebond_11"]

# Clameurs : coupées là où le son atteint cette part de son maximum.
CLAMEURS = {"public_grand_1": 0.15, "public_grand_2": 0.2, "public_grand_3": 0.15}

# Murmure : secondes gardées.
MURMURE = ("ambiance", 0.0, 19.0)

# Planches de voix : les six phrases de chacune, dans l'ordre (None : phrase enregistrée mais pas utilisée).
VOIX = {
    "voix_1": ["score_15_0", "score_30_0", "score_40_0", "score_0_15", "score_15_a", "score_30_15"],
    "voix_2": ["score_40_15", "score_0_30", "score_15_30", "score_30_a", "score_40_30", "score_0_40"],
    "voix_3": ["score_15_40", "score_30_40", "score_egalite", "score_avantage_service", "score_avantage_retour", "arbitre_balle_de_match"],
    "voix_4": ["arbitre_jeu", "arbitre_jeu_set_match", "arbitre_faute", "arbitre_double_faute", "arbitre_prets", None],
    "voix_5": ["jeux_1_0", "jeux_2_0", "jeux_3_0", "jeux_4_0", "jeux_5_0", "jeux_1_partout"],
    "voix_6": ["jeux_2_1", "jeux_3_1", "jeux_4_1", "jeux_5_1", "jeux_2_partout", "jeux_3_2"],
    "voix_7": ["jeux_4_2", "jeux_5_2", "jeux_3_partout", "jeux_4_3", "jeux_5_3", "jeux_4_partout"],
    "voix_8": ["jeux_5_4", "jeux_5_partout", None, None, None, None],
}

# Débuts et fins de phrase relevés à la main quand les silences ne suffisent pas
# (pauses à l'intérieur d'une phrase aussi longues que celles qui séparent deux phrases).
COUPES = {
    "voix_4": [(0.0, 0.34), (0.88, 2.66), (3.07, 3.52), (3.82, 4.62), (5.06, 6.07), (6.6, 7.76)],
    "voix_8": [(0.0, 1.2), (1.69, 2.67), (3.07, 3.7), (4.09, 4.58), (4.77, 5.4), (5.85, 6.16)],
}


def decode(source, travail):
    cible = travail / (source.stem + ".wav")
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", str(source), "-ac", "1", "-ar", "44100", str(cible)], check=True)
    frequence, data = wavfile.read(cible)
    return frequence, data.astype(np.float64) / 32768.0


def encode(echantillons, frequence, cible, travail):
    temporaire = travail / (cible.stem + "_sortie.wav")
    wavfile.write(temporaire, frequence, np.clip(echantillons * 32767.0, -32768, 32767).astype(np.int16))
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", str(temporaire), "-c:a", "libmp3lame", "-b:a", "192k", str(cible)], check=True)


def enveloppe(x, frequence, pas_s):
    pas = int(frequence * pas_s)
    n = len(x) // pas
    return np.sqrt((x[: n * pas].reshape(n, pas) ** 2).mean(axis=1))


def fondus(x, frequence, entree=0.008, sortie=0.03):
    x = x.copy()
    a = min(len(x), int(frequence * entree))
    b = min(len(x), int(frequence * sortie))
    x[:a] *= np.linspace(0.0, 1.0, a)
    x[len(x) - b:] *= np.linspace(1.0, 0.0, b)
    return x


def phrases(x, frequence, nombre):
    """Découpe aux plus longs silences : renvoie (début, fin) de chaque phrase, en secondes."""
    pas = 0.01
    env = enveloppe(x, frequence, pas)
    calme = env < env.max() * 0.04
    trous = []
    i = 0
    while i < len(calme):
        if calme[i]:
            j = i
            while j < len(calme) and calme[j]:
                j += 1
            if i > 0 and j < len(calme):
                trous.append((j - i, i, j))
            i = j
        else:
            i += 1
    separations = sorted(sorted(trous, reverse=True)[: nombre - 1], key=lambda t: t[1])
    voix = np.where(~calme)[0]
    bornes = [voix[0]] + [v for _, a, b in separations for v in (a, b)] + [voix[-1] + 1]
    return [(bornes[k] * pas, bornes[k + 1] * pas) for k in range(0, len(bornes), 2)]


def main():
    brut = Path(sys.argv[1])
    if len(sys.argv) > 2:
        REBONDS[:] = sys.argv[2].split(",")
    SORTIE.mkdir(parents=True, exist_ok=True)
    produits = []
    with tempfile.TemporaryDirectory() as dossier:
        travail = Path(dossier)

        for nom, source in COPIES.items():
            shutil.copyfile(brut / (source + ".mp3"), SORTIE / (nom + ".mp3"))
            produits.append(nom)

        for rang, source in enumerate(REBONDS, 1):
            shutil.copyfile(brut / (source + ".mp3"), SORTIE / (f"rebond_{rang}.mp3"))
            produits.append(f"rebond_{rang}")

        for nom, part in CLAMEURS.items():
            frequence, x = decode(brut / (nom + ".mp3"), travail)
            env = enveloppe(x, frequence, 0.05)
            depart = max(0, int(np.argmax(env > env.max() * part)) * 0.05 - 0.05)
            encode(fondus(x[int(depart * frequence):], frequence, entree=0.06, sortie=0.2), frequence, SORTIE / (nom + ".mp3"), travail)
            produits.append(nom)
            print(f"{nom}: coupe a {depart:.2f} s")

        nom, debut, fin = MURMURE
        frequence, x = decode(brut / (nom + ".mp3"), travail)
        encode(x[int(debut * frequence): int(fin * frequence)], frequence, SORTIE / (nom + ".mp3"), travail)
        produits.append(nom)

        for planche, noms in VOIX.items():
            frequence, x = decode(brut / (planche + ".mp3"), travail)
            coupes = COUPES.get(planche) or phrases(x, frequence, len(noms))
            if len(coupes) != len(noms):
                raise SystemExit(f"{planche}: {len(coupes)} phrases trouvees pour {len(noms)} attendues")
            for nom, (debut, fin) in zip(noms, coupes):
                if nom is None:
                    continue
                a = max(0, int((debut - 0.03) * frequence))
                b = min(len(x), int((fin + 0.08) * frequence))
                encode(fondus(x[a:b], frequence), frequence, SORTIE / (nom + ".mp3"), travail)
                produits.append(nom)
                print(f"{nom}: {debut:.2f} - {fin:.2f} s ({fin - debut:.2f} s)")

    print(len(produits), "fichiers")


if __name__ == "__main__":
    main()
