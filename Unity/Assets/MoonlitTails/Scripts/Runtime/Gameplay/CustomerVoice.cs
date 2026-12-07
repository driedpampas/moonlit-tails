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
    /// It costs a millisecond or two per sentence and nothing between sentences: no per-frame audio code.
    /// </summary>
    public class CustomerVoice : MonoBehaviour
    {
        const int Rate = 22050;
        const float MaxSeconds = 4f;
        const int MaxHarmonics = 14;
        const float TopFrequency = 4200f;

        public VoiceSettings settings = new VoiceSettings();

        AudioSource source;
        AudioClip clip;
        float[] buffer;
        int written;
        System.Random rng;
        readonly List<Syllable> syllables = new List<Syllable>();
        readonly float[] amps = new float[MaxHarmonics];

        struct Syllable
        {
            public char vowel;
            public char onset;
            public float pauseAfter;   // seconds of silence after it
        }

        /// <summary>The seconds the last sentence takes to say.</summary>
        public float LastSeconds { get; private set; }

        public void Configure(VoiceSettings voice, string seedName)
        {
            settings = voice ?? new VoiceSettings();
            rng = new System.Random(seedName != null ? seedName.GetHashCode() : 1);
        }

        void EnsureAudio()
        {
            if (source) return;
            buffer = new float[(int)(Rate * MaxSeconds)];
            clip = AudioClip.Create("Voice " + name, buffer.Length, 1, Rate, false);
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.clip = clip;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 1f;
            source.maxDistance = 9f;
            if (rng == null) rng = new System.Random(name.GetHashCode());
        }

        /// <summary>Says a sentence (markup and mood tags are skipped).</summary>
        public void Say(string sentence)
        {
            if (!isActiveAndEnabled || string.IsNullOrEmpty(sentence)) return;
            EnsureAudio();
            int length = Render(Plain(sentence));
            if (length <= 0) return;
            if (written > length) Array.Clear(buffer, length, written - length);
            written = length;
            clip.SetData(buffer, 0);
            source.Stop();
            source.Play();
        }

        public void Stop() { if (source) source.Stop(); }

        /// <summary>The samples (22050 Hz, mono) a sentence makes, without playing it. For previews and tests.</summary>
        public float[] RenderSamples(string sentence)
        {
            EnsureAudio();
            int length = Render(Plain(sentence));
            var copy = new float[Mathf.Max(0, length)];
            Array.Copy(buffer, copy, copy.Length);
            return copy;
        }

        public const int SampleRate = Rate;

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

        static bool IsVowel(char c) => "aeiouy".IndexOf(c) >= 0;

        /// <summary>The syllables of a sentence, with the pauses after words and punctuation.</summary>
        void Cut(string text)
        {
            syllables.Clear();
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
                float pause = c == ' ' ? 0.03f : c == ',' || c == ';' || c == ':' ? 0.16f : c == '.' || c == '!' || c == '?' || c == '…' ? 0.12f : 0f;
                last.pauseAfter = Mathf.Max(last.pauseAfter, pause * (c == ' ' ? 1f : settings.pauseScale));
                syllables[syllables.Count - 1] = last;
            }
            // a word with no vowel ("hmm", "pfft") still gets a syllable
            if (syllables.Count == 0 && text.Length > 0) syllables.Add(new Syllable { vowel = 'u', onset = 'm' });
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

        float Jitter() => (float)(rng.NextDouble() * 2.0 - 1.0);

        int Render(string text)
        {
            Cut(text);
            var s = settings;
            string trimmed = text.TrimEnd();
            bool question = trimmed.EndsWith("?") || trimmed.EndsWith("?!") || trimmed.EndsWith("!?");
            bool exclaim = !question && trimmed.EndsWith("!");
            bool trailing = trimmed.EndsWith("...") || trimmed.EndsWith("…");
            float speed = exclaim ? 0.86f : trailing ? 1.15f : 1f;
            float syl = Mathf.Max(0.04f, s.syllableSeconds * speed);

            // fit the sentence into the buffer: long ones are said in a hurry rather than cut off
            float total = 0f;
            foreach (var y in syllables) total += syl + y.pauseAfter;
            if (total > MaxSeconds - 0.1f) syl *= (MaxSeconds - 0.1f) / total;

            int n = syllables.Count;
            int at = 0;
            double phase = 0;
            float prevF0 = 0f;
            float noiseState = 0f;
            for (int k = 0; k < n; k++)
            {
                var y = syllables[k];
                float p = n > 1 ? k / (float)(n - 1) : 1f;

                // the melody: letters set a step, the sentence type sets the shape at the end
                int code = (y.vowel - 'a') * 5 + (y.onset == ' ' ? 0 : (y.onset - 'a') * 3);
                float semis = ((code % 7) - 3) / 3f * s.pitchRange;
                semis += Jitter() * s.jitter;
                semis += (k % 2 == 0 ? 1f : -1f) * s.bounce * 0.5f;
                semis -= 1.2f * p;   // a gentle fall over any sentence
                if (question) semis += 7f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1f, p));
                else if (exclaim) semis += 2.5f - 1.5f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.7f, 1f, p));
                else semis -= 2.5f * s.endFall * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 1f, p));
                float f0 = s.pitch * Mathf.Pow(2f, semis / 12f);
                if (prevF0 <= 0f) prevF0 = f0;

                // the vowel's harmonic strengths, from its formants (shifted for this voice)
                var (f1, f2, f3) = Formants(y.vowel);
                f1 *= s.formantShift; f2 *= s.formantShift; f3 *= s.formantShift;
                int harmonics = Mathf.Clamp((int)(TopFrequency / f0), 1, MaxHarmonics);
                float tilt = Mathf.Lerp(1.6f, 0.7f, s.brightness);
                float sum = 0f;
                for (int h = 0; h < harmonics; h++)
                {
                    float f = f0 * (h + 1);
                    float g = Peak(f, f1, 110f) + 0.8f * Peak(f, f2, 150f) + 0.35f * Peak(f, f3, 220f);
                    amps[h] = (0.15f + g) / Mathf.Pow(h + 1, tilt);
                    sum += amps[h];
                }
                for (int h = 0; h < harmonics; h++) amps[h] /= Mathf.Max(0.001f, sum);

                // the consonant before it
                float last = k == n - 1 ? (question ? 1.5f : 1.25f) : 1f;   // the last syllable is drawn out a little
                int voiced = (int)(syl * last * Rate);
                int burst = 0;
                float hiss = 0f;
                switch (y.onset)
                {
                    case 's': case 'z': case 'f': case 'v': case 'h': case 'c': case 'x': case 'j': burst = (int)(0.035f * Rate); hiss = 0.5f; break;
                    case 'p': case 't': case 'k': case 'b': case 'd': case 'g': case 'q': burst = (int)(0.012f * Rate); hiss = 0.8f; break;
                }
                if (at + burst + voiced >= buffer.Length) break;
                for (int i = 0; i < burst; i++)
                {
                    float noise = Jitter();
                    float high = noise - noiseState;   // a crude high-pass: hiss, not rumble
                    noiseState = noise;
                    float env = Mathf.Sin(Mathf.PI * i / burst);
                    buffer[at++] = high * hiss * env * 0.25f;
                }

                // the vowel
                float rate = 5.5f + (float)rng.NextDouble();
                for (int i = 0; i < voiced; i++)
                {
                    float t = i / (float)voiced;
                    float glide = Mathf.Lerp(prevF0, f0, Mathf.Min(1f, t * 4f));   // slides in from the last syllable
                    float vib = Mathf.Pow(2f, s.vibrato * Mathf.Sin(2f * Mathf.PI * rate * (at / (float)Rate)) / 12f);
                    phase += 2.0 * Math.PI * glide * vib / Rate;
                    if (phase > 2.0 * Math.PI * 64) phase -= 2.0 * Math.PI * 64;
                    // every harmonic from one sin and one cos: sin((h+1)x) = 2cos(x)sin(hx) - sin((h-1)x)
                    float sx = (float)Math.Sin(phase), c2 = 2f * (float)Math.Cos(phase);
                    float prev = 0f, cur = sx, v = amps[0] * sx;
                    for (int h = 1; h < harmonics; h++)
                    {
                        float next = c2 * cur - prev;
                        prev = cur; cur = next;
                        v += amps[h] * cur;
                    }
                    v += Jitter() * s.breathiness * 0.35f;
                    float env = Mathf.Min(1f, t / 0.08f) * (t < 0.6f ? 1f : 1f - (t - 0.6f) / 0.4f);
                    buffer[at++] = v * env;
                }
                prevF0 = f0;
                int gap = (int)(y.pauseAfter * Rate);
                if (at + gap >= buffer.Length) break;
                Array.Clear(buffer, at, gap);
                at += gap;
            }

            // to a steady loudness
            float peak = 0f;
            for (int i = 0; i < at; i++) peak = Mathf.Max(peak, Mathf.Abs(buffer[i]));
            float gain = peak > 0f ? s.volume * (exclaim ? 1f : 0.85f) / peak : 0f;
            for (int i = 0; i < at; i++) buffer[i] *= gain;
            LastSeconds = at / (float)Rate;
            return at;
        }

        static float Peak(float f, float centre, float width)
        {
            float d = (f - centre) / width;
            return 1f / (1f + d * d);
        }
    }
}
