using UnityEngine;

namespace MoonlitTails.Gameplay
{
    /// <summary>
    /// Plays the bar's looping background music and sound effects.
    /// Lives on the Drink Game object in the bar scene, with clips assigned in the Inspector.
    /// </summary>
    public class BarAudio : MonoBehaviour
    {
        public static BarAudio Instance { get; private set; }

        [Header("Music")]
        [SerializeField] AudioClip musicClip;
        [Range(0f, 1f)]
        [SerializeField] float musicVolume = 0.2f;

        [Header("Sound Effects")]
        [SerializeField] AudioClip clickClip;
        [SerializeField] AudioClip errorClip;
        [SerializeField] AudioClip pourClip;
        [SerializeField] AudioClip shakeClip;
        [SerializeField] AudioClip shakerCapOnClip;
        [SerializeField] AudioClip stirClip;
        [SerializeField] AudioClip bellClip;
        [SerializeField] AudioClip successClip;

        AudioSource musicSource;
        AudioSource sfxSource;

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

            musicSource = gameObject.AddComponent<AudioSource>();
            musicSource.clip = musicClip;
            musicSource.loop = true;
            musicSource.volume = musicVolume;
            musicSource.spatialBlend = 0f;
            musicSource.playOnAwake = false;
            if (musicClip) musicSource.Play();

            sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.loop = false;
            sfxSource.spatialBlend = 0f;
            sfxSource.playOnAwake = false;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public static void PlayClick()
        {
            if (Instance && Instance.clickClip) Instance.sfxSource.PlayOneShot(Instance.clickClip);
        }

        public static void PlayError()
        {
            if (Instance && Instance.errorClip) Instance.sfxSource.PlayOneShot(Instance.errorClip);
        }

        public static void PlayShakerCapOn()
        {
            if (Instance && Instance.shakerCapOnClip) Instance.sfxSource.PlayOneShot(Instance.shakerCapOnClip);
        }

        public static void PlayBell()
        {
            if (Instance && Instance.bellClip) Instance.sfxSource.PlayOneShot(Instance.bellClip);
        }

        public static void PlaySuccess()
        {
            if (Instance && Instance.successClip) Instance.sfxSource.PlayOneShot(Instance.successClip);
        }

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
