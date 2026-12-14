using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace MoonlitTails.Gameplay
{
    /// <summary>
    /// Plays the bar's music, ambience and sound effects.
    /// Lives on the Drink Game object in the bar scene, with clips assigned in the Inspector.
    ///
    /// Music: during bar hours the two bar songs take turns, each playing <see cref="playsPerSong"/> times before the
    /// other. When the day ends they fade out and the shop music fades in; at the next day's start it's the other way
    /// round (the bar song carries on where it stopped). The night ambience loops quietly under everything.
    ///
    /// Sounds that happen somewhere in the bar (a glass landing on the coaster, a customer's footsteps) are played in 3D
    /// at that spot, from a few emitters made on this object.
    /// </summary>
    public class BarAudio : MonoBehaviour
    {
        public static BarAudio Instance { get; private set; }

        [Header("Music")]
        [Tooltip("The first bar song (Gameplay by Chillpeach).")]
        [SerializeField] AudioClip musicClip;
        [Tooltip("The second bar song. The two take turns.")]
        [SerializeField] AudioClip secondSongClip;
        [Tooltip("How many times each bar song plays in a row before switching to the other.")]
        [Min(1)] [SerializeField] int playsPerSong = 2;
        [Range(0f, 1f)]
        [SerializeField] float musicVolume = 0.2f;
        [Tooltip("Plays (looping) between days, while the shop is open.")]
        [SerializeField] AudioClip shopMusicClip;
        [Range(0f, 1f)]
        [SerializeField] float shopMusicVolume = 0.2f;
        [Tooltip("Seconds the music takes to fade out at the end of a day, and in at the start of one.")]
        [SerializeField] float musicFadeSeconds = 2f;

        [Header("Ambience")]
        [Tooltip("Loops all the time, quietly, under the music.")]
        [SerializeField] AudioClip ambienceClip;
        [Range(0f, 1f)]
        [SerializeField] float ambienceVolume = 0.5f;

        [Header("Sound Effects")]
        [SerializeField] AudioClip clickClip;
        [SerializeField] AudioClip errorClip;
        [SerializeField] AudioClip pourClip;
        [SerializeField] AudioClip shakeClip;
        [SerializeField] AudioClip shakerCapOnClip;
        [SerializeField] AudioClip stirClip;
        [SerializeField] AudioClip bellClip;
        [SerializeField] AudioClip successClip;
        [Tooltip("At the door, when customers come in.")]
        [SerializeField] AudioClip customerEnterClip;
        [Tooltip("At a walking customer's feet, once a step.")]
        [SerializeField] AudioClip footstepClip;
        [Tooltip("At the hand, when it grabs something from a distance (not when it grabs it directly).")]
        [SerializeField] AudioClip distanceGrabClip;
        [Tooltip("Where a glass or bottle hit the floor (it goes back to its place).")]
        [SerializeField] AudioClip glassShatterClip;
        [Tooltip("A glass snapping onto a coaster, or a glass or bottle snapping back into its place.")]
        [SerializeField] AudioClip glassSnapClip;
        [Tooltip("Ice going into a glass from the scoop.")]
        [SerializeField] AudioClip icePourClip;
        [Tooltip("The scoop taking ice from the ice well.")]
        [SerializeField] AudioClip iceTrayClip;
        [Tooltip("A garnish sticking to a glass.")]
        [SerializeField] AudioClip popClip;
        [SerializeField] AudioClip shopPurchaseClip;
        [Tooltip("When the day ends and the shop opens.")]
        [SerializeField] AudioClip endOfDayClip;

        [Header("Footsteps")]
        [Range(0f, 1f)]
        [SerializeField] float footstepVolume = 1f;
        [Tooltip("Each step's pitch is 1 plus or minus up to this much, so no two steps sound quite the same.")]
        [Range(0f, 0.3f)]
        [SerializeField] float footstepPitchVariation = 0.06f;
        [Tooltip("Footsteps stay at full volume up to this many metres away (customers walk in a few metres from the player).")]
        [SerializeField] float footstepFullVolumeDistance = 3f;

        [Header("Shaker cap")]
        [Tooltip("Taking the cap off plays the cap-on sound at this pitch (a little lower).")]
        [Range(0.5f, 1f)]
        [SerializeField] float capOffPitch = 0.82f;

        [Header("3D sounds")]
        [Tooltip("Sounds played at a spot are at full volume within this many metres, then fade with distance.")]
        [SerializeField] float spatialMinDistance = 1f;
        [Tooltip("Beyond this many metres they don't get any quieter.")]
        [SerializeField] float spatialMaxDistance = 25f;
        [Tooltip("A grab with the far ray (or pinch from across the bar) always whooshes. Any other grab whooshes unless the hand is within this many metres of the object, i.e. right on it.")]
        [SerializeField] float distanceGrabMinimum = 0.06f;

        const int EmitterCount = 12;

        AudioSource musicSource;
        AudioSource shopSource;
        AudioSource ambienceSource;
        AudioSource sfxSource;
        AudioSource pitchedSource;   // one-shots at another pitch (sfxSource's pitch would change every sound on it)
        readonly List<AudioSource> emitters = new List<AudioSource>();
        int nextEmitter;
        readonly List<XRBaseInputInteractor> hands = new List<XRBaseInputInteractor>();

        readonly List<AudioClip> songs = new List<AudioClip>();
        int song, playsLeft;
        bool barOpen = true, musicPaused;

        /// <summary>A sound that just started: which clip, whether it's 3D and where, and its pitch.</summary>
        public readonly struct Sound
        {
            public readonly AudioClip Clip;
            public readonly bool Spatial;
            public readonly Vector3 At;
            public readonly float Pitch;
            public Sound(AudioClip clip, bool spatial, Vector3 at, float pitch) { Clip = clip; Spatial = spatial; At = at; Pitch = pitch; }
        }

        /// <summary>Raised for every one-shot sound played (not the music or the pour/shake/stir loops). For tests.</summary>
        public static event Action<Sound> Played;

        // ------------------------------------------------------------------ what's playing (for tests)
        public bool BarOpen => barOpen;
        /// <summary>The bar song playing now (or paused while the shop is open), or null.</summary>
        public AudioClip Song => songs.Count > 0 ? musicSource.clip : null;
        /// <summary>Plays of the current bar song left, this one included.</summary>
        public int SongPlaysLeft => playsLeft;
        public bool SongPlaying => musicSource && musicSource.isPlaying;
        public bool MusicPaused => musicPaused;
        /// <summary>The bar songs' volume now, from 0 (faded out) to 1 (their full Music Volume).</summary>
        public float MusicLevel => musicSource ? musicSource.volume / Mathf.Max(1e-4f, musicVolume) : 0f;
        /// <summary>The shop music's volume now, from 0 to 1 (its full Shop Music Volume).</summary>
        public float ShopLevel => shopSource ? shopSource.volume / Mathf.Max(1e-4f, shopMusicVolume) : 0f;
        public bool ShopMusicPlaying => shopSource && shopSource.isPlaying;
        public bool AmbiencePlaying => ambienceSource && ambienceSource.isPlaying;
        public float FadeSeconds => musicFadeSeconds;
        public float FootstepPitchVariation => footstepPitchVariation;
        public float DistanceGrabMinimum => distanceGrabMinimum;

        /// <summary>For tests: the bar song ends now, as if it had played to the end.</summary>
        public void EndSongNow() { if (songs.Count > 0) NextSong(); }

        public static AudioClip PourClip => Instance ? Instance.pourClip : null;
        public static AudioClip ShakeClip => Instance ? Instance.shakeClip : null;
        public static AudioClip StirClip => Instance ? Instance.stirClip : null;

        void Awake()
        {
            if (Instance && Instance != this)
            {
                Debug.LogWarning($"[Moonlit] {name}: duplicate BarAudio ignored", this);
                return;
            }
            Instance = this;

            if (musicClip) songs.Add(musicClip);
            if (secondSongClip) songs.Add(secondSongClip);
            musicSource = FlatSource(false, musicVolume);
            if (songs.Count > 0) StartSong(0);

            shopSource = FlatSource(true, 0f);
            shopSource.clip = shopMusicClip;

            ambienceSource = FlatSource(true, ambienceVolume);
            ambienceSource.clip = ambienceClip;
            if (ambienceClip) ambienceSource.Play();

            sfxSource = FlatSource(false, 1f);
            pitchedSource = FlatSource(false, 1f);

            for (int i = 0; i < EmitterCount; i++)
            {
                var go = new GameObject("SFX Emitter " + i);
                go.transform.SetParent(transform, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 1f;
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                src.minDistance = spatialMinDistance;
                src.maxDistance = spatialMaxDistance;
                src.dopplerLevel = 0f;
                emitters.Add(src);
            }
        }

        void Start()
        {
            if (Instance != this) return;
            // every hand and controller interactor in the rig (the ones switched off too: hands and controllers swap)
            foreach (var i in FindObjectsByType<XRBaseInputInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                i.selectEntered.AddListener(OnHandGrabbed);
                hands.Add(i);
            }
        }

        void OnDestroy()
        {
            foreach (var i in hands) if (i) i.selectEntered.RemoveListener(OnHandGrabbed);
            if (Instance == this) Instance = null;
        }

        AudioSource FlatSource(bool loop, float volume)
        {
            var src = gameObject.AddComponent<AudioSource>();
            src.loop = loop;
            src.volume = volume;
            src.spatialBlend = 0f;
            src.playOnAwake = false;
            return src;
        }

        // ------------------------------------------------------------------ music
        void StartSong(int i)
        {
            song = i;
            playsLeft = playsPerSong;
            musicSource.clip = songs[i];
            musicSource.Play();
        }

        /// <summary>The song that just ended plays again, or after its last play the other one starts.</summary>
        void NextSong()
        {
            if (--playsLeft > 0) musicSource.Play();
            else StartSong((song + 1) % songs.Count);
        }

        void Update()
        {
            if (Instance != this) return;
            float fade = Time.unscaledDeltaTime / Mathf.Max(0.01f, musicFadeSeconds);

            if (songs.Count > 0)
            {
                musicSource.volume = Mathf.MoveTowards(musicSource.volume, barOpen ? musicVolume : 0f, fade * musicVolume);
                if (!barOpen && !musicPaused && musicSource.volume <= 0f) { musicSource.Pause(); musicPaused = true; }
                else if (barOpen && musicPaused) { musicSource.UnPause(); musicPaused = false; }
                // finished (a streamed clip still loading isn't playing yet, but hasn't finished either)
                if (!musicPaused && !musicSource.isPlaying && musicSource.clip.loadState != AudioDataLoadState.Loading) NextSong();
            }

            if (shopMusicClip)
            {
                bool shopOpen = !barOpen;
                if (shopOpen && !shopSource.isPlaying) shopSource.Play();
                shopSource.volume = Mathf.MoveTowards(shopSource.volume, shopOpen ? shopMusicVolume : 0f, fade * shopMusicVolume);
                if (!shopOpen && shopSource.isPlaying && shopSource.volume <= 0f) shopSource.Stop();
            }
        }

        /// <summary>The day is over and the shop opens: the bar songs fade out, the shop music fades in.</summary>
        public static void DayEnded()
        {
            if (!Instance || !Instance.barOpen) return;
            Instance.barOpen = false;
            Play(Instance.endOfDayClip);
        }

        /// <summary>A new day starts: the shop music fades out, the bar songs fade back in.</summary>
        public static void DayBegan()
        {
            if (Instance) Instance.barOpen = true;
        }

        // ------------------------------------------------------------------ sounds everywhere (2D)
        static void Play(AudioClip clip)
        {
            if (!Instance || !clip) return;
            Instance.sfxSource.PlayOneShot(clip);
            Played?.Invoke(new Sound(clip, false, Vector3.zero, 1f));
        }

        public static void PlayClick() => Play(Instance ? Instance.clickClip : null);
        public static void PlayError() => Play(Instance ? Instance.errorClip : null);
        public static void PlayShakerCapOn() => Play(Instance ? Instance.shakerCapOnClip : null);

        /// <summary>The cap coming off the shaker: the cap-on sound, a little lower.</summary>
        public static void PlayShakerCapOff()
        {
            if (!Instance || !Instance.shakerCapOnClip) return;
            Instance.pitchedSource.pitch = Instance.capOffPitch;
            Instance.pitchedSource.PlayOneShot(Instance.shakerCapOnClip);
            Played?.Invoke(new Sound(Instance.shakerCapOnClip, false, Vector3.zero, Instance.capOffPitch));
        }
        public static void PlayBell() => Play(Instance ? Instance.bellClip : null);
        public static void PlaySuccess() => Play(Instance ? Instance.successClip : null);
        public static void PlayShopPurchase() => Play(Instance ? Instance.shopPurchaseClip : null);

        // ------------------------------------------------------------------ sounds at a spot (3D)
        /// <summary>Plays a clip once at a point in the bar, from the next free emitter (or the oldest one).</summary>
        static void PlayAt(AudioClip clip, Vector3 at, float volume = 1f, float pitch = 1f, float fullVolumeWithin = -1f)
        {
            if (!Instance || !clip) return;
            var list = Instance.emitters;
            AudioSource src = null;
            for (int k = 0; k < list.Count && !src; k++)
            {
                var e = list[(Instance.nextEmitter + k) % list.Count];
                if (!e.isPlaying) src = e;
            }
            if (!src) src = list[Instance.nextEmitter];
            Instance.nextEmitter = (list.IndexOf(src) + 1) % list.Count;
            src.transform.position = at;
            src.clip = clip;
            src.volume = volume;
            src.pitch = pitch;
            src.minDistance = fullVolumeWithin > 0f ? fullVolumeWithin : Instance.spatialMinDistance;
            src.Play();
            Played?.Invoke(new Sound(clip, true, at, pitch));
        }

        public static void PlayCustomerEnter(Vector3 door) => PlayAt(Instance ? Instance.customerEnterClip : null, door);
        public static void PlayGlassShatter(Vector3 at) => PlayAt(Instance ? Instance.glassShatterClip : null, at);
        public static void PlayGlassSnap(Vector3 at) => PlayAt(Instance ? Instance.glassSnapClip : null, at);
        public static void PlayIcePour(Vector3 at) => PlayAt(Instance ? Instance.icePourClip : null, at);
        public static void PlayIceTray(Vector3 at) => PlayAt(Instance ? Instance.iceTrayClip : null, at);
        public static void PlayPop(Vector3 at) => PlayAt(Instance ? Instance.popClip : null, at);

        /// <summary>One step at a customer's feet, its pitch nudged a little at random.</summary>
        public static void PlayFootstep(Vector3 feet)
        {
            if (!Instance) return;
            float v = Instance.footstepPitchVariation;
            PlayAt(Instance.footstepClip, feet, Instance.footstepVolume, 1f + UnityEngine.Random.Range(-v, v), Instance.footstepFullVolumeDistance);
        }

        /// <summary>
        /// A hand or controller grabbed something: the distance-grab sound, unless the hand was right on the object. A
        /// grab through the far ray always counts, however close the object was.
        /// </summary>
        void OnHandGrabbed(SelectEnterEventArgs args)
        {
            if (!distanceGrabClip || args.interactableObject is not XRGrabInteractable grab) return;
            Vector3 hand = args.interactorObject.transform.position;
            if (IsFarGrab(args.interactorObject)) { PlayAt(distanceGrabClip, hand); return; }
            float nearest = float.MaxValue;
            foreach (var c in grab.colliders)
                if (c && c.enabled) nearest = Mathf.Min(nearest, Vector3.Distance(c.bounds.ClosestPoint(hand), hand));
            if (nearest == float.MaxValue) nearest = Vector3.Distance(grab.transform.position, hand);
            if (nearest > distanceGrabMinimum) PlayAt(distanceGrabClip, hand);
        }

        /// <summary>True when the interactor grabbed through its far ray (not by touching).</summary>
        public static bool IsFarGrab(UnityEngine.XR.Interaction.Toolkit.Interactors.IXRSelectInteractor interactor) => interactor switch
        {
            NearFarInteractor nf => nf.selectionRegion.Value == NearFarInteractor.Region.Far,
            XRRayInteractor => true,
            _ => false,
        };

        // ------------------------------------------------------------------ loops on a prop
        /// <summary>Creates a looping AudioSource on <paramref name="host"/> for continuous actions (pouring, shaking, stirring).</summary>
        public static AudioSource CreateLoopSource(GameObject host, AudioClip clip, float spatialBlend = 0.7f)
        {
            if (!host || !clip) return null;
            var src = host.AddComponent<AudioSource>();
            src.clip = clip;
            src.loop = true;
            src.playOnAwake = false;
            src.spatialBlend = spatialBlend;
            src.minDistance = 0.5f;
            src.maxDistance = 8f;
            return src;
        }

        /// <summary>Updates a looping AudioSource to play or stop, creating it lazily on first play.</summary>
        public static void SetLoopPlaying(GameObject host, ref AudioSource source, AudioClip clip, bool playing)
        {
            if (playing)
            {
                if (!source) source = CreateLoopSource(host, clip);
                if (source && !source.isPlaying) source.Play();
            }
            else if (source && source.isPlaying)
            {
                source.Stop();
            }
        }
    }
}
