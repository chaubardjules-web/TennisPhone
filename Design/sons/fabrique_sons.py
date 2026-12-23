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
    # Commentateur de télévision (autre voix que l'arbitre) : réactions aux gros points, puis fins de jeu et de match.
    "commentaire_points": ["commentaire_point_1", "commentaire_point_2", "commentaire_point_3", "commentaire_ace_1",
                           "commentaire_ace_2", "commentaire_point_4"],
    "commentaire_match": ["commentaire_fin_1", "commentaire_fin_2", "commentaire_balle_de_match", "commentaire_defense",
                          "commentaire_point_5", "commentaire_jeu"],
    # La commentatrice (« Sophie ») et les relances du commentateur (« Marc ») : ils se passent la parole.
    "commentatrice_a": ["sophie_coup", "sophie_magnifique", "sophie_ace", "sophie_public"],
    "commentatrice_b": ["sophie_balle_de_match", "sophie_bravo", "sophie_relanceur", "sophie_execute", "sophie_jeu"],
    "commentaire_relances": ["marc_tout_a_fait", "marc_service", "marc_souffle", "marc_merci", "marc_avis", "marc_jeu"],
    # Les joueurs : quatre cris de joie puis deux de dépit, pour deux voix.
    "joueur_a": ["joueur_a_joie_1", "joueur_a_joie_2", "joueur_a_joie_3", "joueur_a_joie_4", "joueur_a_depit_1", "joueur_a_depit_2"],
    "joueur_b": ["joueur_b_joie_1", "joueur_b_joie_2", "joueur_b_joie_3", "joueur_b_joie_4", "joueur_b_depit_1", "joueur_b_depit_2"],
}

# Planches dont chaque phrase est ramenée au même niveau de crête (cris et murmures n'ont pas la même force).
NIVELEES = {"commentaire_points": 0.8, "commentaire_match": 0.8, "joueur_a": 0.8, "joueur_b": 0.8,
            "commentatrice_a": 0.8, "commentatrice_b": 0.8, "commentaire_relances": 0.8}

# Commentateur, phrases longues : copiées d'un bloc, silences de début et de fin retirés.
ENTIERES = ["commentaire_ouverture_1", "commentaire_ouverture_2", "commentaire_ouverture_3",
            # Ouvertures à deux voix : « a » parle, « b » répond.
            "duo_1a", "duo_1b", "duo_2a", "duo_2b", "duo_3a", "duo_3b"]

# Cris d'effort à la frappe : la partie sonore seule, ramenée à cette crête.
CRIS = {**{f"cri_a_{i}": 0.7 for i in range(1, 5)}, **{f"cri_b_{i}": 0.7 for i in range(1, 5)},
        **{f"cri_fort_{i}": 0.8 for i in range(1, 5)}}

# Débuts et fins de phrase relevés à la main quand les silences ne suffisent pas
# (pauses à l'intérieur d'une phrase aussi longues que celles qui séparent deux phrases).
COUPES = {
    "voix_4": [(0.0, 0.34), (0.88, 2.66), (3.07, 3.52), (3.82, 4.62), (5.06, 6.07), (6.6, 7.76)],
    "voix_8": [(0.0, 1.2), (1.69, 2.67), (3.07, 3.7), (4.09, 4.58), (4.77, 5.4), (5.85, 6.16)],
    "commentaire_points": [(0.02, 1.42), (2.14, 4.52), (5.46, 6.76), (7.42, 9.06), (9.76, 10.76), (11.44, 14.06)],
    "commentaire_match": [(0.04, 2.38), (3.72, 6.6), (7.86, 10.42), (11.68, 12.74), (13.64, 15.28), (16.4, 18.82)],
    "commentatrice_a": [(0.12, 2.62), (3.88, 5.98), (7.14, 9.02), (10.16, 11.84)],
    "commentatrice_b": [(0.06, 2.56), (4.26, 6.98), (8.28, 9.84), (11.16, 13.18), (14.42, 16.34)],
    "commentaire_relances": [(0.08, 1.2), (2.82, 4.64), (5.98, 7.08), (8.54, 10.94), (11.96, 13.24), (14.36, 16.26)],
    "joueur_a": [(0.08, 1.02), (2.24, 2.9), (4.02, 5.56), (6.38, 7.06), (7.94, 8.8), (9.5, 10.6)],
    "joueur_b": [(0.04, 0.74), (2.0, 2.52), (4.04, 5.54), (6.34, 6.78), (7.98, 9.16), (9.66, 10.9)],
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


def actif(x, frequence):
    """Premier et dernier échantillon de la partie sonore (au-dessus de 5 % du maximum)."""
    pas = int(frequence * 0.01)
    env = enveloppe(x, frequence, 0.01)
    fort = np.where(env > env.max() * 0.05)[0]
    return fort[0] * pas, (fort[-1] + 1) * pas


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
                morceau = x[a:b]
                if planche in NIVELEES:
                    morceau = morceau * (NIVELEES[planche] / max(np.abs(morceau).max(), 1e-4))
                encode(fondus(morceau, frequence), frequence, SORTIE / (nom + ".mp3"), travail)
                produits.append(nom)
                print(f"{nom}: {debut:.2f} - {fin:.2f} s ({fin - debut:.2f} s)")

        for nom in ENTIERES:
            frequence, x = decode(brut / (nom + ".mp3"), travail)
            debut, fin = actif(x, frequence)
            morceau = x[max(0, debut - int(0.03 * frequence)): fin + int(0.1 * frequence)]
            encode(fondus(morceau * (0.8 / np.abs(morceau).max()), frequence), frequence, SORTIE / (nom + ".mp3"), travail)
            produits.append(nom)
            print(f"{nom}: {len(morceau) / frequence:.2f} s")

        for nom, crete in CRIS.items():
            frequence, x = decode(brut / (nom + ".mp3"), travail)
            debut, fin = actif(x, frequence)
            morceau = x[max(0, debut - int(0.015 * frequence)): fin + int(0.12 * frequence)]
            encode(fondus(morceau * (crete / np.abs(morceau).max()), frequence, entree=0.004, sortie=0.06), frequence,
                   SORTIE / (nom + ".mp3"), travail)
            produits.append(nom)
            print(f"{nom}: {len(morceau) / frequence:.2f} s")

    print(len(produits), "fichiers")


if __name__ == "__main__":
    main()
