using TimeJelly.Sim;
using UnityEngine;

namespace TimeJelly.Visual
{
    /// <summary>
    /// Procedural Spatial-safe magnetic-tape audio synthesizer for TimeJelly v2.0.0.
    /// - Uses 16 pre-baked pooled AudioSources (wired at Editor time; 0 runtime Instantiate / AddComponent).
    /// - Pre-synthesizes 8 pentatonic forward chimes + 8 reversed magnetic-tape chimes + Gold Bell,
    ///   Paradox shimmer, High-Five harmonic, Wobble, and Pin Pop once at Start() (0 external audio, 0 B GC/frame).
    /// - Dragging the Now-Slice forward or backward scrubs through collision notes pinned at their X-time coordinate!
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class TimeJellyAudio : MonoBehaviour
    {
        private const int SampleRate = 44100;
        private const int PentatonicNoteCount = 8;

        // C5, D5, E5, G5, A5, C6, D6, E6 crystalline glass-marimba scale
        private static readonly float[] PentatonicHz =
        {
            523.25f, 587.33f, 659.25f, 783.99f,
            880.00f, 1046.50f, 1174.66f, 1318.51f
        };

        [Header("Pre-baked 16-Voice Spatial Pool (0 runtime allocation)")]
        public AudioSource[] voicePool;

        private AudioSource _uiSource;
        private readonly AudioClip[] _forwardNotes = new AudioClip[PentatonicNoteCount];
        private readonly AudioClip[] _reverseNotes = new AudioClip[PentatonicNoteCount];
        private AudioClip _wobbleClip;
        private AudioClip _solvedChimeClip;
        private AudioClip _goldBellClip;
        private AudioClip _paradoxChordClip;
        private AudioClip _highFiveClip;
        private AudioClip _unsolvedRippleClip;
        private AudioClip _pinPopClip;

        private int _voiceCursor;
        private float _lastNotePlayTime = -10f;

        private void Start()
        {
            _uiSource = GetComponent<AudioSource>();
            if (_uiSource != null)
            {
                _uiSource.playOnAwake = false;
                _uiSource.spatialBlend = 0f;
                _uiSource.volume = 0.65f;
            }

            if (voicePool != null)
            {
                for (int i = 0; i < voicePool.Length; ++i)
                {
                    if (voicePool[i] == null) continue;
                    voicePool[i].playOnAwake = false;
                    voicePool[i].loop = false;
                    voicePool[i].spatialBlend = 0.80f;
                    voicePool[i].minDistance = 0.35f;
                    voicePool[i].maxDistance = 5.0f;
                }
            }

            for (int i = 0; i < PentatonicNoteCount; ++i)
            {
                _forwardNotes[i] = BuildPentatonicGlassNote(PentatonicHz[i], reverse: false, i);
                _reverseNotes[i] = BuildPentatonicGlassNote(PentatonicHz[i], reverse: true, i);
            }

            _wobbleClip = BuildJellyWobbleClip();
            _solvedChimeClip = BuildAscendingChimeClip(solved: true, gold: false);
            _goldBellClip = BuildAscendingChimeClip(solved: true, gold: true);
            _unsolvedRippleClip = BuildAscendingChimeClip(solved: false, gold: false);
            _paradoxChordClip = BuildParadoxChordClip();
            _highFiveClip = BuildHighFiveChordClip();
            _pinPopClip = BuildPinPopClip();
        }

        /// <summary>
        /// Magnetic-tape spatial scrub: triggers every collision note crossed between prevTime and curTime
        /// using the 16 pre-baked pooled AudioSources positioned at each event's X-time coordinate (0 B GC).
        /// </summary>
        public void PlayTapeScrubCollisions(
            SimulationSnapshotBuffer snapshot,
            float prevTime,
            float curTime,
            float deltaSec,
            Transform stageRoot)
        {
            if (snapshot == null || snapshot.collisionCount <= 0)
                return;

            float dtSpan = curTime - prevTime;
            if (Mathf.Abs(dtSpan) < 0.002f)
                return;

            // Avoid flooding voices on huge jumps (e.g. level switch)
            if (Mathf.Abs(dtSpan) > 1.25f)
                return;

            bool forward = dtSpan >= 0f;
            float lowT = forward ? prevTime : curTime;
            float highT = forward ? curTime : prevTime;
            float scrubRate = deltaSec > 0.0005f ? Mathf.Abs(dtSpan) / deltaSec : 1.0f;
            float tapePitch = Mathf.Clamp(0.84f + scrubRate * 0.085f, 0.78f, 1.42f);

            int playedThisFrame = 0;
            for (int i = 0; i < snapshot.collisionCount && playedThisFrame < 3; ++i)
            {
                ref readonly CollisionEventRecord ev = ref snapshot.collisions[i];
                if (ev.time > lowT && ev.time <= highT)
                {
                    Vector3 worldPos = stageRoot != null
                        ? stageRoot.TransformPoint(ev.localPos)
                        : ev.localPos;
                    int noteIdx = Mathf.Abs(i + ev.bodyA) % PentatonicNoteCount;
                    float vol = Mathf.Clamp(0.24f + ev.impulse * 0.35f, 0.22f, 0.68f);
                    PlayPooledTapeNote(noteIdx, forward, tapePitch, vol, worldPos);
                    playedThisFrame++;
                }
            }
        }

        public void PlayPooledTapeNote(int noteIdx, bool forward, float pitch, float volume, Vector3 worldPos)
        {
            if (Time.unscaledTime - _lastNotePlayTime < 0.012f)
                return;

            int idx = ((noteIdx % PentatonicNoteCount) + PentatonicNoteCount) % PentatonicNoteCount;
            AudioClip clip = forward ? _forwardNotes[idx] : _reverseNotes[idx];
            if (clip == null) return;

            AudioSource voice = AcquirePooledVoice();
            if (voice == null) return;

            voice.transform.position = worldPos;
            voice.pitch = pitch;
            voice.volume = volume;
            voice.clip = clip;
            voice.Play();
            _lastNotePlayTime = Time.unscaledTime;
        }

        public void PlayJellyWobble()
        {
            if (_uiSource != null && _wobbleClip != null)
            {
                _uiSource.pitch = 1.0f;
                _uiSource.PlayOneShot(_wobbleClip, 0.55f);
            }
        }

        public void PlayCausalRipple(EndingType ending, bool goldBell = false)
        {
            if (_uiSource == null) return;
            AudioClip clip;
            float vol;
            switch (ending)
            {
                case EndingType.Paradox:
                    clip = _paradoxChordClip;
                    vol = 0.75f;
                    break;
                case EndingType.Bell:
                    clip = goldBell ? _goldBellClip : _solvedChimeClip;
                    vol = 0.85f;
                    break;
                default:
                    clip = _unsolvedRippleClip;
                    vol = 0.42f;
                    break;
            }
            if (clip != null)
            {
                _uiSource.pitch = 1.0f;
                _uiSource.PlayOneShot(clip, vol);
            }
        }

        public void PlayHighFiveChord()
        {
            if (_uiSource != null && _highFiveClip != null)
            {
                _uiSource.pitch = 1.0f;
                _uiSource.PlayOneShot(_highFiveClip, 0.90f);
            }
        }

        public void PlayScrubTick(float normalizedTime)
        {
            int noteIdx = Mathf.Clamp(Mathf.FloorToInt(normalizedTime * PentatonicNoteCount), 0, PentatonicNoteCount - 1);
            PlayPooledTapeNote(noteIdx, forward: true, pitch: 1.0f, volume: 0.28f, SimConstants.NowStageCenter);
        }

        public void PlayPinPop()
        {
            if (_uiSource != null && _pinPopClip != null)
            {
                _uiSource.pitch = 1.0f;
                _uiSource.PlayOneShot(_pinPopClip, 0.50f);
            }
        }

        private AudioSource AcquirePooledVoice()
        {
            if (voicePool == null || voicePool.Length == 0)
                return _uiSource;

            int len = voicePool.Length;
            for (int k = 0; k < len; ++k)
            {
                int i = (_voiceCursor + k) % len;
                AudioSource s = voicePool[i];
                if (s != null && !s.isPlaying)
                {
                    _voiceCursor = (i + 1) % len;
                    return s;
                }
            }

            AudioSource fallback = voicePool[_voiceCursor % len];
            _voiceCursor = (_voiceCursor + 1) % len;
            return fallback != null ? fallback : _uiSource;
        }

        // =========================================================================
        // In-House Procedural Waveform Synthesizers (0 external audio files)
        // =========================================================================

        private static AudioClip BuildPentatonicGlassNote(float freqHz, bool reverse, int idx)
        {
            const float duration = 0.28f;
            int samples = Mathf.RoundToInt(SampleRate * duration);
            var data = new float[samples];

            for (int i = 0; i < samples; ++i)
            {
                float t = i / (float)SampleRate;
                float attack = Mathf.Clamp01(t * 280f);
                float decay = Mathf.Exp(-t * 11.5f);
                float env = attack * decay;
                float sig = Mathf.Sin(2f * Mathf.PI * freqHz * t)
                          + 0.28f * Mathf.Sin(2f * Mathf.PI * freqHz * 2.0f * t) * Mathf.Exp(-t * 16f)
                          + 0.12f * Mathf.Sin(2f * Mathf.PI * freqHz * 3.01f * t) * Mathf.Exp(-t * 24f);
                data[i] = sig * env * 0.42f;
            }

            if (reverse)
            {
                for (int i = 0, j = samples - 1; i < j; ++i, --j)
                {
                    float tmp = data[i];
                    data[i] = data[j];
                    data[j] = tmp;
                }
            }

            var clip = AudioClip.Create(reverse ? $"TJ_RevNote_{idx}" : $"TJ_FwdNote_{idx}", samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildJellyWobbleClip()
        {
            const float duration = 0.22f;
            int samples = Mathf.RoundToInt(SampleRate * duration);
            var data = new float[samples];
            float phase = 0f;
            for (int i = 0; i < samples; ++i)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Exp(-t * 14f) * Mathf.Clamp01(t * 120f);
                float freq = 170f + 85f * Mathf.Sin(t * 36f) * Mathf.Exp(-t * 8f);
                phase += 2f * Mathf.PI * freq / SampleRate;
                data[i] = (Mathf.Sin(phase) * 0.7f + Mathf.Sin(phase * 2.02f) * 0.2f) * env * 0.6f;
            }

            var clip = AudioClip.Create("TJ_Wobble", samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildAscendingChimeClip(bool solved, bool gold)
        {
            float duration = solved ? (gold ? 0.92f : 0.72f) : 0.36f;
            int samples = Mathf.RoundToInt(SampleRate * duration);
            var data = new float[samples];

            float[] notes = !solved
                ? new[] { 440.00f, 349.23f }
                : (gold
                    ? new[] { 523.25f, 659.25f, 783.99f, 1046.50f, 1318.51f, 1567.98f }
                    : new[] { 523.25f, 659.25f, 783.99f, 987.77f, 1046.50f });
            float spacing = solved ? 0.064f : 0.085f;

            for (int n = 0; n < notes.Length; ++n)
            {
                float start = n * spacing;
                float f = notes[n];
                for (int i = 0; i < samples; ++i)
                {
                    float t = i / (float)SampleRate - start;
                    if (t < 0f) continue;
                    float attack = Mathf.Clamp01(t * 160f);
                    float decay = Mathf.Exp(-t * (solved ? 6.0f : 11f));
                    float env = attack * decay;
                    float harmonic = Mathf.Sin(2f * Mathf.PI * f * t)
                                   + 0.30f * Mathf.Sin(2f * Mathf.PI * f * 2f * t) * Mathf.Exp(-t * 12f)
                                   + 0.12f * Mathf.Sin(2f * Mathf.PI * f * 3f * t) * Mathf.Exp(-t * 18f);
                    data[i] += harmonic * env * (solved ? 0.23f : 0.22f);
                }
            }

            for (int i = 0; i < samples; ++i)
                data[i] = Mathf.Clamp(data[i], -0.92f, 0.92f);

            var clip = AudioClip.Create(gold ? "TJ_GoldBell" : (solved ? "TJ_SolvedChime" : "TJ_Ripple"), samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildParadoxChordClip()
        {
            const float duration = 0.65f;
            int samples = Mathf.RoundToInt(SampleRate * duration);
            var data = new float[samples];
            // Shimmering tritone-augmented temporal paradox resonance (C5 + F#5 + B5 + gliding shimmer)
            float[] freqs = { 523.25f, 739.99f, 987.77f };

            for (int i = 0; i < samples; ++i)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Clamp01(t * 45f) * Mathf.Exp(-t * 4.5f);
                float lfo = 1f + 0.012f * Mathf.Sin(t * 28f);
                float sum = 0f;
                for (int f = 0; f < freqs.Length; ++f)
                    sum += Mathf.Sin(2f * Mathf.PI * freqs[f] * lfo * t);
                data[i] = Mathf.Clamp(sum * env * 0.22f, -0.9f, 0.9f);
            }

            var clip = AudioClip.Create("TJ_ParadoxChord", samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildHighFiveChordClip()
        {
            const float duration = 1.05f;
            int samples = Mathf.RoundToInt(SampleRate * duration);
            var data = new float[samples];
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.50f, 1318.51f };

            for (int i = 0; i < samples; ++i)
            {
                float t = i / (float)SampleRate;
                float clapEnv = Mathf.Exp(-t * 32f) * Mathf.Clamp01(t * 600f);
                float clap = Mathf.Sin(2f * Mathf.PI * 340f * t) * clapEnv * 0.35f;
                float chordEnv = Mathf.Clamp01(t * 90f) * Mathf.Exp(-t * 3.2f);
                float chord = 0f;
                for (int n = 0; n < notes.Length; ++n)
                    chord += Mathf.Sin(2f * Mathf.PI * notes[n] * t) * (1f / (1f + n * 0.22f));
                data[i] = Mathf.Clamp(clap + chord * chordEnv * 0.18f, -0.92f, 0.92f);
            }

            var clip = AudioClip.Create("TJ_HighFiveChord", samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildPinPopClip()
        {
            const float duration = 0.14f;
            int samples = Mathf.RoundToInt(SampleRate * duration);
            var data = new float[samples];
            float phase = 0f;
            for (int i = 0; i < samples; ++i)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Exp(-t * 24f) * Mathf.Clamp01(t * 200f);
                float freq = Mathf.Lerp(420f, 760f, Mathf.Clamp01(t / duration));
                phase += 2f * Mathf.PI * freq / SampleRate;
                data[i] = Mathf.Sin(phase) * env * 0.5f;
            }

            var clip = AudioClip.Create("TJ_PinPop", samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
