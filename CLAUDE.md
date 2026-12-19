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
- **Public** : bandeaux et pancartes « Deloitte Digital », exclamations sur les gros points, plan de coupe sur la tribune après un jeu gagné. Tout se passe d'un geste ou d'un bouton.
- **Déplacement par webcam** : retiré du match (une webcam ne suit pas plusieurs joueurs devant une télé). Le code reste dans le projet (`WebcamTracker`, `BodyTracker`, `WebcamHud`), plus rien ne l'allume.
- Aucune comparaison avec d'autres jeux : le style, le stade et les personnages sont originaux.

## État du projet (2026-12-19)

Le jeu complet se joue dans `Assets/TennisPhone/Scenes/Court.unity`, ou avec l'exécutable `Build/DigitalOpen/DigitalOpen.exe`. Son nom à l'écran : « Digital Open ».

### Déroulé d'une partie

- **Accueil** (`GameScreen.Menu`) : trois cartes (1, 2, 4 joueurs), les quatre places, le niveau de l'ordinateur, le bouton « Jouer », et deux codes QR : le grand ouvre la manette, le petit (« 1re fois ? ») prépare un téléphone qui n'a jamais joué. Un match de démonstration tourne derrière.
- **Match** (`GameScreen.Match`) : un set, premier à `gamesToWinSet` jeux (3). Service à tour de rôle ; en double, chaque joueur sert un jeu sur quatre.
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

- **Deux ambiances**, champ `Ambiance` du composant `MatchVisuals` (objet `Jeu`) : `Soir` (par défaut : le même stade en bois plein de monde, de nuit, sous quatre mâts de projecteurs, guirlandes d'ampoules blanc chaud, gazon rayé ; c'est la proposition validée par le joueur, `Design/propositions/B_stylise_stade.png`) et `Jour` (ciel bleu, lampions de couleur). Champ `Surface` : `Gazon` ou `Sarcelle`. `Palette.Evening` dit aux autres scripts quelle ambiance est en cours.
- Couleurs et matériaux partagés : `Scripts/Art/Palette.cs`. Lumière et brume : `Atmosphere.cs`. Décor : `Court/DecorBuilder.cs`. Panneaux à texte : `Court/SignBuilder.cs`. Personnages : `Player/CharacterModel.cs`. Effets de frappe : `Game/HitEffects.cs`. HUD : `UI/HudSkin.cs` et `DebugUI/RallyHud.cs`.
- **Public** (`Court/CrowdMesh.cs`) : les spectateurs d'une tribune sont fusionnés en quelques maillages colorés par sommet (shader `Resources/Shaders/VertexColor`). Chaque groupe saute d'un bloc ; un second maillage, montré seulement sur les gros points, porte les bras levés et les bouches ouvertes.
- **Plan sur le public** : après un jeu gagné, la caméra montre la tribune de droite (celle que le soleil éclaire) pendant le reste de la pause, avec confettis. En écran scindé, chaque moitié regarde son bout du court. Un swing ou le bouton du téléphone le passe.
- Sons : les frappes (plate ×2, liftée, slicée), le rebond, le filet, le geste dans le vide et les deux applaudissements sont des enregistrements produits avec ElevenLabs (effets sonores), dans `Resources/Audio/*.mp3`. `SoundPlayer.Recorded` les charge, retire le silence du début et les met au même niveau ; si un fichier manque, le son fabriqué par le code (`Audio/SoundSynth.cs`) le remplace. Les jingles (point, jeu, set, lancer, faute) restent fabriqués par le code.
- Police du HUD : celle d'Unity par défaut. Si des fichiers `Baloo2-Medium`, `Baloo2-SemiBold` et `Baloo2-ExtraBold` sont posés dans `Assets/TennisPhone/Resources/Fonts/`, ils sont utilisés.
- Aucun personnage, décor, logo ou interface d'un jeu existant : les personnages et le stade sont des dessins originaux. « Deloitte Digital » est écrit en texte, sans logo.

### Personnage modélisé, contact raquette-balle, filet (2026-12-19, soir)

- **Personnage** : la planche validée (`Design/propositions/B_stylise_personnage.png`) a donné une forme 3D par un service d'image vers 3D (démonstration en ligne de Hunyuan3D-2mv, forme seule, sans couleurs). `Design/modele/fabrique.py` fait le reste : nettoyage, allègement (23 000 sommets), alignement des dessins sur la forme, couleurs projetées (face, dos, et une carte de la tête déroulée autour de son axe où face, profil et dos sont fondus, sans couture), squelette de 13 os, poids, export dans `Resources/Models/leo_*`. `Player/CharacterMesh.cs` le charge ; `CharacterModel.BuildFromModel` l'anime avec les mêmes poses que l'ancien personnage en formes simples. Shader `Resources/Shaders/Character` : les tissus blancs (polo, bandeau, chaussettes) prennent la couleur de l'équipe (`_Team`).
- Limites : pas de visage animé (les émotions passent par le corps), les zones que les dessins ne montrent pas (dessous des bras, mains) sont approximatives, les 12 skins utilisent ce même modèle (`Skin.Model = "leo"`). La licence de Hunyuan3D exclut l'Union européenne : convenable pour une démonstration interne, à refaire avec un outil sous licence claire avant toute diffusion.
- **Raquette** : quand un geste touche la balle, la raquette est posée sur la balle à l'instant de la frappe (`MatchVisuals.PoseRacket`), puis accompagne. Le joueur prépare son geste quand la balle arrive, fait une fente si elle est hors de portée du bras (`MaxLunge`) et saute pour une balle haute (`MaxJump`). Écart mesuré entre le tamis et la balle à l'impact : 1 cm en moyenne (`MatchVisuals.ContactGapSum / ContactSamples`).
- **Filet** : maille fine (dessin de 4,5 cm répété), bande blanche, poteaux sombres (`CourtBuilder.NetMesh`).
- **Public** : silhouettes aux proportions humaines, bras au repos remplacés par les bras levés sur les gros points ; le soir, onze places sur douze sont occupées.
- **Fluidité** : la lumière d'appoint est calculée par sommet (`LightRenderMode.ForceVertex`) ; sinon toute la scène est redessinée une fois de plus par vue. Essai automatique de l'exécutable : 60, 60 et 59 images par seconde (simple, duel, double) en 1080p.

### Touches

- **Accueil** : `1`, `2`, `4` ou flèches : nombre de joueurs. `D` : niveau de l'ordinateur. `A` : adresse réseau suivante (si le PC en a plusieurs). `Entrée` ou `Espace` : jouer. `Échap` maintenu une seconde : quitter le jeu (exécutable seulement).
- **Match** (le clavier et la souris jouent la place 1) : clic gauche : coup droit. Clic droit : revers. Flèche haut : lancer la balle de service (ou lift si maintenue pendant un clic). Flèche bas maintenue : slice. `R` : recentrer la raquette. `D` : niveau de l'ordinateur. `T` : démonstration (le jeu joue à la place des joueurs, toutes les places sont prises). `P` : pause. `Échap` : pause, puis accueil. `Entrée` : passer l'annonce en cours.
- **Résultats** : `Entrée` : rejouer. `Échap` ou `M` : accueil.

### Téléphones

- La page manette (`Resources/controller.html`) demande un prénom, puis prend une place. Elle garde un identifiant dans le téléphone : s'il se reconnecte, il retrouve sa place.
- Téléphone vers jeu : `j,<identifiant>`, `h,<navigateur>`, `m,…` (capteurs), `p,` et `s,` (horloge), `b,<action>`. Actions : `name:<prénom>`, `mode1`, `mode2`, `mode4`, `start`, `toss`, `recenter`, `hand`, `pause`, `level`, `skip`, `restart`, `menu`.
- Jeu vers téléphone : `a,<place>` (-1 : partie complète), `st|…` (état : écran, nombre de joueurs, place, camp, phase, service, score, noms, main), `o|…` (annonces propres à ce joueur), `v,<ms>` (vibration), `q,…`.
- Les boutons qui comptent (jouer, rejouer, petits boutons) demandent un appui maintenu, pour ne rien déclencher pendant un swing.

### Connexion des téléphones

- Unity sert la page manette en HTTPS sur le port 8443 et la page de préparation du téléphone (certificat) en HTTP sur le port 8081.
- Chaque iPhone doit installer et approuver une fois le certificat du jeu (petit code QR de l'accueil). Android : rien à installer, accepter l'avertissement du navigateur (non essayé sur un vrai téléphone).
- Le pare-feu Windows doit autoriser le programme (éditeur Unity ou `DigitalOpen.exe`) sur le type de réseau utilisé. Un partage de connexion d'iPhone est souvent classé « public » par Windows. Au premier lancement, Windows ouvre une fenêtre « Sécurité Windows » : cliquer sur « Autoriser ». Si elle est fermée sans autoriser, Windows bloque le programme sans plus rien demander : l'autoriser à la main dans Sécurité Windows > Pare-feu > Autoriser une application via le pare-feu (cases Privé et Public).
- Le PC et les téléphones doivent être sur le même réseau, et ce réseau doit laisser les appareils se parler : un Wi-Fi d'entreprise l'interdit souvent. Le partage de connexion d'un iPhone convient ; son adresse (172.20.10.x) est proposée en premier (`Net/LanAddress.cs`).
- Le certificat serveur est régénéré tout seul quand l'adresse IP du PC change ; l'autorité installée sur les téléphones reste valable.

### Exécutable pour la télé

- Menu `TennisPhone > Construire le jeu pour la tele` (`Editor/BuildTool.cs`) : construit `Build/DigitalOpen/DigitalOpen.exe` (Windows, plein écran) et copie `Certs` à côté, pour que les téléphones déjà préparés restent valables. `Build/` n'est pas versionné : il contient des clés privées.
- `DigitalOpen.exe -essai <dossier>` : essai automatique (`Game/Launch.cs`). Le jeu joue seul l'accueil et un match dans chaque mode, enregistre une image de chacun et un compte rendu, puis se ferme ; les téléphones restent coupés.
- Les matériaux sont créés par le code : trois matériaux modèles (`Config/Mat.mat`, `Lumineux.mat`, `Voile.mat`), référencés par la scène, gardent leurs shaders dans l'exécutable. La brume est allumée par le code : la construction garde ses variantes (réglage posé par `BuildTool`).

### Outils

- 80 tests EditMode dans `Assets/TennisPhone/Tests/EditMode` (détecteur, physique, frappe, IA, score, lancer, moteur de match dans les trois modes, suivi webcam).
- Menu `TennisPhone > Simuler des sets (equilibrage)` : tableau des sets simulés, dans la console.
- Menu `TennisPhone > Simuler les frappes de l'adversaire` : taux de fautes de l'IA par niveau.
- Menu `TennisPhone > Capture d'ecran du jeu` : image de la fenêtre Game dans `Temp/Captures`.
- `Recordings/` (non versionné) contient les enregistrements de capteurs ; `SwingReplay` les rejoue dans le détecteur.

### Ce qui a été vérifié, et comment

- Les trois modes, l'accueil, la pause, les annonces, le plan sur le public et les résultats : captures d'écran du jeu en démonstration, dans l'éditeur et dans l'exécutable (60 images par seconde en 1080p).
- L'exécutable lancé normalement : il sert la manette et le certificat (même autorité que l'éditeur), et deux faux téléphones y ont joué un duel. Essayé depuis le PC lui-même, pas depuis un vrai téléphone.
- Quatre téléphones : de faux téléphones (WebSocket) qui prennent une place, choisissent le mode, lancent la partie et rejouent de vrais gestes enregistrés sur l'iPhone. Places, prénoms, services, annonces par équipe et vibrations arrivent.
- Jamais essayé avec de vraies personnes : la sensation de la difficulté, les volumes des sons, plusieurs vrais téléphones à la fois, un téléphone Android.

### Reste à faire

- Jouer avec de vrais joueurs et ajuster la difficulté (`GameplayConfig` : niveaux de l'ordinateur, `timingWindow`, `fastBallWindowFactor`).
- Vérifier les revers liftés et slicés : aucune mesure réelle, le réglage est le miroir du coup droit.
- Écouter les sons en jeu et régler leurs volumes (`SoundPlayer`) : les enregistrements ElevenLabs sont chargés (9 sur 9), mais personne ne les a encore écoutés dans le jeu.
- Personnages : les 12 skins montrent le même personnage modélisé ; il reste à en faire des variantes (peau, cheveux, tenue) et un visage animé.
- Match en plusieurs sets, choix de l'ambiance (jour ou soir) depuis l'accueil.
