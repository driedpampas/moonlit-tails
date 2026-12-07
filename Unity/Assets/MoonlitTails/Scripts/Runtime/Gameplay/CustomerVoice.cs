using System;
using System.Collections.Generic;
using UnityEngine;

namespace MoonlitTails.Gameplay
{
    /// <summary>How a character's gibberish voice sounds. Set per character on their Customer Profile.</summary>
    [Serializable]
    public class VoiceSettings
    {
        [Tooltip("Base pitch (Hz). About 120 is a deep voice, 350 a very high one.")]
        public float pitch = 240f;
        [Tooltip("Moves the vowel colour: above 1 sounds smaller and younger, below 1 bigger.")]
        public float formantShift = 1f;
        [Tooltip("Seconds per syllable: lower talks faster.")]
        public float syllableSeconds = 0.085f;
        [Tooltip("How far (semitones) each syllable's own pitch can sit from the base, set by its letters.")]
        public float pitchRange = 3f;
        [Tooltip("Random wobble on each syllable (semitones), so it never sounds mechanical.")]
        public float jitter = 0.6f;
        [Tooltip("Up-down hop between syllables (semitones): bouncy voices have more.")]
        public float bounce = 0.5f;
        [Tooltip("Vibrato depth (semitones).")]
        public float vibrato = 0.2f;
        [Tooltip("Breath noise mixed in: soft or raspy voices have more.")]
        [Range(0f, 1f)] public float breathiness = 0.1f;
        [Tooltip("How bright (buzzy) the tone is, from mellow to sharp.")]
        [Range(0f, 1f)] public float brightness = 0.5f;
        [Tooltip("Longer pauses at commas and full stops (dramatic speakers have more).")]
        public float pauseScale = 1f;
        [Tooltip("How far the pitch drops at the end of a statement (1 = normal; more sounds tired or sad).")]
        public float endFall = 1f;
        [Range(0f, 1f)] public float volume = 0.5f;
    }

    /// <summary>
    /// A character's "animal crossing" style voice, made from nothing: each sentence they say is turned into a quick
    /// string of syllable blips, synthesised once when the sentence shows and played from their head.
    ///
    /// How it works (the usual animalese recipe, with synthesis instead of recorded letters):
    /// - the sentence is cut into syllables (vowel groups); each gets a short consonant burst (hiss for s/f/h, click for
    ///   p/t/k, nothing for m/n/l/r) and a voiced vowel;
    /// - each syllable's pitch = the voice's base pitch + a step set by its letters (so the same word sounds the same)
    ///   + a little random wobble + a hop for bouncy voices + the sentence's melody: a statement falls at the end, a
    ///   question rises, an exclamation sits higher and runs faster; commas and full stops leave a pause;
    /// - the vowel is a handful of harmonics of that pitch, each as loud as the vowel's formants (a, e, i, o, u) let it be,
    ///   shifted per voice, with vibrato, a soft attack and decay, and some breath noise.
    ///
    /// Cost: the sound is made on a worker thread, so the game's frame never waits for it; the main thread only copies
    /// the finished samples into the clip. Nothing runs between sentences. To stay light, each syllable's harmonics are
    /// added up once into one 256-point cycle of its waveform (a wavetable), and every sample after that is a single
    /// table lookup: no sin, cos, pow or random calls per sample. Pitch and vibrato change every 32 samples, and the
    /// noise is a 3-line xorshift.
    /// </summary>
    public class CustomerVoice : MonoBehaviour
    {
        const int Rate = 16000;            // the voice has nothing above ~4 kHz, so 16 kHz loses nothing
        const float MaxSeconds = 4f;
        const int MaxHarmonics = 12;
        const float TopFrequency = 3800f;
        const int Block = 32;              // pitch, glide and vibrato are updated once per this many samples
        const int Table = 256;             // points in one cycle of a syllable's waveform

        public const int SampleRate = Rate;

        public VoiceSettings settings = new VoiceSettings();

        AudioSource source;
        AudioClip clip;
        float[] work;                      // the worker writes here; the clip is filled from it when it's done
        int lastLength;
        uint seed = 1;

        // the worker hand-off: one sentence renders at a time; a newer one waits in 'pending'
        volatile bool rendering, ready;
        int wanted, renderingJob, readyLength;
        uint readySeed;
        string pending;

        /// <summary>The seconds the last sentence takes to say.</summary>
        public float LastSeconds { get; private set; }

        public void Configure(VoiceSettings voice, string seedName)
        {
            settings = voice ?? new VoiceSettings();
            seed = Seed(seedName);
        }

        static uint Seed(string s)
        {
            uint h = 2166136261;   // FNV-1a: the same every run (string.GetHashCode isn't)
            if (s != null) foreach (char c in s) h = (h ^ c) * 16777619;
            return h == 0 ? 1u : h;
        }

        void EnsureAudio()
        {
            if (source) return;
            work = new float[(int)(Rate * MaxSeconds)];
            clip = AudioClip.Create("Voice " + name, work.Length, 1, Rate, false);
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.clip = clip;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 1f;
            source.maxDistance = 9f;
            if (seed == 1) seed = Seed(name);
        }

        /// <summary>Says a sentence (markup and mood tags are skipped). Returns at once: the sound is made on a worker.</summary>
        public void Say(string sentence)
        {
            if (!isActiveAndEnabled || string.IsNullOrEmpty(sentence)) return;
            EnsureAudio();
            wanted++;
            if (rendering) { pending = sentence; return; }   // starts as soon as the one being made is done
            StartRender(sentence);
        }

        public void Stop()
        {
            wanted++;   // anything still being made is thrown away
            pending = null;
            if (source) source.Stop();
        }

        void OnDisable() => Stop();

        void StartRender(string sentence)
        {
            var job = new Job { text = Plain(sentence), voice = Voice.From(settings), seed = seed, buffer = work, clearTo = lastLength };
            renderingJob = wanted;
            rendering = true;
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                try { readyLength = Render(job, out readySeed); }
                catch (Exception) { readyLength = 0; readySeed = job.seed; }
                ready = true;
            });
        }

        void Update()
        {
            if (!ready) return;
            ready = false;
            rendering = false;
            seed = readySeed;
            lastLength = readyLength;
            if (renderingJob == wanted && readyLength > 0)
            {
                clip.SetData(work, 0);
                LastSeconds = readyLength / (float)Rate;
                source.Stop();
                source.Play();
            }
            if (pending != null)
            {
                var next = pending;
                pending = null;
                StartRender(next);
            }
        }

        /// <summary>The samples (16 kHz, mono) a sentence makes, without playing it, on the calling thread. For previews and tests.</summary>
        public float[] RenderSamples(string sentence)
        {
            var buffer = new float[(int)(Rate * MaxSeconds)];
            int length = Render(new Job { text = Plain(sentence), voice = Voice.From(settings), seed = seed, buffer = buffer }, out seed);
            LastSeconds = length / (float)Rate;
            var copy = new float[Mathf.Max(0, length)];
            Array.Copy(buffer, copy, copy.Length);
            return copy;
        }

        static string Plain(string s)
        {
            var sb = new System.Text.StringBuilder(s.Length);
            int depth = 0;
            foreach (char ch in s)
            {
                if (ch == '<' || ch == '[') { depth++; continue; }
                if ((ch == '>' || ch == ']') && depth > 0) { depth--; continue; }
                if (depth == 0) sb.Append(ch);
            }
            return sb.ToString().Trim();
        }

        // ------------------------------------------------------------------ the synthesis (no Unity calls: runs on a worker)

        /// <summary>A copy of the settings, so editing them in the inspector never races the worker.</summary>
        struct Voice
        {
            public float pitch, formantShift, syllableSeconds, pitchRange, jitter, bounce, vibrato, breathiness, brightness, pauseScale, endFall, volume;
            public static Voice From(VoiceSettings s) => new Voice
            {
                pitch = s.pitch, formantShift = s.formantShift, syllableSeconds = s.syllableSeconds, pitchRange = s.pitchRange,
                jitter = s.jitter, bounce = s.bounce, vibrato = s.vibrato, breathiness = s.breathiness, brightness = s.brightness,
                pauseScale = s.pauseScale, endFall = s.endFall, volume = s.volume,
            };
        }

        struct Job
        {
            public string text;
            public Voice voice;
            public uint seed;
            public float[] buffer;
            public int clearTo;   // samples left over from the sentence before, zeroed so they don't play again
        }

        struct Syllable
        {
            public char vowel;
            public char onset;
            public float pauseAfter;   // seconds of silence after it
        }

        static bool IsVowel(char c) => c == 'a' || c == 'e' || c == 'i' || c == 'o' || c == 'u' || c == 'y';

        /// <summary>The syllables of a sentence, with the pauses after words and punctuation.</summary>
        static List<Syllable> Cut(string text, float pauseScale)
        {
            var syllables = new List<Syllable>(32);
            text = text.ToLowerInvariant();
            char onset = ' ';
            bool inVowel = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (char.IsLetter(c))
                {
                    bool v = IsVowel(c);
                    if (v && !inVowel) syllables.Add(new Syllable { vowel = c, onset = onset });
                    else if (!v) onset = c;
                    inVowel = v;
                    continue;
                }
                inVowel = false;
                onset = ' ';
                if (syllables.Count == 0 || c == '\'') continue;
                var last = syllables[syllables.Count - 1];
                float pause = c == ' ' ? 0.03f : c == ',' || c == ';' || c == ':' ? 0.16f : c == '.' || c == '!' || c == '?' || c == '\u2026' ? 0.12f : 0f;
                last.pauseAfter = Math.Max(last.pauseAfter, pause * (c == ' ' ? 1f : pauseScale));
                syllables[syllables.Count - 1] = last;
            }
            // a word with no vowel ("hmm", "pfft") still gets a syllable
            if (syllables.Count == 0 && text.Length > 0) syllables.Add(new Syllable { vowel = 'u', onset = 'm' });
            return syllables;
        }

        static (float f1, float f2, float f3) Formants(char v) => v switch
        {
            'a' => (780f, 1250f, 2600f),
            'e' => (520f, 1850f, 2600f),
            'i' => (320f, 2250f, 2900f),
            'y' => (330f, 2100f, 2800f),
            'o' => (520f, 950f, 2500f),
            _ => (360f, 850f, 2400f),   // u
        };

        /// <summary>xorshift32: a random number from -1 to 1 for the price of three shifts.</summary>
        static float Noise(ref uint x)
        {
            x ^= x << 13; x ^= x >> 17; x ^= x << 5;
            return (int)x * (1f / int.MaxValue);
        }

        static float SmoothStep(float a, float b, float v)
        {
            float t = Math.Clamp((v - a) / (b - a), 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        static int Render(Job job, out uint seedAfter)
        {
            var s = job.voice;
            var buffer = job.buffer;
            uint rng = job.seed;
            var syllables = Cut(job.text, s.pauseScale);
            string trimmed = job.text.TrimEnd();
            bool question = trimmed.EndsWith("?") || trimmed.EndsWith("?!") || trimmed.EndsWith("!?");
            bool exclaim = !question && trimmed.EndsWith("!");
            bool trailing = trimmed.EndsWith("...") || trimmed.EndsWith("\u2026");
            float speed = exclaim ? 0.86f : trailing ? 1.15f : 1f;
            float syl = Math.Max(0.04f, s.syllableSeconds * speed);

            // fit the sentence into the buffer: long ones are said in a hurry rather than cut off
            float total = 0f;
            foreach (var y in syllables) total += syl + y.pauseAfter;
            if (total > MaxSeconds - 0.1f) syl *= (MaxSeconds - 0.1f) / total;

            var amps = new float[MaxHarmonics];
            var table = new float[Table + 1];             // one cycle, plus the first point again so lookups needn't wrap
            float tilt = 1.6f + (0.7f - 1.6f) * s.brightness;
            float breath = s.breathiness * 0.35f;
            float vibDepth = s.vibrato * 0.0578f;          // semitones -> frequency ratio - 1 (ln 2 / 12), close enough for small depths
            const float TwoPiOverRate = (float)(2.0 * Math.PI / Rate);
            int n = syllables.Count;
            int at = 0;
            float phase = 0f;                              // where we are in the cycle, 0 to Table
            float prevF0 = 0f, noiseState = 0f, peak = 0f;
            float vibPhase = 0f;
            for (int k = 0; k < n; k++)
            {
                var y = syllables[k];
                float p = n > 1 ? k / (float)(n - 1) : 1f;

                // the melody: letters set a step, the sentence type sets the shape at the end
                int code = (y.vowel - 'a') * 5 + (y.onset == ' ' ? 0 : (y.onset - 'a') * 3);
                float semis = ((code % 7) - 3) / 3f * s.pitchRange;
                semis += Noise(ref rng) * s.jitter;
                semis += (k % 2 == 0 ? 1f : -1f) * s.bounce * 0.5f;
                semis -= 1.2f * p;   // a gentle fall over any sentence
                if (question) semis += 7f * SmoothStep(0.55f, 1f, p);
                else if (exclaim) semis += 2.5f - 1.5f * SmoothStep(0.7f, 1f, p);
                else semis -= 2.5f * s.endFall * SmoothStep(0.6f, 1f, p);
                float f0 = s.pitch * (float)Math.Pow(2.0, semis / 12.0);
                if (prevF0 <= 0f) prevF0 = f0;

                // the vowel's harmonic strengths, from its formants (shifted for this voice)
                var (f1, f2, f3) = Formants(y.vowel);
                f1 *= s.formantShift; f2 *= s.formantShift; f3 *= s.formantShift;
                int harmonics = Math.Clamp((int)(TopFrequency / f0), 1, MaxHarmonics);
                float sum = 0f;
                for (int h = 0; h < harmonics; h++)
                {
                    float f = f0 * (h + 1);
                    float g = Peak(f, f1, 110f) + 0.8f * Peak(f, f2, 150f) + 0.35f * Peak(f, f3, 220f);
                    amps[h] = (0.15f + g) / (float)Math.Pow(h + 1, tilt);
                    sum += amps[h];
                }
                float norm = 1f / Math.Max(0.001f, sum);
                for (int h = 0; h < harmonics; h++) amps[h] *= norm;

                // one cycle of this vowel's wave: all harmonics added up once here, not once per sample
                for (int j = 0; j < Table; j++)
                {
                    double x = 2.0 * Math.PI * j / Table;
                    // every harmonic from one sin and one cos: sin((h+1)x) = 2cos(x)sin(hx) - sin((h-1)x)
                    float sx = (float)Math.Sin(x), c2 = 2f * (float)Math.Cos(x);
                    float prev = 0f, cur = sx, v = amps[0] * sx;
                    for (int h = 1; h < harmonics; h++)
                    {
                        float next = c2 * cur - prev;
                        prev = cur; cur = next;
                        v += amps[h] * cur;
                    }
                    table[j] = v;
                }
                table[Table] = table[0];

                // the consonant before it
                float lastStretch = k == n - 1 ? (question ? 1.5f : 1.25f) : 1f;   // the last syllable is drawn out a little
                int voiced = (int)(syl * lastStretch * Rate);
                int burst = 0;
                float hiss = 0f;
                switch (y.onset)
                {
                    case 's': case 'z': case 'f': case 'v': case 'h': case 'c': case 'x': case 'j': burst = (int)(0.035f * Rate); hiss = 0.5f; break;
                    case 'p': case 't': case 'k': case 'b': case 'd': case 'g': case 'q': burst = (int)(0.012f * Rate); hiss = 0.8f; break;
                }
                if (at + burst + voiced >= buffer.Length) break;
                float invBurst = burst > 0 ? 1f / burst : 0f;
                for (int i = 0; i < burst; i++)
                {
                    float noise = Noise(ref rng);
                    float high = noise - noiseState;   // a crude high-pass: hiss, not rumble
                    noiseState = noise;
                    float x = i * invBurst;
                    float v = high * hiss * 4f * x * (1f - x) * 0.25f;   // a hump-shaped envelope
                    buffer[at++] = v;
                    peak = Math.Max(peak, Math.Abs(v));
                }

                // the vowel, in blocks: pitch and vibrato are set at the start of each block
                float vibStep = (5.5f + (Noise(ref rng) * 0.5f + 0.5f)) * TwoPiOverRate * Block;
                float invVoiced = 1f / voiced;
                for (int b = 0; b < voiced; b += Block)
                {
                    float t0 = b * invVoiced;
                    float glide = prevF0 + (f0 - prevF0) * Math.Min(1f, t0 * 4f);   // slides in from the last syllable
                    vibPhase += vibStep;
                    if (vibPhase > 6.2831853f) vibPhase -= 6.2831853f;
                    float f = glide * (1f + vibDepth * (float)Math.Sin(vibPhase));
                    float step = f * ((float)Table / Rate);
                    int end = Math.Min(voiced, b + Block);
                    for (int i = b; i < end; i++)
                    {
                        phase += step;
                        if (phase >= Table) phase -= Table;
                        int j = (int)phase;
                        float v = table[j] + (phase - j) * (table[j + 1] - table[j]);
                        if (breath > 0f) v += Noise(ref rng) * breath;
                        float t = i * invVoiced;
                        float env = Math.Min(1f, t * 12.5f) * (t < 0.6f ? 1f : (1f - t) * 2.5f);
                        v *= env;
                        buffer[at++] = v;
                        peak = Math.Max(peak, Math.Abs(v));
                    }
                }
                prevF0 = f0;
                int gap = (int)(y.pauseAfter * Rate);
                if (at + gap >= buffer.Length) break;
                Array.Clear(buffer, at, gap);
                at += gap;
            }

            // to a steady loudness
            float gain = peak > 0f ? s.volume * (exclaim ? 1f : 0.85f) / peak : 0f;
            for (int i = 0; i < at; i++) buffer[i] *= gain;
            if (job.clearTo > at) Array.Clear(buffer, at, job.clearTo - at);
            seedAfter = rng;
            return at;
        }

        static float Peak(float f, float centre, float width)
        {
            float d = (f - centre) / width;
            return 1f / (1f + d * d);
        }
    }
}
