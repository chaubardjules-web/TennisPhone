using System.Collections.Generic;
using UnityEngine;

namespace TennisPhone
{
    /// <summary>
    /// Joue les sons du jeu. Abonné aux événements de RallyController : frappe, rebond, filet, geste
    /// dans le vide, lancer, faute, fin de point, de jeu et de set, changement d'écran.
    /// Les sons sont des enregistrements du dossier Resources/Audio, en plusieurs prises ; ceux que
    /// fabrique SoundSynth ne servent que si un fichier manque. L'arbitre annonce le score, le public
    /// réagit, une musique accompagne l'accueil et les résultats.
    /// </summary>
    [RequireComponent(typeof(RallyController))]
    public sealed class SoundPlayer : MonoBehaviour
    {
        const int SourceCount = 6;

        // Le son du jeu ou du set attend la fin de l'annonce du point.
        const float FollowUpDelay = 1.1f;

        struct Scheduled
        {
            public float Time;
            public AudioClip Clip;
            public float Volume;
        }

        [Tooltip("Volume général des sons du match.")]
        [Range(0f, 1f)] [SerializeField] float volume = 0.8f;

        RallyController rally;
        GameplayConfig config;
        AudioSource[] sources;
        int nextSource;
        readonly List<Scheduled> scheduled = new List<Scheduled>();

        // Plusieurs prises de chaque bruit : une au hasard à chaque fois, jamais deux fois la même de suite.
        AudioClip[] hitFlat;
        AudioClip[] hitLift;
        AudioClip[] hitSlice;
        AudioClip[] serve;
        AudioClip[] bounce;
        AudioClip[] net;
        AudioClip[] netCord;
        AudioClip[] whiff;
        AudioClip[] toss;
        AudioClip[] crowdSmall;
        AudioClip[] crowdBig;
        AudioClip[] crowdOoh;
        AudioClip[] crowdAah;

        // Voix des joueurs : cris d'effort, joie, dépit. Deux voix (« a » et « b ») pour distinguer les joueurs.
        readonly AudioClip[][] grunts = new AudioClip[2][];
        readonly AudioClip[][] cheers = new AudioClip[2][];
        readonly AudioClip[][] groans = new AudioClip[2][];
        AudioClip[] bigGrunts;

        // Commentateurs de télévision : Marc et Sophie se passent la parole. Chaque échange est une suite de
        // répliques dites l'une après l'autre.
        AudioClip[][] commentIntro;
        AudioClip[][] commentPoint;
        AudioClip[][] commentAce;
        AudioClip[][] commentGame;
        AudioClip[][] commentMatchPoint;
        AudioClip[][] commentEnd;
        AudioClip[][] commentDefence;
        AudioClip fault;
        AudioClip pointWon;
        AudioClip pointLost;
        AudioClip gameWon;
        AudioClip gameLost;
        AudioClip menuMusic;
        AudioClip victoryMusic;
        AudioClip defeatMusic;

        /// <summary>Les phrases de l'arbitre, par nom de fichier.</summary>
        readonly Dictionary<string, AudioClip> voice = new Dictionary<string, AudioClip>();

        /// <summary>Dernière prise jouée de chaque bruit.</summary>
        readonly Dictionary<AudioClip[], int> lastPick = new Dictionary<AudioClip[], int>();

        /// <summary>Nombre de sons joués depuis le lancement (contrôle).</summary>
        public int PlayedCount { get; private set; }

        void Awake()
        {
            rally = GetComponent<RallyController>();
            config = GetComponent<RacketInput>().Config;

            sources = new AudioSource[SourceCount];
            for (int i = 0; i < SourceCount; i++)
            {
                AudioSource source = gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                sources[i] = source;
            }

            // Sons fabriqués par le code : ils ne servent que si un enregistrement manque.
            // Toujours dans le même ordre : le bruit, tiré d'une graine fixe, donne les mêmes sons.
            SoundSynth.ResetNoise();
            AudioClip synthFlat = SoundSynth.HitFlat();
            AudioClip synthLift = SoundSynth.HitLift();
            AudioClip synthSlice = SoundSynth.HitSlice();
            AudioClip synthBounce = SoundSynth.Bounce();
            AudioClip synthNet = SoundSynth.Net();
            AudioClip synthCord = SoundSynth.NetCord();
            AudioClip synthWhiff = SoundSynth.Whiff();
            AudioClip synthToss = SoundSynth.Toss();
            AudioClip synthFault = SoundSynth.Fault();
            AudioClip synthPointWon = SoundSynth.PointWon();
            AudioClip synthPointLost = SoundSynth.PointLost();
            AudioClip synthGameWon = SoundSynth.GameWon();
            AudioClip synthGameLost = SoundSynth.GameLost();
            AudioClip synthSmall = SoundSynth.Crowd(2.4f, 0.45f);
            AudioClip synthBig = SoundSynth.Crowd(4.6f, 1f);

            // Enregistrements (Resources/Audio).
            hitFlat = Takes("frappe_plate", 4, synthFlat, true);
            hitLift = Takes("frappe_lift", 3, synthLift, true);
            hitSlice = Takes("frappe_slice", 3, synthSlice, true);
            serve = Takes("service", 3, hitFlat[0], true);
            bounce = Takes("rebond", 4, synthBounce, true);
            net = Takes("filet", 2, synthNet, true);
            netCord = Takes("bande", 2, synthCord, true);
            whiff = Takes("dans_le_vide", 2, synthWhiff, true);
            toss = Takes("lancer", 2, synthToss, true);
            crowdSmall = Takes("public_petit", 2, synthSmall, false);
            crowdBig = Takes("public_grand", 3, synthBig, false);
            crowdOoh = Takes("public_oh", 2, null, false);
            crowdAah = Takes("public_ah", 2, null, false);
            for (int v = 0; v < 2; v++)
            {
                string letter = v == 0 ? "a" : "b";
                grunts[v] = Takes("cri_" + letter, 4, null, true);
                cheers[v] = Takes("joueur_" + letter + "_joie", 4, null, true);
                groans[v] = Takes("joueur_" + letter + "_depit", 2, null, true);
            }

            bigGrunts = Takes("cri_fort", 4, null, true);
            // Les échanges des commentateurs : une réplique seule, ou l'un lance et l'autre répond.
            // L'ouverture se fait à deux voix ; les ouvertures à une voix ne servent que si les duos manquent.
            commentIntro = Exchanges("duo_1a+duo_1b", "duo_2a+duo_2b", "duo_3a+duo_3b");
            if (commentIntro.Length == 0)
            {
                commentIntro = Exchanges("commentaire_ouverture_1", "commentaire_ouverture_2", "commentaire_ouverture_3");
            }
            commentPoint = Exchanges("commentaire_point_1+sophie_coup", "sophie_magnifique+marc_tout_a_fait",
                "commentaire_point_3+sophie_public", "marc_avis+sophie_execute", "commentaire_point_2",
                "commentaire_point_4", "commentaire_point_5", "sophie_coup");
            commentAce = Exchanges("commentaire_ace_1+sophie_relanceur", "sophie_ace+marc_service", "commentaire_ace_2", "sophie_ace");
            commentGame = Exchanges("marc_jeu+sophie_jeu", "commentaire_jeu", "sophie_jeu");
            commentMatchPoint = Exchanges("sophie_balle_de_match+marc_souffle", "commentaire_balle_de_match");
            commentEnd = Exchanges("commentaire_fin_1+sophie_bravo+marc_merci", "commentaire_fin_2+sophie_bravo");
            commentDefence = Exchanges("commentaire_defense+sophie_public", "commentaire_defense");
            pointWon = Recorded("point_gagne", synthPointWon, true);
            pointLost = Recorded("point_perdu", synthPointLost, true);
            gameWon = Recorded("jeu_gagne", synthGameWon, true);
            gameLost = Recorded("jeu_perdu", synthGameLost, true);

            // La voix de l'arbitre : fautes, score après chaque point, jeux, fin du match.
            foreach (string name in VoiceNames())
            {
                AudioClip clip = Recorded(name, null, true);
                if (clip != null)
                {
                    voice[name] = clip;
                }
            }

            fault = voice.TryGetValue("arbitre_faute", out AudioClip spoken) ? spoken : synthFault;

            // Musiques : jouées telles quelles, sur leur propre source.
            menuMusic = Music("musique_accueil");
            victoryMusic = Music("musique_victoire");
            defeatMusic = Music("musique_defaite");
            crowdSource = NewSource();
            reactionSource = NewSource();
            umpireSource = NewSource();
            musicSource = NewSource();

            // Murmure du stade, en boucle sous tout le reste : deux lectures à des vitesses un peu
            // différentes, pour que la boucle (19 secondes) ne s'entende pas se répéter.
            AudioClip murmur = Looped("ambiance");
            if (murmur != null)
            {
                ambience = new AudioSource[2];
                for (int i = 0; i < ambience.Length; i++)
                {
                    AudioSource source = gameObject.AddComponent<AudioSource>();
                    source.clip = murmur;
                    source.loop = true;
                    source.playOnAwake = false;
                    source.spatialBlend = 0f;
                    source.pitch = i == 0 ? 0.93f : 1.08f;
                    source.panStereo = i == 0 ? -0.35f : 0.35f;
                    source.volume = 0f;
                    source.time = i * 0.7f;
                    source.Play();
                    ambience[i] = source;
                }
            }
        }

        AudioSource[] ambience;

        /// <summary>Force du murmure du stade pendant un match, avant le volume général.</summary>
        const float AmbienceLevel = 0.2f;

        /// <summary>
        /// Son enregistré préparé pour tourner en boucle : silences des bouts retirés, fin fondue
        /// dans le début. Renvoie null s'il manque.
        /// </summary>
        AudioClip Looped(string name)
        {
            AudioClip clip = Resources.Load<AudioClip>("Audio/" + name);
            if (clip == null)
            {
                return null;
            }

            RecordedCount++;
            if (clip.loadState != AudioDataLoadState.Loaded)
            {
                clip.LoadAudioData();
            }

            int channels = clip.channels;
            var data = new float[clip.samples * channels];
            if (!clip.GetData(data, 0))
            {
                return clip;
            }

            float peak = 0f;
            foreach (float sample in data)
            {
                peak = Mathf.Max(peak, Mathf.Abs(sample));
            }

            if (peak < 1e-4f)
            {
                return null;
            }

            // Bouts presque muets (remplissage du fichier compressé).
            float threshold = peak * 0.03f;
            int first = 0;
            int last = clip.samples - 1;
            while (first < last && Mathf.Abs(data[first * channels]) < threshold)
            {
                first++;
            }

            while (last > first && Mathf.Abs(data[last * channels]) < threshold)
            {
                last--;
            }

            int frames = last - first + 1;
            int blend = Mathf.Min(frames / 4, clip.frequency / 5);
            int length = frames - blend;
            var looped = new float[length * channels];
            float gain = 0.8f / peak;
            for (int frame = 0; frame < length; frame++)
            {
                for (int c = 0; c < channels; c++)
                {
                    float value = data[(first + frame) * channels + c];
                    if (frame < blend)
                    {
                        // Le début reprend la fin : la boucle se referme sans à-coup.
                        float t = frame / (float)blend;
                        float tail = data[(first + length + frame) * channels + c];
                        value = value * Mathf.Sin(t * Mathf.PI * 0.5f) + tail * Mathf.Cos(t * Mathf.PI * 0.5f);
                    }

                    looped[frame * channels + c] = value * gain;
                }
            }

            AudioClip result = AudioClip.Create(name, length, channels, clip.frequency, false);
            result.SetData(looped, 0);
            return result;
        }

        /// <summary>Nombre de sons enregistrés trouvés au lancement (contrôle).</summary>
        public int RecordedCount { get; private set; }

        /// <summary>
        /// Son enregistré du dossier Resources/Audio, mis au même niveau que les autres. Pour un son
        /// bref, le silence du début est retiré : il doit partir à l'instant de la frappe.
        /// </summary>
        AudioClip Recorded(string name, AudioClip fallback, bool trim)
        {
            AudioClip clip = Resources.Load<AudioClip>("Audio/" + name);
            if (clip == null)
            {
                return fallback;
            }

            RecordedCount++;
            var data = new float[clip.samples * clip.channels];
            if (clip.loadState != AudioDataLoadState.Loaded)
            {
                clip.LoadAudioData();
            }

            if (!clip.GetData(data, 0))
            {
                return clip;
            }

            float peak = 0f;
            foreach (float sample in data)
            {
                peak = Mathf.Max(peak, Mathf.Abs(sample));
            }

            if (peak < 1e-4f)
            {
                return fallback;
            }

            int channels = clip.channels;
            int first = 0;
            if (trim)
            {
                float threshold = peak * 0.08f;
                while (first < data.Length && Mathf.Abs(data[first]) < threshold)
                {
                    first++;
                }

                // Deux millisecondes d'élan avant l'attaque, sur une frontière d'échantillon.
                first = Mathf.Max(0, first / channels - clip.frequency / 500) * channels;
            }

            int frames = (data.Length - first) / channels;
            var trimmed = new float[frames * channels];
            float gain = 0.9f / peak;
            int fade = Mathf.Min(frames, clip.frequency / 50);
            for (int frame = 0; frame < frames; frame++)
            {
                float envelope = Mathf.Clamp01((frames - 1 - frame) / (float)fade);
                for (int c = 0; c < channels; c++)
                {
                    trimmed[frame * channels + c] = data[first + frame * channels + c] * gain * envelope;
                }
            }

            AudioClip result = AudioClip.Create(name, frames, channels, clip.frequency, false);
            result.SetData(trimmed, 0);
            return result;
        }

        /// <summary>
        /// Les prises d'un même bruit : « nom_1 », « nom_2 »… Si aucune n'est là, le son de secours
        /// (s'il y en a un) les remplace.
        /// </summary>
        AudioClip[] Takes(string name, int count, AudioClip fallback, bool trim)
        {
            var takes = new List<AudioClip>();
            for (int i = 1; i <= count; i++)
            {
                AudioClip clip = Recorded(name + "_" + i, null, trim);
                if (clip != null)
                {
                    takes.Add(clip);
                }
            }

            if (takes.Count == 0 && fallback != null)
            {
                takes.Add(fallback);
            }

            return takes.ToArray();
        }

        /// <summary>
        /// Échanges des commentateurs : chaque texte liste les répliques d'un échange, séparées par « + ».
        /// Un échange dont une réplique manque n'est pas retenu.
        /// </summary>
        AudioClip[][] Exchanges(params string[] lines)
        {
            var result = new List<AudioClip[]>();
            foreach (string line in lines)
            {
                string[] names = line.Split('+');
                var clips = new AudioClip[names.Length];
                bool complete = true;
                for (int i = 0; i < names.Length; i++)
                {
                    if (!commentClips.TryGetValue(names[i], out clips[i]))
                    {
                        clips[i] = Recorded(names[i], null, true);
                        commentClips[names[i]] = clips[i];
                    }

                    complete &= clips[i] != null;
                }

                if (complete)
                {
                    result.Add(clips);
                }
            }

            return result.ToArray();
        }

        readonly Dictionary<string, AudioClip> commentClips = new Dictionary<string, AudioClip>();
        readonly Dictionary<AudioClip[][], int> lastExchange = new Dictionary<AudioClip[][], int>();

        /// <summary>Un échange au hasard, différent du précédent quand il y en a plusieurs.</summary>
        AudioClip[] PickExchange(AudioClip[][] exchanges)
        {
            if (exchanges == null || exchanges.Length == 0)
            {
                return null;
            }

            if (exchanges.Length == 1)
            {
                return exchanges[0];
            }

            lastExchange.TryGetValue(exchanges, out int last);
            int index = (last + Random.Range(1, exchanges.Length)) % exchanges.Length;
            lastExchange[exchanges] = index;
            return exchanges[index];
        }

        /// <summary>Une musique du dossier Resources/Audio, ou null si elle manque.</summary>
        AudioClip Music(string name)
        {
            AudioClip clip = Resources.Load<AudioClip>("Audio/" + name);
            if (clip != null)
            {
                RecordedCount++;
            }

            return clip;
        }

        AudioSource NewSource()
        {
            AudioSource source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            return source;
        }

        /// <summary>Noms des phrases de l'arbitre (fichiers de Resources/Audio).</summary>
        static IEnumerable<string> VoiceNames()
        {
            string[] calls = { "0", "15", "30", "40" };
            for (int server = 0; server < calls.Length; server++)
            {
                for (int receiver = 0; receiver < calls.Length; receiver++)
                {
                    if (server != receiver)
                    {
                        yield return "score_" + calls[server] + "_" + calls[receiver];
                    }
                }
            }

            yield return "score_15_a";
            yield return "score_30_a";
            yield return "score_egalite";
            yield return "score_avantage_service";
            yield return "score_avantage_retour";

            for (int leader = 1; leader <= 5; leader++)
            {
                for (int other = 0; other < leader; other++)
                {
                    yield return "jeux_" + leader + "_" + other;
                }

                yield return "jeux_" + leader + "_partout";
            }

            yield return "arbitre_jeu";
            yield return "arbitre_jeu_set_match";
            yield return "arbitre_faute";
            yield return "arbitre_double_faute";
            yield return "arbitre_prets";
            yield return "arbitre_balle_de_match";
        }

        void OnEnable()
        {
            rally.BallHit += OnBallHit;
            rally.Bounced += OnBounced;
            rally.NetTouched += OnNetTouched;
            rally.Whiffed += OnWhiffed;
            rally.TossStarted += OnTossStarted;
            rally.ServiceFaulted += OnServiceFaulted;
            rally.PointEnded += OnPointEnded;
            rally.PauseSkipped += OnPauseSkipped;
            rally.ScreenChanged += OnScreenChanged;
            rally.IntroEnded += OnIntroEnded;
        }

        void OnDisable()
        {
            rally.BallHit -= OnBallHit;
            rally.Bounced -= OnBounced;
            rally.NetTouched -= OnNetTouched;
            rally.Whiffed -= OnWhiffed;
            rally.TossStarted -= OnTossStarted;
            rally.ServiceFaulted -= OnServiceFaulted;
            rally.PointEnded -= OnPointEnded;
            rally.PauseSkipped -= OnPauseSkipped;
            rally.ScreenChanged -= OnScreenChanged;
            rally.IntroEnded -= OnIntroEnded;
        }

        void Start()
        {
            // Le jeu s'ouvre sur l'accueil : sa musique part tout de suite.
            OnScreenChanged();
        }

        void Update()
        {
            float now = Time.unscaledTime;
            float step = Time.unscaledDeltaTime;

            if (ambience != null)
            {
                // Le murmure accompagne le match ; il baisse en pause, et plus encore sous la musique.
                float wanted = rally.Screen == GameScreen.Match
                    ? (rally.Paused ? AmbienceLevel * 0.45f : AmbienceLevel)
                    : AmbienceLevel * 0.3f;
                foreach (AudioSource source in ambience)
                {
                    source.volume = Mathf.MoveTowards(source.volume, wanted * volume, step * 0.3f);
                }
            }

            for (int i = scheduled.Count - 1; i >= 0; i--)
            {
                if (now >= scheduled[i].Time)
                {
                    Play(scheduled[i].Clip, scheduled[i].Volume, 1f);
                    scheduled.RemoveAt(i);
                }
            }

            // L'arbitre dit ses phrases l'une après l'autre, sans se couper.
            UpdateVoices(now, step);
            if (speech.Count > 0 && now >= speech[0].Time && now >= umpireFreeAt && !CommentHoldsFloor(now) && now >= exclaimEnd)
            {
                AudioClip clip = speech[0].Clip;
                speech.RemoveAt(0);
                umpireSource.clip = clip;
                umpireSource.volume = Mathf.Clamp01(UmpireLevel * volume);
                umpireSource.pitch = 1f;
                umpireSource.Play();
                umpireFreeAt = now + clip.length + 0.14f;
                Log(now, "arbitre", clip);
                PlayedCount++;
                SpokenCount++;
                Spoken.Add(clip.name);
                if (Spoken.Count > 80)
                {
                    Spoken.RemoveAt(0);
                }
            }

            // Le public baisse d'un ton pendant que l'arbitre parle.
            float duck = now < umpireFreeAt || now < commentBusyUntil ? 0.6f : 1f;
            crowdDuck = Mathf.MoveTowards(crowdDuck, duck, step * 2.5f);
            crowdSource.volume = Mathf.Clamp01(crowdLevel * crowdDuck * volume);
            reactionSource.volume = Mathf.Clamp01(reactionLevel * crowdDuck * volume);

            UpdateMusic(now, step);
        }

        // ---------------------------------------------------------------- Musique

        /// <summary>Force de la musique de l'accueil et de celle des résultats, avant le volume général.</summary>
        const float MenuMusicLevel = 0.5f;
        const float ResultMusicLevel = 0.75f;

        /// <summary>Silence entre deux passages de la musique de l'accueil, en secondes.</summary>
        const float MenuMusicGap = 1.5f;

        AudioSource musicSource;
        float musicLevel;
        float musicFade;
        float musicRestartAt = -1f;

        void OnScreenChanged()
        {
            switch (rally.Screen)
            {
                case GameScreen.Menu:
                    Silence();
                    StartMusic(menuMusic, MenuMusicLevel, 0f);
                    break;

                case GameScreen.Match:
                    Silence();
                    StopMusic();
                    rallyHits = 0;
                    matchPointSaid = false;
                    commentMatchPointSaid = false;
                    pointsSinceComment = 3;
                    if (rally.IntroActive)
                    {
                        // Le commentateur ouvre la retransmission pendant le survol ; l'arbitre parlera ensuite.
                        Crowd(crowdBig, 0.55f);
                        Comment(PickExchange(commentIntro), 0.5f, false);
                    }
                    else
                    {
                        Say("arbitre_prets", 0.9f);
                    }

                    break;

                case GameScreen.Results:
                    // Musique de victoire si un joueur gagne ; si l'ordinateur bat des joueurs, musique plus douce.
                    int winner = rally.Engine.Score.Winner;
                    bool happy = winner < 0 || TeamHasHuman(winner) || !TeamHasHuman(1 - winner);
                    StartMusic(happy ? victoryMusic : defeatMusic, ResultMusicLevel, 1f);
                    break;
            }
        }

        void StartMusic(AudioClip clip, float level, float fade)
        {
            musicRestartAt = -1f;
            if (clip == null)
            {
                musicSource.Stop();
                musicSource.clip = null;
                return;
            }

            musicSource.clip = clip;
            musicSource.time = 0f;
            musicSource.pitch = 1f;
            musicLevel = level;
            musicFade = fade;
            musicSource.volume = Mathf.Clamp01(level * fade * volume);
            musicSource.Play();
            PlayedCount++;
        }

        void StopMusic()
        {
            musicRestartAt = -1f;
            musicLevel = 0f;
        }

        void UpdateMusic(float now, float step)
        {
            AudioClip clip = musicSource.clip;
            if (clip == null)
            {
                return;
            }

            if (musicLevel <= 0f)
            {
                // La musique s'efface en une demi-seconde, puis s'arrête.
                musicFade = Mathf.MoveTowards(musicFade, 0f, step * 2f);
                musicSource.volume = Mathf.Clamp01(musicSource.volume - step * 2f);
                if (musicSource.volume <= 0.001f)
                {
                    musicSource.Stop();
                    musicSource.clip = null;
                }

                return;
            }

            if (!musicSource.isPlaying)
            {
                // Le morceau est fini : seul celui de l'accueil reprend, après un court silence.
                if (clip == menuMusic && rally.Screen == GameScreen.Menu)
                {
                    if (musicRestartAt < 0f)
                    {
                        musicRestartAt = now + MenuMusicGap;
                    }
                    else if (now >= musicRestartAt)
                    {
                        StartMusic(menuMusic, MenuMusicLevel, 0f);
                    }
                }

                return;
            }

            // Entrée en fondu ; les deux dernières secondes s'effacent, pour une fin sans coupure.
            musicFade = Mathf.MoveTowards(musicFade, 1f, step * 1.2f);
            float ending = Mathf.Clamp01((clip.length - musicSource.time) / 2f);
            musicSource.volume = Mathf.Clamp01(musicLevel * musicFade * ending * volume);
        }

        /// <summary>Changement d'écran : l'arbitre et le public se taisent.</summary>
        void Silence()
        {
            speech.Clear();
            scheduled.Clear();
            umpireSource.Stop();
            umpireFreeAt = 0f;
            StopVoices();
            crowdSource.Stop();
            reactionSource.Stop();
        }

        // ---------------------------------------------------------------- Arbitre

        /// <summary>Force de la voix de l'arbitre, avant le volume général.</summary>
        const float UmpireLevel = 0.95f;

        struct Phrase
        {
            public float Time;
            public AudioClip Clip;
        }

        readonly List<Phrase> speech = new List<Phrase>();
        AudioSource umpireSource;
        float umpireFreeAt;
        bool matchPointSaid;

        /// <summary>Nombre de phrases dites par l'arbitre depuis le lancement (contrôle).</summary>
        public int SpokenCount { get; private set; }

        /// <summary>Les dernières phrases dites par l'arbitre, dans l'ordre (contrôle).</summary>
        public List<string> Spoken { get; } = new List<string>();

        /// <summary>
        /// Fait dire une phrase à l'arbitre, au plus tôt après ce délai et après ses phrases déjà en
        /// attente. Sans effet si l'enregistrement manque.
        /// </summary>
        void Say(string name, float delay)
        {
            if (name == null || !voice.TryGetValue(name, out AudioClip clip))
            {
                return;
            }

            speech.Add(new Phrase { Time = Time.unscaledTime + delay, Clip = clip });
        }

        /// <summary>
        /// Phrase du score dans le jeu en cours, service d'abord : « Trente, quinze », « Quinze à »,
        /// « Égalité », « Avantage service ». Null à zéro partout.
        /// </summary>
        public static string ScoreCall(MatchScore score)
        {
            int server = score.Server;
            int serving = score.Points(server);
            int receiving = score.Points(1 - server);
            if (serving >= 3 && receiving >= 3)
            {
                if (serving == receiving)
                {
                    return "score_egalite";
                }

                return serving > receiving ? "score_avantage_service" : "score_avantage_retour";
            }

            if (serving == receiving)
            {
                return serving == 1 ? "score_15_a" : (serving == 2 ? "score_30_a" : null);
            }

            string[] calls = { "0", "15", "30", "40" };
            return "score_" + calls[Mathf.Min(serving, 3)] + "_" + calls[Mathf.Min(receiving, 3)];
        }

        /// <summary>Phrase du score en jeux, le plus grand nombre d'abord : « Deux jeux à un », « Un jeu partout ».</summary>
        public static string GamesCall(MatchScore score)
        {
            int high = Mathf.Max(score.Games(0), score.Games(1));
            int low = Mathf.Min(score.Games(0), score.Games(1));
            return high == low ? "jeux_" + high + "_partout" : "jeux_" + high + "_" + low;
        }

        // ---------------------------------------------------------------- Événements du match

        /// <summary>Derrière l'accueil, la démonstration joue en sourdine.</summary>
        float Scene => rally.Attract ? 0f : 1f;

        /// <summary>Frappes de l'échange en cours, service compris.</summary>
        int rallyHits;

        void OnBallHit(HitInfo hit)
        {
            rallyHits = hit.IsServe ? 1 : rallyHits + 1;
            AudioClip[] takes = hit.IsServe ? serve : (hit.Spin > 0.25f ? hitLift : (hit.Spin < -0.25f ? hitSlice : hitFlat));

            // Plus le swing est fort, plus la frappe est sonore et aiguë : la puissance s'entend.
            float power = Mathf.Clamp01(hit.Power);
            float level = 0.45f + 0.55f * power;
            float pitch = 0.92f + 0.16f * power;
            if (!hit.Human)
            {
                // L'ordinateur est en face, plus loin.
                level *= 0.6f;
                pitch *= 0.97f;
            }

            Play(Pick(takes), level * Scene, pitch);
            Grunt(hit, power);

            // Un long échange : le public retient son souffle, puis s'exclame.
            if (!rally.Attract && rallyHits >= 7 && (rallyHits - 7) % 5 == 0)
            {
                React(crowdOoh, 0.5f);
            }
        }

        void OnBounced(BounceInfo bounce)
        {
            float level = 0.2f + 0.8f * Mathf.Min(1f, bounce.ImpactSpeed / 12f);
            if (!bounce.Live)
            {
                level *= 0.5f;
            }

            Play(Pick(this.bounce), level * 0.8f * Scene, 1f);
        }

        void OnNetTouched(Vector3 position)
        {
            // Près du haut du filet, la balle touche la bande ; plus bas, elle s'étouffe dans les mailles.
            bool cord = position.y > rally.Engine.Court.NetHeightAt(position.x) - 0.15f;
            Play(Pick(cord ? netCord : net), (cord ? 0.6f : 0.8f) * Scene, 1f);
        }

        void OnWhiffed(int athlete, string detail)
        {
            Play(Pick(whiff), 0.5f * Scene, 1f);
        }

        void OnTossStarted(int athlete)
        {
            Play(Pick(toss), 0.35f * Scene, 1f);
        }

        void OnServiceFaulted()
        {
            if (rally.Attract)
            {
                return;
            }

            CallFault("arbitre_faute");
        }

        /// <summary>L'arbitre annonce une faute ; sans sa voix, le signal fabriqué la remplace.</summary>
        void CallFault(string phrase)
        {
            if (voice.ContainsKey(phrase))
            {
                Say(phrase, 0f);
            }
            else
            {
                Play(fault, 0.6f, 1f);
            }
        }

        void OnPointEnded(PointInfo point)
        {
            rallyHits = 0;
            if (rally.Attract)
            {
                return;
            }

            // Jingle gai si un joueur marque ; si l'ordinateur marque contre des joueurs, jingle triste.
            bool happy = TeamHasHuman(point.WinnerTeam) || !TeamHasHuman(1 - point.WinnerTeam);
            AudioClip jingle = happy ? pointWon : pointLost;
            float jingleLevel = happy ? 0.6f : 0.5f;
            bool error = false;
            switch (point.Reason)
            {
                case PointReason.Out:
                    CallFault("arbitre_faute");
                    error = true;
                    break;
                case PointReason.Net:
                    // Le filet vient de se faire entendre.
                    error = true;
                    break;
                case PointReason.DoubleFault:
                    CallFault("arbitre_double_faute");
                    Schedule(jingle, jingleLevel, 0.3f);
                    error = true;
                    break;
                default:
                    Play(jingle, jingleLevel, 1f);
                    break;
            }

            // Le public : ovation sur les gros points, déception sur une faute au bout d'un échange,
            // applaudissements sinon.
            bool big = point.Ace || point.Winner || point.RallyShots >= 8 || point.Result != ScoreEvent.Point;
            if (big)
            {
                Crowd(crowdBig, 0.75f);
            }
            else if (error && crowdAah.Length > 0 && (point.RallyShots >= 4 || point.Reason == PointReason.DoubleFault))
            {
                React(crowdAah, 0.55f);
            }
            else
            {
                Crowd(crowdSmall, error ? 0.3f : 0.42f);
            }

            MatchScore score = rally.Engine.Score;
            // Une voix à la fois : si les commentateurs réagissent au point, le joueur ne s'exclame pas par-dessus,
            // sauf pour un jeu ou le match, qu'il fête d'abord (les commentateurs enchaînent).
            bool wantsShout = point.Result != ScoreEvent.Point;
            bool shouted = wantsShout && PlayerReaction(point, error);
            bool commented = CommentPoint(point, score);
            if (!commented && !shouted && !wantsShout)
            {
                PlayerReaction(point, error);
            }

            // L'arbitre : le score après un point ; « Jeu » puis le score en jeux ; « Jeu, set et match ».
            switch (point.Result)
            {
                case ScoreEvent.Point:
                    Say(ScoreCall(score), 0.9f);
                    bool matchPoint = score.IsSetPoint(0) || score.IsSetPoint(1);
                    if (matchPoint && !matchPointSaid)
                    {
                        Say("arbitre_balle_de_match", 0.9f);
                    }

                    matchPointSaid = matchPoint;
                    break;

                case ScoreEvent.Game:
                    matchPointSaid = false;
                    Say("arbitre_jeu", 0.45f);
                    Say(GamesCall(score), 0.45f);
                    Schedule(happy ? gameWon : gameLost, 0.65f, FollowUpDelay);
                    break;

                default:
                    matchPointSaid = false;
                    Say("arbitre_jeu_set_match", 0.45f);
                    break;
            }
        }

        /// <summary>La célébration est passée : le public et l'arbitre se taisent.</summary>
        void OnPauseSkipped()
        {
            crowdSource.Stop();
            speech.Clear();
            StopVoices();
        }

        // ---------------------------------------------------------------- Voix des joueurs

        /// <summary>Force des voix des joueurs et des commentateurs, avant le volume général.</summary>
        const float PlayerVoiceLevel = 0.6f;
        const float CommentLevel = 0.9f;

        /// <summary>Silence entre deux répliques d'un échange de commentateurs, en secondes.</summary>
        const float CommentGap = 0.12f;

        struct CommentLine
        {
            public AudioClip Clip;
            public float Earliest;

            /// <summary>Vrai : la réplique laisse d'abord parler l'arbitre. Faux : c'est l'arbitre qui l'attend.</summary>
            public bool AfterUmpire;
        }

        AudioSource[] playerVoices;
        AudioSource commentSource;
        readonly List<CommentLine> commentQueue = new List<CommentLine>();
        float commentBusyUntil;
        float commentFade = 1f;
        bool commentStopping;
        bool commentMatchPointSaid;
        int pointsSinceComment = 3;
        readonly int[] lastGruntHit = { -10, -10, -10, -10 };
        readonly List<Scheduled> exclaimQueue = new List<Scheduled>();
        readonly List<int> exclaimVoice = new List<int>();
        float exclaimEnd;
        int hitCount;

        /// <summary>Nombre de cris et d'exclamations de joueurs, et de répliques des commentateurs (contrôle).</summary>
        public int GruntCount { get; private set; }
        public int ExclamationCount { get; private set; }
        public int CommentCount { get; private set; }

        /// <summary>
        /// Journal des voix (contrôle) : instant de départ, durée, qui parle, quel enregistrement. Sert à
        /// vérifier qu'elles ne se chevauchent pas.
        /// </summary>
        public List<string> VoiceLog { get; } = new List<string>();

        void Log(float now, string who, AudioClip clip)
        {
            VoiceLog.Add(now.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + ";"
                + clip.length.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + ";" + who + ";" + clip.name);
            if (VoiceLog.Count > 400)
            {
                VoiceLog.RemoveAt(0);
            }
        }

        /// <summary>Voix d'un personnage : en simple les deux joueurs n'ont pas la même, en double les partenaires non plus.</summary>
        static int VoiceOf(int athlete)
        {
            return athlete == 1 || athlete == 2 ? 1 : 0;
        }

        void EnsureVoiceSources()
        {
            if (playerVoices != null)
            {
                return;
            }

            playerVoices = new AudioSource[2];
            for (int i = 0; i < 2; i++)
            {
                playerVoices[i] = gameObject.AddComponent<AudioSource>();
                playerVoices[i].playOnAwake = false;
                playerVoices[i].spatialBlend = 0f;
            }

            commentSource = gameObject.AddComponent<AudioSource>();
            commentSource.playOnAwake = false;
            commentSource.spatialBlend = 0f;
        }

        /// <summary>
        /// Cri d'effort à la frappe. Pas à chaque coup : rarement sur une frappe posée, souvent sur une
        /// frappe appuyée, presque toujours quand l'échange s'allonge et se durcit ; jamais deux frappes
        /// de suite du même joueur, sauf s'il cogne. Les frappes les plus violentes ont leur grand cri.
        /// </summary>
        void Grunt(HitInfo hit, float power)
        {
            hitCount++;
            if (rally.Attract || hit.Athlete < 0 || hit.Athlete >= lastGruntHit.Length)
            {
                return;
            }

            int voice = VoiceOf(hit.Athlete);
            if (grunts[voice] == null || grunts[voice].Length == 0)
            {
                return;
            }

            float chance = power < 0.35f ? 0f : Mathf.Lerp(0.12f, 0.8f, Mathf.InverseLerp(0.35f, 0.9f, power));
            if (hit.IsServe)
            {
                chance = power < 0.3f ? 0.1f : Mathf.Lerp(0.3f, 0.75f, power);
            }
            else
            {
                chance += Mathf.Clamp01((rallyHits - 5) / 8f) * 0.3f;
            }

            // Il vient de crier sur sa frappe précédente : il se tait, sauf sur une frappe à fond.
            if (hitCount - lastGruntHit[hit.Athlete] <= 2 && power < 0.85f)
            {
                chance *= 0.25f;
            }

            if (Random.value > chance)
            {
                return;
            }

            EnsureVoiceSources();
            lastGruntHit[hit.Athlete] = hitCount;
            bool big = bigGrunts.Length > 0 && power > 0.88f && !hit.IsServe && Random.value < 0.5f;
            AudioSource source = playerVoices[voice];
            source.clip = big ? Pick(bigGrunts) : Pick(grunts[voice]);

            // Le joueur d'en face est plus loin ; la seconde voix est un peu plus grave quand elle prend un grand cri.
            float level = PlayerVoiceLevel * Mathf.Lerp(0.55f, 1f, power) * (hit.Human ? 1f : 0.6f);

            // Sous une voix qui parle (arbitre en retard, commentateurs), le cri reste en retrait.
            float now = Time.unscaledTime;
            if (now < umpireFreeAt || now < commentBusyUntil)
            {
                level *= 0.55f;
            }

            source.pitch = (big && voice == 1 ? 0.92f : 1f) * Random.Range(0.96f, 1.04f);
            source.volume = Mathf.Clamp01(level * Scene * volume);
            source.Play();
            PlayedCount++;
            GruntCount++;
        }

        /// <summary>
        /// Après le point : le vainqueur s'exclame sur un jeu, un match ou un très beau point ; le perdant
        /// peste parfois sur une faute. Une seule voix de joueur par point, et pas à chaque point.
        /// Renvoie vrai si un joueur va s'exclamer.
        /// </summary>
        bool PlayerReaction(PointInfo point, bool error)
        {
            Athlete[] winners = rally.Engine.Team(point.WinnerTeam);
            Athlete[] losers = rally.Engine.Team(1 - point.WinnerTeam);
            bool bigPoint = point.Ace || (point.Winner && point.RallyShots >= 5);
            float joy = point.Result == ScoreEvent.Point ? (bigPoint ? 0.6f : (point.Winner ? 0.15f : 0f))
                : (point.Result == ScoreEvent.Game ? 0.8f : 1f);
            if (Random.value < joy)
            {
                int who = winners[Random.Range(0, winners.Length)].Index;
                return Exclaim(cheers[VoiceOf(who)], who, 0.3f, TeamHasHuman(point.WinnerTeam) ? 1f : 0.7f);
            }

            float spite = point.Reason == PointReason.DoubleFault ? 0.6f
                : (error && point.RallyShots >= 4 ? 0.35f : (point.Result == ScoreEvent.Game ? 0.25f : 0f));
            if (Random.value < spite)
            {
                int who = losers[Random.Range(0, losers.Length)].Index;
                return Exclaim(groans[VoiceOf(who)], who, 0.45f, TeamHasHuman(1 - point.WinnerTeam) ? 0.85f : 0.6f);
            }

            return false;
        }

        bool Exclaim(AudioClip[] takes, int athlete, float delay, float level)
        {
            if (takes == null || takes.Length == 0)
            {
                return false;
            }

            AudioClip clip = Pick(takes);
            float start = Time.unscaledTime + delay;
            exclaimQueue.Add(new Scheduled { Time = start, Clip = clip, Volume = level });
            exclaimVoice.Add(VoiceOf(athlete));

            // L'arbitre et les commentateurs attendent la fin de l'exclamation.
            exclaimEnd = start + clip.length + 0.1f;
            return true;
        }

        // ---------------------------------------------------------------- Commentateurs

        /// <summary>Vrai tant que les commentateurs ont la parole devant l'arbitre (en train de parler, ou sur le point).</summary>
        bool CommentHoldsFloor(float now)
        {
            if (now < commentBusyUntil && !commentAfterUmpire)
            {
                return true;
            }

            foreach (CommentLine line in commentQueue)
            {
                if (!line.AfterUmpire)
                {
                    return true;
                }
            }

            return false;
        }

        bool commentAfterUmpire;

        /// <summary>
        /// Les commentateurs réagissent aux très beaux points, pas plus d'une fois tous les quatre points,
        /// puis saluent la balle de match et la fin du match. Quand ils parlent, le joueur ne s'exclame pas en
        /// même temps : une voix à la fois. Renvoie vrai s'ils prennent la parole avant l'arbitre.
        /// </summary>
        bool CommentPoint(PointInfo point, MatchScore score)
        {
            pointsSinceComment++;
            if (point.Result == ScoreEvent.Set)
            {
                // Après « Jeu, set et match » de l'arbitre.
                Comment(PickExchange(commentEnd), 1.2f, true);
                return false;
            }

            if (point.Result == ScoreEvent.Point && !commentMatchPointSaid && (score.IsSetPoint(0) || score.IsSetPoint(1)))
            {
                // Une fois par match, après le score et le « Balle de match » de l'arbitre.
                commentMatchPointSaid = true;
                pointsSinceComment = 0;
                Comment(PickExchange(commentMatchPoint), 1.6f, true);
                return false;
            }

            if (pointsSinceComment < 4)
            {
                return false;
            }

            AudioClip[] exchange = null;
            if (point.Result == ScoreEvent.Game && point.Winner && Random.value < 0.45f)
            {
                exchange = PickExchange(commentGame);
            }
            else if (point.Ace && Random.value < 0.6f)
            {
                exchange = PickExchange(commentAce);
            }
            else if (point.RallyShots >= 10 && point.Winner && Random.value < 0.5f)
            {
                exchange = PickExchange(commentDefence);
            }
            else if (point.Winner && point.RallyShots >= 5 && Random.value < 0.7f)
            {
                exchange = PickExchange(commentPoint);
            }

            if (exchange == null)
            {
                return false;
            }

            pointsSinceComment = 0;
            Comment(exchange, 0.3f, false);
            return true;
        }

        /// <summary>
        /// Met un échange dans la file des commentateurs : ses répliques se suivent. « afterUmpire » : ils
        /// laissent d'abord parler l'arbitre ; sinon c'est lui qui attend qu'ils aient fini.
        /// </summary>
        void Comment(AudioClip[] exchange, float delay, bool afterUmpire)
        {
            if (exchange == null)
            {
                return;
            }

            EnsureVoiceSources();
            float earliest = Mathf.Max(Time.unscaledTime + delay, exclaimEnd);
            foreach (AudioClip clip in exchange)
            {
                commentQueue.Add(new CommentLine { Clip = clip, Earliest = earliest, AfterUmpire = afterUmpire });
            }
        }

        void UpdateVoices(float now, float step)
        {
            // Exclamations des joueurs.
            for (int i = exclaimQueue.Count - 1; i >= 0; i--)
            {
                if (now < exclaimQueue[i].Time)
                {
                    continue;
                }

                EnsureVoiceSources();
                Scheduled item = exclaimQueue[i];
                int voice = exclaimVoice[i];
                exclaimQueue.RemoveAt(i);
                exclaimVoice.RemoveAt(i);
                AudioSource source = playerVoices[voice];
                source.clip = item.Clip;
                source.pitch = Random.Range(0.97f, 1.03f);
                source.volume = Mathf.Clamp01(item.Volume * PlayerVoiceLevel * 1.35f * volume);
                source.Play();
                PlayedCount++;
                ExclamationCount++;
                Log(now, "joueur", item.Clip);
            }

            // Commentateurs : une réplique à la fois, dans l'ordre.
            if (commentQueue.Count > 0 && now >= commentBusyUntil && now >= commentQueue[0].Earliest && now >= exclaimEnd)
            {
                CommentLine line = commentQueue[0];
                bool umpireTalking = now < umpireFreeAt || speech.Count > 0;
                if (!line.AfterUmpire || !umpireTalking)
                {
                    commentQueue.RemoveAt(0);
                    commentSource.clip = line.Clip;
                    commentSource.pitch = 1f;
                    commentSource.volume = Mathf.Clamp01(CommentLevel * volume);
                    commentSource.Play();
                    commentFade = 1f;
                    commentStopping = false;
                    commentBusyUntil = now + line.Clip.length + CommentGap;
                    commentAfterUmpire = line.AfterUmpire;

                    // Une fois lancés après l'arbitre, ils finissent leur échange : il ne les coupe pas.
                    if (line.AfterUmpire)
                    {
                        umpireFreeAt = Mathf.Max(umpireFreeAt, commentBusyUntil);
                    }

                    PlayedCount++;
                    CommentCount++;
                    Log(now, "commentateur", line.Clip);
                }
            }

            // Survol passé d'un geste : le commentateur s'efface en un tiers de seconde au lieu d'être coupé net.
            if (commentStopping && commentSource != null)
            {
                commentFade = Mathf.MoveTowards(commentFade, 0f, step * 3f);
                commentSource.volume = Mathf.Clamp01(CommentLevel * commentFade * volume);
                if (commentFade <= 0f)
                {
                    commentSource.Stop();
                    commentStopping = false;
                }
            }
        }

        void OnIntroEnded()
        {
            // Survol passé avant la fin : la réplique en cours s'efface, les suivantes sont abandonnées.
            float now = Time.unscaledTime;
            if (commentQueue.Count > 0 || (commentSource != null && commentSource.isPlaying && now < commentBusyUntil - 0.6f))
            {
                commentQueue.Clear();
                commentStopping = commentSource != null && commentSource.isPlaying;
                commentBusyUntil = Mathf.Min(commentBusyUntil, now + 0.4f);
            }

            Say("arbitre_prets", 0.5f);
        }

        void StopVoices()
        {
            exclaimQueue.Clear();
            exclaimVoice.Clear();
            commentQueue.Clear();
            commentBusyUntil = 0f;
            exclaimEnd = 0f;
            commentStopping = false;
            if (commentSource != null)
            {
                commentSource.Stop();
                foreach (AudioSource source in playerVoices)
                {
                    source.Stop();
                }
            }
        }

        bool TeamHasHuman(int team)
        {
            foreach (Athlete athlete in rally.Engine.Team(team))
            {
                if (athlete.Human)
                {
                    return true;
                }
            }

            return false;
        }

        // ---------------------------------------------------------------- Public

        // Sources réservées au public : ses clameurs sont longues, les frappes ne doivent pas les couper.
        AudioSource crowdSource;
        AudioSource reactionSource;
        float crowdLevel;
        float reactionLevel;
        float crowdDuck = 1f;

        /// <summary>Applaudissements ou ovation.</summary>
        void Crowd(AudioClip[] takes, float level)
        {
            if (takes.Length == 0)
            {
                return;
            }

            crowdLevel = level;
            crowdSource.clip = Pick(takes);
            crowdSource.pitch = Random.Range(0.96f, 1.04f);
            crowdSource.volume = Mathf.Clamp01(level * crowdDuck * volume);
            crowdSource.Play();
            PlayedCount++;
        }

        /// <summary>Exclamation du public : « oh » pendant un bel échange, « ah » de déception.</summary>
        void React(AudioClip[] takes, float level)
        {
            if (takes.Length == 0 || reactionSource.isPlaying)
            {
                return;
            }

            reactionLevel = level;
            reactionSource.clip = Pick(takes);
            reactionSource.pitch = Random.Range(0.96f, 1.04f);
            reactionSource.volume = Mathf.Clamp01(level * crowdDuck * volume);
            reactionSource.Play();
            PlayedCount++;
        }

        // ---------------------------------------------------------------- Lecture

        /// <summary>Une prise au hasard, différente de la précédente quand il y en a plusieurs.</summary>
        AudioClip Pick(AudioClip[] takes)
        {
            if (takes.Length < 2)
            {
                return takes.Length == 1 ? takes[0] : null;
            }

            lastPick.TryGetValue(takes, out int last);
            int index = (last + Random.Range(1, takes.Length)) % takes.Length;
            lastPick[takes] = index;
            return takes[index];
        }

        void Schedule(AudioClip clip, float level, float delay)
        {
            scheduled.Add(new Scheduled { Time = Time.unscaledTime + delay, Clip = clip, Volume = level });
        }

        void Play(AudioClip clip, float level, float pitch)
        {
            if (clip == null)
            {
                return;
            }

            AudioSource source = sources[nextSource];
            nextSource = (nextSource + 1) % sources.Length;

            // Hauteur tirée à ±2 % : deux frappes de suite ne sonnent jamais exactement pareil.
            source.pitch = pitch * Random.Range(0.98f, 1.02f);
            source.volume = Mathf.Clamp01(level * volume);
            source.clip = clip;
            source.Play();
            PlayedCount++;
        }
    }
}
