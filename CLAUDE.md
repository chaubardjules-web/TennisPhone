# TennisPhone

Jeu de tennis Unity, solo contre une IA, vue derrière le joueur. L'iPhone sert de raquette : il ouvre une page web servie par Unity et envoie ses capteurs par WebSocket.

## Cadrage validé (2026-11-16)

- **Moteur** : Unity 6000.6.9f1. Pilotage de l'éditeur par MCP for Unity (CoplayDev).
- **Référence de gameplay** : MinimumTennis (MIT, lecture du code C#) + tetetennis (sans licence : relever des valeurs uniquement, via REA sur la démo web) + règles officielles du tennis. Résultat dans `REFERENCE.md`, chaque élément étiqueté « observé », « déduit » ou « inconnu » avec sa source. Aucun code ni asset repris.
- **Téléphone** : iPhone (Safari). Connexion directe en Wi-Fi en HTTPS/WSS avec un certificat local (profil à installer et approuver une fois sur l'iPhone). Pas de tunnel.
- **Page manette** : bouton « Activer la raquette » (permission DeviceMotion iOS déclenchée par un clic), envoi DeviceMotion + DeviceOrientation à 60 Hz.
- **Vibration** : Safari iOS n'a pas d'API de vibration. Tenter un contournement, avec son + flash d'écran en repli.
- **Joueur** : déplacement automatique, le joueur ne gère que le swing. Droitier par défaut, réglable.
- **Swing** : pic d'accélération + vitesse angulaire. Timing → direction (tôt = croisé, tard = long de ligne), intensité → puissance, geste du poignet → lift ou slice (voir « État du projet » pour ce que les mesures ont montré).
- **Service** : deux gestes (lever le téléphone lance la balle, un swing la frappe).
- **Score** : 15/30/40, égalité, avantage. Set au premier à 3 jeux, réglable.

## Contraintes

- Assets originaux ou libres de droits : formes simples et matériaux Unity. Aucun nom, sprite, son ou personnage de Nintendo.
- Toutes les constantes de gameplay dans un ScriptableObject (`GameplayConfig`).
- Mode clavier/souris pour tester sans téléphone.
- Les clés privées de certificat (`/Certs/`) ne sont jamais versionnées.

## Méthode

Étapes dans cet ordre, chacune testable :

1. Phase REA : `REFERENCE.md`.
2. a. Connexion téléphone → Unity avec écran de debug des capteurs.
3. b. Détection du swing sur une raquette seule.
4. c. Balle, physique, filet, limites du court.
5. d. IA adverse.
6. e. Score, service, HUD.

Après chaque étape : lancer le jeu, lire la console, corriger, puis commit Git et push vers le dépôt GitHub privé.

## Mode match pour la télé (cadrage du 2026-12-19)

Demande du joueur pour une démonstration au bureau (Deloitte Digital) : un seul mode, le match, jouable à 1, 2 ou 4 depuis un menu d'accueil, sur une télé branchée au PC.

- **1 joueur** : simple contre l'ordinateur. **2 joueurs** : duel, écran scindé en deux. **4 joueurs** : double, écran scindé (une moitié par équipe). Une place sans téléphone est jouée par l'ordinateur.
- **Un téléphone par joueur**. Tout se commande depuis le téléphone (mode, lancer la partie, pause, niveau, main, rejouer, accueil) : personne n'a besoin du clavier.
- **Écran** : pendant le jeu, le score et rien d'autre, sauf la vitesse d'une frappe et les annonces balle morte (jeu, set, faute). Les consignes sont sur le téléphone.
- **Public** : bandeaux et pancartes aux logos Deloitte Digital et Pierre Fabre (fichiers fournis par le joueur), exclamations sur les gros points, plan de coupe sur la tribune après un jeu gagné. Tout se passe d'un geste ou d'un bouton.
- **Déplacement par webcam** : retiré du match (une webcam ne suit pas plusieurs joueurs devant une télé). Le code reste dans le projet (`WebcamTracker`, `BodyTracker`, `WebcamHud`), plus rien ne l'allume.
- Aucune comparaison avec d'autres jeux : le style, le stade et les personnages sont originaux.

## État du projet (2026-12-23)

Le jeu complet se joue dans `Assets/TennisPhone/Scenes/Court.unity`, ou avec l'exécutable `Build/DigitalOpen/DigitalOpen.exe`. Son nom à l'écran : « Digital Open ».

### Déroulé d'une partie

- **Accueil** (`GameScreen.Menu`) : un lobby. Les joueurs sont dans la scène, au centre ; en bas à gauche le nombre de joueurs (1, 2, 4), la longueur du match et le niveau de l'ordinateur ; en bas à droite « Jouer » ; en haut à droite « Inviter » (touche `Q`, clic, ou bouton d'un téléphone), qui ouvre le panneau des deux codes QR : le grand ouvre la manette, le petit (« 1re fois ? ») prépare un téléphone qui n'a jamais joué. Les codes ne sont pas affichés tant qu'on ne les demande pas. Quand le PC a allumé son propre Wi-Fi, le panneau montre trois codes numérotés de même taille : 1 le Wi-Fi du PC, 2 « 1re fois ? » (certificat), 3 la manette (`RallyHud.DrawJoinSteps`). Un match de démonstration tourne derrière, une musique joue.
- **Match** (`GameScreen.Match`) : un set, premier à 1, 2, 3 ou 6 jeux. Ce nombre se choisit à l'accueil (pastille « 3 JEUX GAGNANTS », touche `J`, ou bouton du téléphone) ; il est gardé d'un lancement à l'autre (`RallyController.GamesToWin`, valeur de départ `gamesToWinSet`). Service à tour de rôle ; en double, chaque joueur sert un jeu sur quatre.
- **Résultats** (`GameScreen.Results`) : vainqueur, score, points, aces, coups gagnants, fautes, frappe la plus rapide, plus long échange ; « Rejouer » ou « Accueil ».

### Architecture du match

- `Game/MatchEngine.cs` : moteur du match, sans rien d'Unity à l'écran (il tourne aussi dans les tests et les simulations). Modes `Solo`, `Duel`, `Doubles`. Personnages pairs : camp 0 (z négatif) ; impairs : camp 1. Il gère le service, l'échange, les déplacements, les frappes des joueurs et de l'ordinateur, le score (`MatchScore`).
- `Game/RallyController.cs` : chef d'orchestre. Écrans (accueil, match, résultats), places des joueurs, téléphones, clavier, pause, démonstration. Il ne dessine rien et relaie les événements du moteur.
- `Game/MatchVisuals.cs` : court, décor, personnages, balle, effets, et les caméras (une par camp quand les deux camps ont un joueur, sinon une seule).
- `DebugUI/RallyHud.cs` : accueil, score, annonces, pause, résultats. `Audio/SoundPlayer.cs` : sons. `Game/PhoneRemote.cs` : dialogue avec les pages manette.

### Ce que les mesures réelles ont changé par rapport au cadrage

Deux enregistrements des capteurs de l'iPhone du joueur ont servi à régler la détection :

- **Lift** : rotation rapide du poignet autour du manche (plus de 250 °/s en moyenne pendant le geste).
- **Slice** : le poignet tourne dans le même sens que pour le lift. Ce qui le distingue : l'écran du téléphone finit tourné vers le ciel après la frappe. Il est donc reconnu juste après l'impact (`SwingRefined`, même `Id` que le swing), et la trajectoire de la balle est corrigée en vol.
- **Lancer du service** : le geste est trop lent pour le détecteur de swing. Il est reconnu par l'inclinaison : téléphone tenu bas, puis levé au-dessus de 55° (`TossDetector`). La vitesse du lever (60 à 300 °/s, d'après les levers enregistrés) règle la hauteur du lancer : lever lent, balle basse ; lever vif, balle haute. L'instant idéal de frappe est celui où la balle redescend à `serveContactHeight` : un lancer haut laisse donc plus de temps. Le bouton du téléphone et la flèche haut donnent un lancer moyen (`tossDefaultStrength`).
- **Vibration** : rien sur iPhone malgré deux contournements. Le retour à l'impact est un son et un flash d'écran.

### Difficulté et équilibrage

Réglés en faisant jouer des sets entiers à des joueurs automatiques (`Game/MatchSimulation.cs`, menu `TennisPhone > Simuler des sets (equilibrage)`) : débutant, moyen, bon, contre chaque niveau, en duel et en double.

- **Frapper fort paie** : une balle rapide resserre la fenêtre de timing de celui qui la reçoit (`fastBallWindowFactor`) et l'ordinateur peut la manquer (`fastBallMissRate` de chaque niveau). Une frappe forte et mal timée sort en longueur (`overhitDepth`).
- **Timing** : tôt = croisé, tard = long de ligne. Hors de la fenêtre (`timingWindow`), ou si la balle est déjà loin du point de frappe (`swingBallTolerance`), le geste part dans le vide ; le joueur peut retenter sur la même balle.
- **Déplacement** : automatique, avec un temps de réaction (`playerReactionDelay`), un replacement plus lent que la course (`playerRecoverFactor`) et une portée limitée (`playerReach`) : un coup bien placé est gagnant.
- Résultats mesurés (8 à 10 sets par cas) : les échanges durent 5 à 13 frappes en moyenne. Contre le niveau normal, le débutant simulé gagne un tiers des points, le joueur moyen deux tiers. Le niveau difficile bat tout le monde, le bon joueur y prend 40 % des points. Ces joueurs automatiques ne remplacent pas un essai avec de vraies personnes.

### Scènes

- `Court.unity` : le jeu (accueil, match, résultats).
- `SwingLab.unity` : raquette seule, jauges du swing, enregistreur de capteurs (touche G : enregistrement guidé).
- `SensorDebug.unity` : connexion du téléphone et capteurs bruts.

Les scènes sont construites par le code : menu `TennisPhone` de l'éditeur (`Assets/TennisPhone/Editor/SceneBuilder.cs`). Tout le décor et les personnages sont créés au lancement, en formes simples.

### Habillage (ART_DIRECTION.md)

La charte est dans `ART_DIRECTION.md` ; sa section 9 bis dit ce qui a été retenu à l'implémentation.

- **Deux ambiances**, champ `Ambiance` du composant `MatchVisuals` (objet `Jeu`) : `Soir` (par défaut : le stade de nuit validé par le joueur, voir plus bas) et `Jour` (l'ancien stade en formes simples, ciel bleu, lampions de couleur ; il n'a pas reçu les nouvelles textures). Champ `Surface` : `Gazon` ou `Sarcelle`. `Palette.Evening` dit aux autres scripts quelle ambiance est en cours.
- Couleurs et matériaux partagés : `Scripts/Art/Palette.cs`. Lumière et brume : `Atmosphere.cs`. Décor : `Court/DecorBuilder.cs`. Panneaux à texte : `Court/SignBuilder.cs`. Personnages : `Player/CharacterModel.cs`. Effets de frappe : `Game/HitEffects.cs`. HUD : `UI/HudSkin.cs` et `DebugUI/RallyHud.cs`.
- **Public** (`Court/CrowdMesh.cs`) : les spectateurs d'une tribune sont fusionnés en quelques maillages colorés par sommet (shader `Resources/Shaders/VertexColor`). Chaque groupe saute d'un bloc ; un second maillage, montré seulement sur les gros points, porte les bras levés et les bouches ouvertes.
- **Plan sur le public** : après un jeu gagné, la caméra montre la tribune de droite (celle que le soleil éclaire) pendant le reste de la pause, avec confettis. En écran scindé, chaque moitié regarde son bout du court. Un swing ou le bouton du téléphone le passe.
- Sons : tous des enregistrements produits avec ElevenLabs, dans `Resources/Audio/*.mp3` (145 fichiers, dont 85 du 2026-12-19, préparés par `Design/sons/fabrique_sons.py` à partir de `Design/sons/source/`) : plusieurs prises de chaque bruit (frappe plate ×4, liftée ×3, slicée ×3, service ×3, rebond ×4, filet ×2, bande ×2, geste dans le vide ×2, lancer ×2), jingles, public (applaudissements ×2, ovation ×3, « oh » ×2, « ah » ×2, murmure en boucle), trois musiques (accueil, victoire, défaite) et 48 phrases d'arbitre. `SoundPlayer` tire une prise au hasard, jamais deux fois la même de suite ; si un fichier manque, le son fabriqué par le code (`Audio/SoundSynth.cs`) le remplace. Le joueur ne veut plus de sons de synthèse.
- Arbitre (`SoundPlayer`, voix française d'ElevenLabs) : « Prêts ? Jouez ! » au début, « Faute ! », « Double faute », le score après chaque point, service d'abord (« Trente, quinze », « Quinze à », « Égalité », « Avantage service »), « Balle de match », « Jeu » suivi du score en jeux (« Deux jeux à un », « Un jeu partout »), « Jeu, set et match ». Les phrases s'enchaînent sans se couper ; le public baisse d'un ton pendant qu'il parle. `SoundPlayer.ScoreCall` et `GamesCall` donnent la phrase d'un score (testés).
- Police du HUD : Franklin Gothic (Heavy, Demi, Medium), lue dans Windows au lancement, à défaut Bahnschrift puis la police d'Unity. Si des fichiers `Baloo2-Medium`, `Baloo2-SemiBold` et `Baloo2-ExtraBold` sont posés dans `Assets/TennisPhone/Resources/Fonts/`, ils passent devant.
- Aucun personnage, décor, logo ou interface d'un jeu existant : les personnages et le stade sont des dessins originaux. Les logos Deloitte Digital et Pierre Fabre viennent des fichiers donnés par le joueur (`Design/logos/`, préparés par `fabrique_logos.py`) : sur les bandeaux, les pancartes et l'accueil (`Court/SignBuilder.cs`, shader `TennisPhone/Logo`). Usage : démonstration interne ; ce sont des marques déposées, à revoir avant toute diffusion.

### Stade de nuit, personnages, sons (2026-12-19, soir)

Le joueur a validé deux images (`Design/propositions/B_stylise_personnage.png` et `B_stylise_stade.png`). Tout ce qui suit vise ces images ; avant de montrer une capture, la comparer à l'image validée, côte à côte (le joueur l'a demandé expressément).

- **Stade** (`DecorBuilder.BuildNight`, ambiance `Soir`) : tribunes en bois sur les quatre côtés, mur de toile verte et rambarde au pied, escaliers, mur de fond, guirlandes d'ampoules, deux tentes blanches, rideau d'arbres, ciel de crépuscule, quatre mâts de projecteurs. Au bord du court (`BuildCourtside`) : chaise d'arbitre avec un arbitre, deux bancs avec sacs et glacières, huit juges de ligne. Si les images du public manquent, l'ancien décor en formes simples prend le relais.
- **Public** : une silhouette par place (environ 4 800), tirée de deux images de 20 personnes, assises et bras levés, réunies dans `Resources/Textures/public.png`. Chaque spectateur est animé par le shader `TennisPhone/Crowd` selon son tempérament (rythme, seuil d'enthousiasme) : il se balance sur sa place, se lève quand le stade s'exclame, saute et lève les bras à sa cadence, puis se rassoit ; un ombrage en demi-cylindre lui donne du volume. `DecorAnimator` règle la part du public debout (`_CrowdCheer`) et la vigueur des sauts (`_CrowdBounce`), et fait crépiter des éclairs d'appareils photo.
- **Public en volume** (`Court/CrowdBodies.cs`, shader `TennisPhone/CrowdBody`, réglage `DecorBuilder.CrowdInVolume`, allumé) : chaque spectateur est un petit corps (buste bombé, tête arrondie, deux bras qui pivotent à l'épaule), habillé par la même image. Un bras baissé n'est pas dessiné. `CrowdInVolume = false` revient aux silhouettes plates (`SpriteMesh.AddSpectator`, shader `TennisPhone/Crowd`), plus légères.
- **Images générées** : public, arbres et ciel viennent d'un générateur d'images (Canva), préparées par `Design/textures/fabrique_textures.py` (découpe des spectateurs, fond rendu transparent, ciel ramené au bleu nuit). Les planches d'origine sont dans `Design/textures/source/`.
- **Matières** : gazon rayé dans le sens du court (`TennisPhone/Ground`), bois et toile posés dans le repère du monde (`TennisPhone/WorldTex`), halos des ampoules et des lampes (`TennisPhone/Glow`). Dessins fabriqués au lancement : `Art/Textures.cs`.
- **Finition de l'image** (`Art/NightGrade.cs`, sur chaque caméra) : éclat autour des lumières, coins assombris, étalonnage, lissage des bords, et flou d'arrière-plan sur les plans rapprochés (`NightGrade.Focus`, posé par `MatchVisuals.ApplyFocus` : célébration, temps fort ; net pendant le jeu). L'anticrénelage de la carte graphique est coupé le soir (trop cher sur la puce intégrée du PC, une Intel Iris Xe).
- **Caméras du soir** : derrière le joueur et basses, comme sur l'image validée (`EveningCameraPosition`, `DuelCameraPosition`, `SplitCameraPosition`). La caméra recule quand le joueur recule derrière sa ligne de fond. La vitesse de frappe s'affiche dans le coin, en bas à droite.
- **Fluidité** : seuls les joueurs et le mobilier du court portent une ombre ; la lumière d'appoint est calculée par sommet. L'image est plafonnée à 1080p ; si le rythme passe sous 51 images par seconde pendant cinq secondes, le jeu rend en 900 puis 720 lignes (`Launch.FrameGuard`). L'essai automatique mesure le rythme sans la limite de l'écran. Mesures du 2026-12-20 sur le PC du joueur (Intel Iris Xe, 1080p, éditeur ouvert à côté), en simple, duel et double : public en volume 69, 68 et 61 images par seconde (deux autres passes du même réglage : 63/66/59 et 58/51/51, l'écart d'une passe à l'autre atteint 15 %) ; public en silhouettes 75, 75 et 64. Le public en volume tient donc 60 sans marge ; le garde-fou baisse l'image à 900 lignes si le rythme chute.
- **Personnage** (refait le 2026-12-23, voir « Personnage TRELLIS » plus bas) : corps et tête générés par TRELLIS à partir de la planche validée, assemblés et exportés par les scripts de `Design/modele/trellis/` dans `Resources/Models/leo_*`. `Player/CharacterMesh.cs` le charge ; `CharacterModel.BuildFromModel` l'anime. Shader `TennisPhone/Character` : les tissus blancs (polo, bandeau, chaussettes, poignets) prennent la couleur de l'équipe. L'ancienne chaîne (`Design/modele/fabrique.py`, `retouche.py`, `variantes.py`, forme Hunyuan3D) reste dans le dépôt mais ne sert plus.
- **Cinq joueurs** (`SkinLibrary`) : le même personnage en cinq carnations, chevelures et shorts (`Design/modele/trellis/variantes.py` écrit `leo_couleurs_b` à `_e`), de tailles et de carrures différentes. Les émotions passent par le corps et par le visage (voir « Visages »).
- **Raquette** : quand un geste touche la balle, la raquette est posée sur la balle à l'instant de la frappe (`MatchVisuals.PoseRacket`), puis accompagne. Le joueur prépare son geste, fait une fente si la balle est hors de portée (`MaxLunge`) et saute pour une balle haute (`MaxJump`). Écart mesuré entre le tamis et la balle : 1 cm en moyenne.
- **Filet** : maille fine (dessin de 4,5 cm répété), bande blanche qui suit la pente du filet, poteaux sombres (`CourtBuilder.NetMesh`).
- **Après un jeu** : la pause dure 5,2 s (plan en pied sur le joueur qui fête le jeu, puis plan large qui longe la tribune debout) ; un vrai joueur la passe d'un geste, pas la démonstration. Un jeu sur deux se fête poing serré plutôt qu'en sautant.
- **Temps fort** : après un ace ou un coup gagnant au bout d'un échange d'au moins cinq frappes, au plus une fois tous les cinq points : ralenti bref (`BigPointSlowdown`), caméra basse sur le vainqueur, poing serré, visage décidé (`MatchVisuals.UpdateBigPoint`).
- **Visages** : le shader `TennisPhone/Character` déplace sourcils, yeux et bouche dans la carte du visage (lecture décalée autour de repères relevés dans cette carte, écrits en tête du shader), ferme les paupières et ouvre la bouche sur les dents. `CharacterModel.UpdateExpression` règle le tout selon l'humeur (neutre, concentré, effort, joie, déception) et fait cligner les yeux. Vérifié en gros plan dans l'éditeur pour les quatre humeurs ; de très près le visage reste doux (texture de 436 x 384 points).
- **Gazon** (`Resources/Shaders/Grass.cginc`, `Ground`, `GrassShell`) : dix couches de brins au-dessus du sol (herbe en relief qui ondule au vent), plages de teintes, usure derrière les lignes de fond, lignes peintes sur l'herbe, ombre du filet calculée. La couleur du sol est calculée une fois dans une carte (`Palette.BakeGrass`, shader `Hidden/TennisPhone/GrassBake`) ; `Palette.KeepGrass`, appelé à chaque image, la refait si la carte graphique l'a perdue ou si la taille de l'écran change. Les brins reçoivent leur lumière du code (`MatchVisuals.LightGrass` : `_GrassAmbient`, `_GrassSun`).
- **Filet** (shader `TennisPhone/Net`) : un seul maillage qui suit sa courbe ; maille dessinée par le calcul, nette de près et fondue de loin, bande blanche, lisières, sangle ; il ondule au vent et encaisse la balle (`_NetHit`).
- **Vie du décor** : drapeaux qui claquent en haut des tribunes (shader `TennisPhone/Flag`), cimes des arbres qui se balancent, éclairs d'appareils photo de loin en loin.

### Ouverture télévisée, voix, Polaris, rebonds (2026-12-23)

- **Survol d'ouverture** (`RallyController.IntroActive`, 12,2 s, `MatchVisuals.PlaceIntroShot`) : à chaque début de match, trois plans plein écran — hélicoptère qui tourne au-dessus du stade, drone au ras de la tribune de droite vers la bannière du fond, plongée par-dessus le public jusqu'à la caméra de jeu. Le match attend la fin ; un geste, le bouton du téléphone ou `Entrée` le passe (après 1,2 s). Habillage (`RallyHud.DrawIntro`) : affiche « DIGITAL OPEN » avec les noms des camps, et les trois logos partenaires. `RallyController.IntroEnabled = false` le coupe (l'essai automatique mesure les matchs sans lui, et en garde deux images : `ouverture_haut.png`, `ouverture_public.png`).
- **Commentateurs en duo** (voix ElevenLabs : « Marc », voix Arnaud, et « Sophie », voix Océane ; autres que l'arbitre) : ils se passent la parole. Un échange est une suite de répliques (`SoundPlayer.Exchanges`, noms séparés par « + ») dites l'une après l'autre : ouverture à deux voix pendant le survol, réactions aux très beaux points (ace, coup gagnant au bout de cinq frappes, longue défense, jeu gagné sur un coup gagnant), au plus une fois tous les quatre points, balle de match une fois par match, fin du match.
- **Une voix à la fois** : l'arbitre attend la fin d'un échange des commentateurs et de l'exclamation d'un joueur ; les commentateurs attendent l'exclamation ; après « Balle de match » et « Jeu, set et match », ce sont eux qui attendent l'arbitre. Quand les commentateurs réagissent à un point, le joueur ne s'exclame pas par-dessus. `SoundPlayer.VoiceLog` (instant, durée, qui, quel fichier) sert au contrôle : sur 3 min 40 de démonstration en temps réel, 28 prises de parole et aucun chevauchement. Les jingles et le public, eux, jouent dessous.
- **Voix des joueurs** (`SoundPlayer.Grunt`, `PlayerReaction`) : cri d'effort à la frappe, pas à chaque coup (jamais sous 35 % de puissance, de 12 % à 80 % des frappes ensuite, davantage quand l'échange s'allonge, rarement deux frappes de suite du même joueur), grand cri sur les frappes à fond ; exclamation de joie après un jeu, un match ou un très beau point ; dépit parfois sur une faute. Deux voix (« a » pour les personnages 0 et 3, « b » pour 1 et 2). Compteurs de contrôle : `GruntCount`, `ExclamationCount`, `CommentCount`.
- **Logo Polaris** (fourni par le joueur en petite taille, `Design/logos/polaris_*source.png`, agrandi et nettoyé par `fabrique_logos.py`) : bandeaux de côté (les trois noms tournent), pancartes du public, grande bannière en haut de chaque tribune du fond, bandeau des partenaires de l'ouverture. Panneau en dégradé bleu-violet (`SignBuilder.Polaris`). Les proportions des logos viennent de `SignBuilder.LogoAspect`, pas de l'image reçue par le jeu : Unity la ramène à des côtés en puissances de deux (le logo Polaris était élargi d'un tiers, Pierre Fabre de 20 %).
- **Rebonds** : une frappe ne monte plus au-dessus de `shotMaxApex` (2,9 m, + `liftApexBonus` pour un lift) : un geste faible ou l'ordinateur en niveau facile donnaient des chandelles de 5 à 8 m qui rebondissaient à 2,5–3,6 m ; plus aucun rebond ne dépasse 1,3 m. Le rebond d'une balle tombée de haut est amorti (`bounceRestitutionHigh`), et un joueur recule sous une balle encore haute au fond du court (`contactMaxHeight`, `contactRetreatDepth`). Équilibrage revérifié par simulation : inchangé.
- **Puissance et vitesse** (mesuré) : la vitesse de la balle suit le geste, sans hasard. Puissance = moitié pic d'accélération (12 à 45 m/s²), moitié pic de rotation (280 à 1000 °/s). À plat : 60, 65, 80, 92 et 110 km/h pour une puissance de 0, 25, 50, 75 et 100 % ; un lift retire 5 %, un slice 15 %. Seul le joueur automatique de la démonstration tire sa puissance au hasard.
- **Tête et cou des personnages** (`Design/modele/retouche.py`, à lancer entre `fabrique.py` et `variantes.py`) : les flancs (joue devant l'oreille, côtés du cou, col), où les dessins de face et de dos se recouvraient mal, sont refaits à partir des zones propres qui les encadrent ; la couture sous la mâchoire est fondue. La carte d'origine est gardée (`leo_couleurs_avant_retouche.png`). Limites qui restent : le profil du visage est plat (forme du modèle) et la texture reste pauvre de très près.
- Sons : 145 fichiers (60 nouveaux). Les phrases sont découpées aux silences ; chaque découpe a été relue par la reconnaissance vocale de Windows (`System.Speech`, approximative : elle confirme quelle phrase est dans quel fichier, pas la qualité du jeu d'acteur). Aucune oreille humaine ne les a encore jugés dans le jeu.
- **Personnage à refaire** : fait le 2026-12-23 au soir, voir ci-dessous. Meshy donnait un modèle plus fidèle mais son téléchargement est payant ; le joueur a choisi la voie gratuite.

### Personnage TRELLIS (2026-12-23, soir)

Le joueur trouvait que le visage faisait « image collée ». Le personnage est refait avec TRELLIS (licence MIT), gratuit, par l'espace Hugging Face `trellis-community/TRELLIS` et le compte gratuit du joueur (5 minutes de calcul par jour ; une génération en consomme environ 45 secondes).

- **Deux générations** (`Design/modele/trellis/trellis1.py`) : le corps entier à partir des trois vues de la planche validée, et la tête seule à partir d'un cadrage buste des mêmes vues. Sur le corps entier le visage sortait flou ; générée seule, la tête est sculptée (nez, arcades, oreilles, mèches).
- **Chaîne**, dans cet ordre, depuis `Design/modele/trellis/` : `assemble.py` (tête mise à l'échelle sur celle du corps, glissée dans le col ; le corps garde son polo et son col, dont le bord est rabattu sur le cou ; creux des cheveux comblés), `visage.py` (les faces du visage sont déroulées dans une carte à part), `texture.py` (teintes recalées sur le dessin, yeux, sourcils et bouche repris du dessin dans la carte du visage, image finale de 3072 x 1936 : corps, tête, et la carte du visage dessous), `exporte.py <Resources/Models>` (squelette de 13 os et poids, mêmes noms d'articulations qu'avant ; écrit `leo_maillage.bytes`, `leo_squelette.json`, `leo_couleurs.bytes`), `variantes.py <Resources/Models>` (les quatre autres carnations).
- **Format** : `leo_maillage.bytes` porte en plus une couleur par sommet. Rouge = 1 : le tissu blanc peut prendre la couleur de l'équipe ; 0 sur le visage (blanc des yeux) et les chaussures. `CharacterMesh` la lit si elle est là.
- **Mesuré** : 25 141 sommets, 38 511 triangles (l'ancien : 26 469 sommets, 45 998 triangles). Essai automatique de l'exécutable : 81, 71 et 61 images par seconde en simple, duel et double (72, 63 et 59 avant), une seule passe. 104 tests sur 104.
- **Limites connues** : corps plus mince que le dessin validé, col sans liserés blancs et fermé haut, chaussures simplifiées, visage doux de très près ; variantes « b » et « d » au visage un peu pâle sous les projecteurs ; un petit creux reste visible au sommet du crâne. Pour aller plus loin sans payer : régénérer bras, jambes et chaussures à part, comme la tête. Pour la fidélité de Meshy : `meshy/v7.5/multi-image-to-3d` sur fal.ai, à l'usage.
- Images : `Design/propositions/D_trellis_personnage.png` (comparaison avec Meshy), `Design/captures/personnage_trellis_en_jeu.png` (dans le jeu).

### Touches

- **Accueil** : `1`, `2`, `4` ou flèches : nombre de joueurs. `J` : nombre de jeux gagnants (1, 2, 3, 6). `D` : niveau de l'ordinateur. `Q` (ou `I`) : montrer ou ranger les codes QR. `A` : adresse réseau suivante (si le PC en a plusieurs). `Entrée` ou `Espace` : jouer. `Échap` maintenu une seconde : quitter le jeu (exécutable seulement).
- **Match** (le clavier et la souris jouent la place 1) : clic gauche : coup droit. Clic droit : revers. Flèche haut : lancer la balle de service (ou lift si maintenue pendant un clic). Flèche bas maintenue : slice. `R` : recentrer la raquette. `D` : niveau de l'ordinateur. `T` : démonstration (le jeu joue à la place des joueurs, toutes les places sont prises). `P` : pause. `Échap` : pause, puis accueil. `Entrée` : passer l'annonce en cours.
- **Résultats** : `Entrée` : rejouer. `Échap` ou `M` : accueil.

### Téléphones

- La page manette (`Resources/controller.html`) demande un prénom, puis prend une place. Elle garde un identifiant dans le téléphone : s'il se reconnecte, il retrouve sa place.
- **Règle des places** (`Net/SeatBook.cs`, testée seule) : un téléphone retrouve sa place par son identifiant ou, s'il en a changé (second onglet, navigation privée), par son adresse sur le réseau quand l'ancien onglet ne dit plus rien. Une place vide reste réservée à son joueur 4 s à l'accueil et 20 s pendant un match, puis elle se libère. À l'accueil, les téléphones se resserrent vers la place 1 (`PhoneServer.CompactSeats` : le téléphone est déconnecté, sa page revient dans la seconde et prend la place libre). Raison : en partie à 1 joueur, seule la place 1 joue ; le 2026-12-20, l'iPhone du joueur, connecté deux fois avec deux identifiants, s'est retrouvé « joueur 2 » et ne commandait plus rien.
- Téléphone vers jeu : `j,<identifiant>`, `h,<navigateur>`, `m,…` (capteurs), `p,` et `s,` (horloge), `b,<action>`. Actions : `name:<prénom>`, `skin:<rang>`, `mode1`, `mode2`, `mode4`, `games` (longueur du match, à l'accueil), `qr` (montrer les codes QR sur la télé, bouton « Inviter »), `start`, `toss`, `recenter`, `hand`, `pause`, `level`, `skip`, `restart`, `menu`.
- Jeu vers téléphone : `a,<place>` (-1 : partie complète), `sk|…` (les personnages), `st|…` (état : écran, nombre de joueurs, place, camp, phase, service, score, noms, main, personnage, jeux gagnants), `o|…` (annonces propres à ce joueur), `v,<ms>` (vibration), `q,…`.
- Les boutons qui comptent (jouer, rejouer, petits boutons) demandent un appui maintenu, pour ne rien déclencher pendant un swing.

### Connexion des téléphones

- Unity sert la page manette en HTTPS sur le port 8443 et la page de préparation du téléphone (certificat) en HTTP sur le port 8081.
- Chaque iPhone doit installer et approuver une fois le certificat du jeu (petit code QR de l'accueil). Android : rien à installer, accepter l'avertissement du navigateur (non essayé sur un vrai téléphone).
- Le pare-feu Windows doit autoriser le programme (éditeur Unity ou `DigitalOpen.exe`) sur le type de réseau utilisé. Un partage de connexion d'iPhone est souvent classé « public » par Windows. Au premier lancement, Windows ouvre une fenêtre « Sécurité Windows » : cliquer sur « Autoriser ». Si elle est fermée sans autoriser, Windows bloque le programme sans plus rien demander : l'autoriser à la main dans Sécurité Windows > Pare-feu > Autoriser une application via le pare-feu (cases Privé et Public).
- Le PC et les téléphones doivent être sur le même réseau, et ce réseau doit laisser les appareils se parler : un Wi-Fi d'entreprise l'interdit souvent. Deux réseaux conviennent, et leur adresse est proposée en premier (`Net/LanAddress.cs`) : le Wi-Fi que le PC crée lui-même (Paramètres de Windows > Réseau et Internet > Point d'accès sans fil mobile ; adresse 192.168.137.1, jusqu'à 8 appareils, le PC devant rester connecté à un Wi-Fi ou à un câble ; Windows l'éteint tout seul quand aucun appareil n'y est connecté, sauf si l'économie d'énergie de cette page est coupée), puis le partage de connexion d'un iPhone (172.20.10.x). Constaté le 2026-12-20 : le Wi-Fi d'une résidence a bloqué le téléphone (« connexion au serveur impossible ») alors que le jeu et le pare-feu étaient en ordre.
- **Le jeu allume lui-même le Wi-Fi du PC** (`Net/AccessPoint.cs`) : au lancement de l'exécutable et à chaque ouverture du panneau « Inviter » (Windows l'éteint quand personne n'y est connecté), il demande à Windows, par PowerShell et dans un fil à part, d'allumer le point d'accès sans fil mobile, puis lit son nom et son mot de passe pour le code QR du Wi-Fi (format `WIFI:T:WPA;S:…;P:…;;`). Si les adresses du PC changent, le serveur des téléphones repart, l'adresse de ce Wi-Fi en tête (`PhoneLink.OnAccessPointRead`). Dans l'éditeur, le point d'accès est seulement lu, jamais allumé. Option `-sans-wifi` de l'exécutable : le jeu n'y touche pas. Si Windows refuse (PC connecté à aucun réseau), le panneau garde ses deux codes. Le mot de passe du Wi-Fi n'est ni écrit dans le journal ni enregistré ; une capture d'écran du panneau le contient (dans le code QR) : ne pas la versionner.
- Le certificat serveur est régénéré tout seul quand l'adresse IP du PC change ; l'autorité installée sur les téléphones reste valable.
- Les certificats sont fabriqués avec OpenSSL, celui de Git for Windows (`CertificateManager.FindOpenSsl`). Sur un PC sans Git for Windows, le jeu affiche « OpenSSL est introuvable » et les téléphones ne peuvent pas se connecter : installer Git for Windows. Copier `Certs` d'un autre PC ne suffit pas, car le certificat serveur doit être refait pour l'adresse du nouveau PC.

### Exécutable pour la télé

- Menu `TennisPhone > Construire le jeu pour la tele` (`Editor/BuildTool.cs`) : construit `Build/DigitalOpen/DigitalOpen.exe` (Windows, plein écran) et copie `Certs` à côté, pour que les téléphones déjà préparés restent valables. `Build/` n'est pas versionné : il contient des clés privées.
- `DigitalOpen - public leger.bat`, à côté du jeu (écrit par `BuildTool`) : lance le même jeu avec l'option `-public-leger`, le public en silhouettes plates, si le jeu saccade sur la télé.
- `DigitalOpen.exe -essai <dossier>` : essai automatique (`Game/Launch.cs`). Le jeu joue seul l'accueil et un match dans chaque mode, enregistre une image de chacun, une image de contrôle de la carte du gazon (`carte_gazon.png`) et un compte rendu, puis se ferme ; les téléphones restent coupés. Regarder les images, pas seulement le rythme : un shader peut rendre juste dans l'éditeur et faux dans l'exécutable (le gazon est sorti à moitié noir le 2026-12-20, voir « Gazon »).
- Les matériaux sont créés par le code : trois matériaux modèles (`Config/Mat.mat`, `Lumineux.mat`, `Voile.mat`), référencés par la scène, gardent leurs shaders dans l'exécutable. La brume est allumée par le code : la construction garde ses variantes (réglage posé par `BuildTool`).

### Outils

- 104 tests EditMode dans `Assets/TennisPhone/Tests/EditMode` (détecteur, physique, frappe, IA, score, lancer, moteur de match dans les trois modes, suivi webcam, phrases de l'arbitre, relecture des codes QR à toutes les tailles, code du Wi-Fi, règle des places).
- Menu `TennisPhone > Simuler des sets (equilibrage)` : tableau des sets simulés, dans la console.
- Menu `TennisPhone > Simuler les frappes de l'adversaire` : taux de fautes de l'IA par niveau.
- Menu `TennisPhone > Capture d'ecran du jeu` : image de la fenêtre Game dans `Temp/Captures`.
- `Recordings/` (non versionné) contient les enregistrements de capteurs ; `SwingReplay` les rejoue dans le détecteur.

### Ce qui a été vérifié, et comment

- Les trois modes, l'accueil, la pause, les annonces, le plan sur le public et les résultats : captures d'écran du jeu en démonstration, dans l'éditeur et dans l'exécutable (rythme mesuré : voir « Fluidité »).
- L'exécutable lancé normalement : il sert la manette et le certificat (même autorité que l'éditeur), et deux faux téléphones y ont joué un duel. Ces faux téléphones tournaient sur le PC lui-même.
- Un vrai iPhone sur l'exécutable (2026-12-20) : le joueur a connecté son iPhone par le Wi-Fi créé par le PC (point d'accès sans fil mobile, adresse 192.168.137.1 choisie avec la touche `A`) et rapporte que tout fonctionne. Un seul téléphone ; l'essai n'a pas été observé depuis le PC.
- Wi-Fi du PC et places, dans l'exécutable (2026-12-20) : lancé Wi-Fi éteint, le jeu l'allume, relance son serveur sur 192.168.137.1 et refait son certificat ; deux connexions du même appareil avec deux identifiants prennent toutes deux la place 1 ; un téléphone arrivé juste après le départ du joueur 1 passe de la place 2 à la place 1 en cinq secondes ; un faux téléphone joue ensuite un simple. Fait avec de faux téléphones lancés sur le PC.
- Le journal du jeu lancé par le joueur (`%USERPROFILE%\AppData\LocalLow\DefaultCompany\Digital Open\Player.log`) ne se lit pas depuis les outils de la session, qui n'en voient que leur copie privée : le lire depuis le terminal du joueur.
- Quatre téléphones : de faux téléphones (WebSocket) qui prennent une place, choisissent le mode, lancent la partie et rejouent de vrais gestes enregistrés sur l'iPhone. Places, prénoms, services, annonces par équipe et vibrations arrivent.
- Jamais essayé avec de vraies personnes : la sensation de la difficulté, les volumes des sons, plusieurs vrais téléphones à la fois, un téléphone Android.

### Reste à faire

- Jouer avec de vrais joueurs et ajuster la difficulté (`GameplayConfig` : niveaux de l'ordinateur, `timingWindow`, `fastBallWindowFactor`).
- Vérifier les revers liftés et slicés : aucune mesure réelle, le réglage est le miroir du coup droit.
- Écouter les sons en jeu et régler leurs volumes (`SoundPlayer`) : les 85 enregistrements sont chargés et leurs niveaux mesurés, mais personne ne les a encore écoutés dans le jeu ; les phrases de l'arbitre n'ont pas été réécoutées une à une.
- Personnages : cinq variantes du même homme ; pas de joueuse. Corps moins fidèle au dessin validé que la tête (voir « Personnage TRELLIS », limites connues).
- Public : des corps simples habillés d'une image (buste, tête, bras), pas des personnages modelés ; de près, on voit encore l'image.
- Manette (`Resources/controller.html`, refaite le 2026-12-20) : essayée dans Chrome avec un faux jeu, pas sur un vrai iPhone.
- Match en plusieurs sets, choix de l'ambiance (jour ou soir) depuis l'accueil.
