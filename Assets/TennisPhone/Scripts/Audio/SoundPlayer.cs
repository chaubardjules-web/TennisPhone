using System.Collections.Generic;
using UnityEngine;

namespace TennisPhone
{
    /// <summary>
    /// Joue les sons du match. Abonné aux événements de RallyController : frappe, rebond, filet,
    /// swing dans le vide, lancer, faute, fin de point, de jeu et de set.
    /// Les sons sont fabriqués au lancement par SoundSynth ; six sources en 2D les jouent à tour de rôle.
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

        AudioClip hitFlat;
        AudioClip hitFlatAlt;
        AudioClip hitLift;
        AudioClip hitSlice;
        AudioClip bounce;
        AudioClip net;
        AudioClip netCord;
        AudioClip whiff;
        AudioClip toss;
        AudioClip fault;
        AudioClip umpireGame;
        AudioClip pointWon;
        AudioClip pointLost;
        AudioClip gameWon;
        AudioClip gameLost;
        AudioClip setWon;
        AudioClip crowdSmall;
        AudioClip crowdBig;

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

            // Toujours dans le même ordre : le bruit, tiré d'une graine fixe, donne les mêmes sons.
            SoundSynth.ResetNoise();
            hitFlat = SoundSynth.HitFlat();
            hitLift = SoundSynth.HitLift();
            hitSlice = SoundSynth.HitSlice();
            bounce = SoundSynth.Bounce();
            net = SoundSynth.Net();
            netCord = SoundSynth.NetCord();
            whiff = SoundSynth.Whiff();
            toss = SoundSynth.Toss();
            fault = SoundSynth.Fault();
            pointWon = SoundSynth.PointWon();
            pointLost = SoundSynth.PointLost();
            gameWon = SoundSynth.GameWon();
            gameLost = SoundSynth.GameLost();
            setWon = SoundSynth.Set();
            crowdSmall = SoundSynth.Crowd(2.4f, 0.45f);
            crowdBig = SoundSynth.Crowd(4.6f, 1f);

            // Sons enregistrés (Resources/Audio) : ils remplacent les sons fabriqués quand ils sont là.
            hitFlatAlt = Recorded("frappe_plate_2", hitFlat, true);
            hitFlat = Recorded("frappe_plate_1", hitFlat, true);
            hitLift = Recorded("frappe_lift", hitLift, true);
            hitSlice = Recorded("frappe_slice", hitSlice, true);
            bounce = Recorded("rebond", bounce, true);
            net = Recorded("filet", net, true);
            whiff = Recorded("dans_le_vide", whiff, true);
            crowdSmall = Recorded("public_petit", crowdSmall, false);
            crowdBig = Recorded("public_grand", crowdBig, false);
            toss = Recorded("lancer", toss, true);
            pointWon = Recorded("point_gagne", pointWon, true);
            pointLost = Recorded("point_perdu", pointLost, true);
            gameWon = Recorded("jeu_gagne", gameWon, true);
            gameLost = Recorded("jeu_perdu", gameLost, true);
            setWon = Recorded("set_gagne", setWon, true);

            // La voix de l'arbitre : « Faute ! » remplace le signal de faute, « Jeu ! » annonce la fin d'un jeu.
            fault = Recorded("arbitre_faute", fault, true);
            umpireGame = Recorded("arbitre_jeu", null, true);

            // Murmure du stade, en boucle sous tout le reste : deux lectures à des vitesses un peu
            // différentes, pour que la boucle (deux secondes) ne s'entende pas se répéter.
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
        }

        void Update()
        {
            if (ambience != null)
            {
                // Le murmure accompagne le match ; il baisse en pause et derrière l'accueil.
                float wanted = rally.Screen == GameScreen.Match && !rally.Paused ? AmbienceLevel : AmbienceLevel * 0.45f;
                foreach (AudioSource source in ambience)
                {
                    source.volume = Mathf.MoveTowards(source.volume, wanted * volume, Time.unscaledDeltaTime * 0.3f);
                }
            }

            float now = Time.unscaledTime;
            for (int i = scheduled.Count - 1; i >= 0; i--)
            {
                if (now >= scheduled[i].Time)
                {
                    Play(scheduled[i].Clip, scheduled[i].Volume, 1f);
                    scheduled.RemoveAt(i);
                }
            }
        }

        // ---------------------------------------------------------------- Événements du match

        /// <summary>Derrière l'accueil, la démonstration joue en sourdine.</summary>
        float Scene => rally.Attract ? 0f : 1f;

        void OnBallHit(HitInfo hit)
        {
            AudioClip clip = hit.Spin > 0.25f ? hitLift : (hit.Spin < -0.25f ? hitSlice : (PlayedCount % 2 == 0 ? hitFlat : hitFlatAlt));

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

            Play(clip, level * Scene, pitch);
        }

        void OnBounced(BounceInfo bounce)
        {
            float level = 0.2f + 0.8f * Mathf.Min(1f, bounce.ImpactSpeed / 12f);
            if (!bounce.Live)
            {
                level *= 0.5f;
            }

            Play(this.bounce, level * 0.8f * Scene, 1f);
        }

        void OnNetTouched(Vector3 position)
        {
            // Près du haut du filet, la balle touche la bande ; plus bas, elle s'étouffe dans les mailles.
            bool cord = position.y > rally.Engine.Court.NetHeightAt(position.x) - 0.15f;
            Play(cord ? netCord : net, (cord ? 0.6f : 0.8f) * Scene, 1f);
        }

        void OnWhiffed(int athlete, string detail)
        {
            Play(whiff, 0.5f * Scene, 1f);
        }

        void OnTossStarted(int athlete)
        {
            Play(toss, 0.35f * Scene, 1f);
        }

        void OnServiceFaulted()
        {
            Play(fault, 0.6f * Scene, 1f);
        }

        void OnPointEnded(PointInfo point)
        {
            if (rally.Attract)
            {
                return;
            }

            // Jingle gai si un joueur marque ; si l'ordinateur marque contre des joueurs, jingle triste.
            bool happy = TeamHasHuman(point.WinnerTeam) || !TeamHasHuman(1 - point.WinnerTeam);
            AudioClip jingle = happy ? pointWon : pointLost;
            float jingleLevel = happy ? 0.6f : 0.5f;
            switch (point.Reason)
            {
                case PointReason.Out:
                    Play(fault, 0.6f, 1f);
                    break;
                case PointReason.Net:
                    // Le filet vient de se faire entendre.
                    break;
                case PointReason.DoubleFault:
                    Play(fault, 0.6f, 1f);
                    Schedule(jingle, jingleLevel, 0.3f);
                    break;
                default:
                    Play(jingle, jingleLevel, 1f);
                    break;
            }

            // Le public : une clameur brève à chaque point, longue sur les gros points.
            bool big = point.Ace || point.Winner || point.RallyShots >= 8 || point.Result != ScoreEvent.Point;
            if (crowdSource == null)
            {
                // Source réservée au public : sa clameur est longue, les frappes ne doivent pas la couper.
                crowdSource = gameObject.AddComponent<AudioSource>();
                crowdSource.playOnAwake = false;
                crowdSource.spatialBlend = 0f;
            }

            crowdSource.clip = big ? crowdBig : crowdSmall;
            crowdSource.volume = Mathf.Clamp01((big ? 0.75f : 0.4f) * volume);
            crowdSource.pitch = Random.Range(0.96f, 1.04f);
            crowdSource.Play();

            if (umpireGame != null && point.Result != ScoreEvent.Point)
            {
                Schedule(umpireGame, 0.85f, 0.4f);
            }

            if (point.Result == ScoreEvent.Set)
            {
                Schedule(happy ? setWon : gameLost, 0.8f, FollowUpDelay);
            }
            else if (point.Result == ScoreEvent.Game)
            {
                Schedule(happy ? gameWon : gameLost, 0.7f, FollowUpDelay);
            }
        }

        /// <summary>La célébration est passée : le public se tait.</summary>
        void OnPauseSkipped()
        {
            if (crowdSource != null && crowdSource.isPlaying)
            {
                crowdSource.Stop();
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

        AudioSource crowdSource;

        // ---------------------------------------------------------------- Lecture

        void Schedule(AudioClip clip, float level, float delay)
        {
            scheduled.Add(new Scheduled { Time = Time.unscaledTime + delay, Clip = clip, Volume = level });
        }

        void Play(AudioClip clip, float level, float pitch)
        {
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
