using System;
using UnityEngine;

namespace TimeJelly.Sim
{
    [Serializable]
    public struct PlayerPoseSample
    {
        public Vector3 headWorldPos;
        public Quaternion headWorldRot;
        public Vector3 reachHandWorldPos;
        public bool valid;
    }

    /// <summary>
    /// Preallocated 240-slot ring buffer sampling player head & reaching-hand pose at 30 Hz for 8.0 seconds.
    /// Drives L24 "High-Five Your Past Self" with 0 B GC per frame!
    /// </summary>
    public sealed class PastSelfPoseRecorder
    {
        public const int SampleCapacity = SimConstants.PoseTableKeyframeCount; // 240 slots @ 30 Hz = 8.0s
        public const float SampleInterval = SimConstants.PoseTableDt;          // 0.033333s

        private readonly PlayerPoseSample[] _liveBuffer = new PlayerPoseSample[SampleCapacity];
        private readonly PlayerPoseSample[] _playbackBuffer = new PlayerPoseSample[SampleCapacity];

        private int _writeIndex;
        private int _liveCount;
        private float _accumTimer;
        private bool _hasPlayback;
        private float _playbackTime;

        public bool HasPlayback => _hasPlayback;
        public int LiveSampleCount => _liveCount;
        public float PlaybackTime => _playbackTime;

        public void ResetAll()
        {
            _writeIndex = 0;
            _liveCount = 0;
            _accumTimer = 0f;
            _hasPlayback = false;
            _playbackTime = 0f;
            for (int i = 0; i < SampleCapacity; ++i)
            {
                _liveBuffer[i].valid = false;
                _playbackBuffer[i].valid = false;
            }
        }

        /// <summary>
        /// Samples live head/hand pose at 30 Hz into the preallocated ring buffer (0 B GC).
        /// </summary>
        public void TickRecord(float dt, Vector3 headPos, Quaternion headRot, Vector3 reachHandPos)
        {
            _accumTimer += dt;
            if (_accumTimer < SampleInterval && _liveCount > 0)
                return;

            while (_accumTimer >= SampleInterval)
                _accumTimer -= SampleInterval;

            _liveBuffer[_writeIndex] = new PlayerPoseSample
            {
                headWorldPos = headPos,
                headWorldRot = headRot,
                reachHandWorldPos = reachHandPos,
                valid = true
            };
            _writeIndex = (_writeIndex + 1) % SampleCapacity;
            if (_liveCount < SampleCapacity)
                _liveCount++;
        }

        /// <summary>
        /// Freezes the last 8 seconds of player movement into the playback ghost buffer (0 B GC).
        /// If the player has not walked far enough yet (e.g. seated / automated showcase),
        /// seeds a lifelike rehearsed walk to Switch A so the Cyan Ghost is immediately tangible!
        /// </summary>
        public void CommitLiveToPlayback(bool fallbackRehearsedWalkIfShort = true)
        {
            if (_liveCount < 15 && fallbackRehearsedWalkIfShort)
            {
                SeedRehearsedSwitchAWalk();
                return;
            }

            int start = _liveCount == SampleCapacity ? _writeIndex : 0;
            for (int i = 0; i < SampleCapacity; ++i)
            {
                int src = (start + Mathf.Min(i, _liveCount - 1)) % SampleCapacity;
                _playbackBuffer[i] = _liveBuffer[src];
            }
            _hasPlayback = true;
            _playbackTime = 0f;
        }

        /// <summary>
        /// Populates the 240-slot playback buffer with a graceful hovering motion cleanly OUTSIDE
        /// the chamber's left wall (Unity x=-0.49m, y=1.43m, z=+1.06m -> PICO z=-1.06m),
        /// clear of both the chamber wall and left menu panel, reaching toward Switch A!
        /// </summary>
        public void SeedRehearsedSwitchAWalk()
        {
            Vector3 anchor = SimConstants.PastSelfAnchorWorldPos;
            Vector3 swA = SimConstants.TwinSwitchAWorldPos;
            for (int i = 0; i < SampleCapacity; ++i)
            {
                float t = i * SampleInterval;
                float sway = Mathf.Sin(t * 1.8f) * 0.012f;
                float hover = Mathf.Sin(t * 2.6f) * 0.014f;

                // Strictly outside left chamber wall (x in [-0.502..-0.478], silhouette width 0.26m -> maxX <= -0.348 < -0.312!)
                float x = anchor.x + sway;
                float y = anchor.y + hover;
                float z = anchor.z;

                float highFiveWave = Mathf.Sin(t * 3.6f) * 0.018f;
                Vector3 handPos = new Vector3(swA.x, swA.y + 0.06f + highFiveWave, swA.z);

                // Face 3/4 gracefully toward Switch A and the viewer so the sculpted silhouette reads unmistakably
                Quaternion rot = Quaternion.Euler(0f, 152f + Mathf.Sin(t * 1.4f) * 4f, 0f);

                _playbackBuffer[i] = new PlayerPoseSample
                {
                    headWorldPos = new Vector3(x, y, z),
                    headWorldRot = rot,
                    reachHandWorldPos = handPos,
                    valid = true
                };
            }
            _hasPlayback = true;
            _playbackTime = 0f;
        }

        public void SetPlaybackTime(float t)
        {
            _playbackTime = Mathf.Clamp(t, 0f, SimConstants.TotalDuration);
        }

        public void AdvancePlayback(float dt)
        {
            if (!_hasPlayback) return;
            _playbackTime += dt;
            if (_playbackTime > SimConstants.TotalDuration)
                _playbackTime -= SimConstants.TotalDuration;
        }

        /// <summary>
        /// O(1) interpolated pose query for the Cyan Past-Self Ghost at time t (0 B GC).
        /// </summary>
        public bool SamplePlayback(float t, out PlayerPoseSample sample)
        {
            if (!_hasPlayback)
            {
                sample = default;
                return false;
            }

            float fIdx = Mathf.Clamp(t * SimConstants.PoseTableHz, 0f, SampleCapacity - 1);
            int i0 = (int)fIdx;
            int i1 = i0 < SampleCapacity - 1 ? i0 + 1 : i0;
            float frac = fIdx - i0;

            ref readonly PlayerPoseSample a = ref _playbackBuffer[i0];
            if (i0 == i1 || frac <= 0.0001f)
            {
                sample = a;
                return a.valid;
            }

            ref readonly PlayerPoseSample b = ref _playbackBuffer[i1];
            sample = new PlayerPoseSample
            {
                headWorldPos = Vector3.LerpUnclamped(a.headWorldPos, b.headWorldPos, frac),
                headWorldRot = Quaternion.SlerpUnclamped(a.headWorldRot, b.headWorldRot, frac),
                reachHandWorldPos = Vector3.LerpUnclamped(a.reachHandWorldPos, b.reachHandWorldPos, frac),
                valid = a.valid && b.valid
            };
            return sample.valid;
        }
    }
}
