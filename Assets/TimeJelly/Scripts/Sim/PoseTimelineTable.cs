using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace TimeJelly.Sim
{
    /// <summary>
    /// Compact 28-byte pose entry stored contiguously inside PoseTimelineTable.
    /// 492 pooled objects x 240 keyframes @ 30 Hz = 118,080 entries = 3,306,240 bytes (~3.15 MiB).
    /// Allocated strictly once at startup; scrubbing performs O(1) lookups with 0 B GC per frame.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct CompactPose
    {
        public Vector3 localPos;
        public Quaternion localRot;
    }

    /// <summary>
    /// Preallocated flat pose table supporting up to 492 pooled objects across 240 keyframes (30 Hz over 8.0s),
    /// plus a lightweight pre-edit Ghost Trajectory buffer for instant visual before/after comparison.
    ///
    /// Slot layout inside the 492-object flat table:
    /// - [0 .. 29]    : Now Stage physical bodies (30 slots)
    /// - [30 .. 45]   : Contact shadow discs (16 slots; localRot.x encodes baked disc radius)
    /// - [46 .. 125]  : Deterministic dust motes (80 slots; pre-baked once, zero trig during scrub!)
    /// - [126 .. 137] : Past-Self Ghost Avatar capsules (12 slots for L24)
    /// - [138 .. 491] : Pooled worldlines, miniature dioramas & auxiliary stage transforms (354 slots)
    /// </summary>
    public sealed class PoseTimelineTable
    {
        public const int BodySlotBase = 0;
        public const int ShadowSlotBase = 30;
        public const int DustSlotBase = 46;
        public const int GhostAvatarSlotBase = 126;

        public const int ObjectCapacity = SimConstants.PoseTableObjectCapacity; // 492
        public const int KeyframeCount = SimConstants.PoseTableKeyframeCount;   // 240

        private readonly CompactPose[] _table = new CompactPose[ObjectCapacity * KeyframeCount];

        // Pre-edit ghost trajectory cache for hero bodies (30 * 240 * 28 = ~201 KB, allocated once!)
        private readonly CompactPose[] _ghostBodyTable = new CompactPose[SimConstants.MaxBodies * KeyframeCount];
        private int _ghostBodyCount;
        private bool _hasGhostTrajectory;

        private int _bakedKeyframes;
        private int _activeBodyCount;
        private int _activeShadowCount;
        private bool _dustBaked;

        public int BakedKeyframes => _bakedKeyframes;
        public bool HasGhostTrajectory => _hasGhostTrajectory;
        public int GhostBodyCount => _ghostBodyCount;
        public int TableByteSize => _table.Length * 28;

        /// <summary>
        /// Snapshots the current body pose table into the pre-edit Ghost buffer (0 B GC).
        /// </summary>
        public void CaptureCurrentAsGhost(int bodyCount)
        {
            int count = Mathf.Clamp(bodyCount, 0, SimConstants.MaxBodies);
            _ghostBodyCount = count;
            for (int k = 0; k < KeyframeCount; ++k)
            {
                int srcBase = k * ObjectCapacity + BodySlotBase;
                int dstBase = k * SimConstants.MaxBodies;
                for (int b = 0; b < count; ++b)
                {
                    _ghostBodyTable[dstBase + b] = _table[srcBase + b];
                }
            }
            _hasGhostTrajectory = count > 0 && _bakedKeyframes > 0;
        }

        public void ClearGhost()
        {
            _hasGhostTrajectory = false;
            _ghostBodyCount = 0;
        }

        /// <summary>
        /// Pre-bakes all 80 deterministic dust motes across 240 keyframes once at boot,
        /// eliminating all Mathf.Sin/Cos/Euler calls during 60 FPS timeline scrubbing!
        /// </summary>
        public void BakeDustMotes(Vector3[] basePos, Vector3[] freq, Vector3[] phase, Vector3[] amp)
        {
            if (basePos == null) return;
            int count = Mathf.Min(basePos.Length, SimConstants.DustMoteCount);
            for (int k = 0; k < KeyframeCount; ++k)
            {
                float t = k * SimConstants.PoseTableDt;
                int rowBase = k * ObjectCapacity + DustSlotBase;
                for (int i = 0; i < count; ++i)
                {
                    Vector3 bp = basePos[i];
                    Vector3 fr = freq[i];
                    Vector3 ph = phase[i];
                    Vector3 am = amp[i];
                    float spin = (t * 48f + i * 17f) % 360f;
                    _table[rowBase + i] = new CompactPose
                    {
                        localPos = new Vector3(
                            bp.x + Mathf.Sin(t * fr.x + ph.x) * am.x,
                            bp.y + Mathf.Cos(t * fr.y + ph.y) * am.y,
                            bp.z + Mathf.Sin(t * fr.z + ph.z) * am.z),
                        localRot = Quaternion.Euler(spin * 0.5f, spin, 0f)
                    };
                }
            }
            _dustBaked = true;
        }

        /// <summary>
        /// Incrementally bakes keyframes [startKeyframe .. endKeyframeInclusive] from the 50 Hz
        /// SimulationSnapshotBuffer into the 30 Hz flat pose table (0 B GC).
        /// </summary>
        public void BakeFromSnapshotRange(
            SimulationSnapshotBuffer snapshot,
            LevelSpec level,
            int startKeyframe,
            int endKeyframeInclusive)
        {
            if (snapshot == null || level == null || snapshot.simulatedSteps <= 0)
                return;

            int kStart = Mathf.Clamp(startKeyframe, 0, KeyframeCount - 1);
            int kEnd = Mathf.Clamp(endKeyframeInclusive, kStart, KeyframeCount - 1);
            int bodies = Mathf.Clamp(snapshot.bodyCount, 0, SimConstants.MaxBodies);
            _activeBodyCount = bodies;

            int shadowCount = 0;
            for (int b = 0; b < bodies; ++b)
            {
                if (b != level.goalBodyIndex && !level.bodies[b].isKinematic && shadowCount < 16)
                    shadowCount++;
            }
            _activeShadowCount = shadowCount;

            for (int k = kStart; k <= kEnd; ++k)
            {
                float t = k * SimConstants.PoseTableDt;
                int rowBase = k * ObjectCapacity;
                int sIdx = 0;

                for (int b = 0; b < bodies; ++b)
                {
                    snapshot.SamplePoseAtTime(t, b, out Vector3 pos, out Quaternion rot);
                    _table[rowBase + BodySlotBase + b] = new CompactPose
                    {
                        localPos = pos,
                        localRot = rot
                    };

                    if (b != level.goalBodyIndex && !level.bodies[b].isKinematic && sIdx < 16)
                    {
                        BodySpec spec = level.bodies[b];
                        float heightAboveFloor = Mathf.Max(0f, pos.y - SimConstants.NowStageFloorLocalY);
                        float fade = Mathf.Clamp01(1f - heightAboveFloor * 2.4f);
                        float rad = fade > 0.05f ? Mathf.Max(spec.size.x, spec.size.z) * 1.15f * (0.65f + 0.35f * fade) : 0f;
                        _table[rowBase + ShadowSlotBase + sIdx] = new CompactPose
                        {
                            localPos = new Vector3(pos.x, SimConstants.NowStageFloorLocalY + 0.002f, pos.z),
                            localRot = new Quaternion(rad, 0f, 0f, 1f)
                        };
                        sIdx++;
                    }
                }
            }

            if (kEnd + 1 > _bakedKeyframes)
                _bakedKeyframes = kEnd + 1;
        }

        public void BakeFullFromSnapshot(SimulationSnapshotBuffer snapshot, LevelSpec level)
        {
            _bakedKeyframes = 0;
            BakeFromSnapshotRange(snapshot, level, 0, KeyframeCount - 1);
        }

        /// <summary>
        /// Instantaneous O(1) interpolated lookup for any pooled object slot (0 B GC).
        /// </summary>
        public void SampleSlot(int slotIndex, float time, out Vector3 pos, out Quaternion rot)
        {
            if (_bakedKeyframes <= 0 && !(slotIndex >= DustSlotBase && slotIndex < DustSlotBase + SimConstants.DustMoteCount && _dustBaked))
            {
                pos = Vector3.zero;
                rot = Quaternion.identity;
                return;
            }

            int maxKey = (slotIndex >= DustSlotBase && slotIndex < DustSlotBase + SimConstants.DustMoteCount)
                ? KeyframeCount - 1
                : Mathf.Max(0, _bakedKeyframes - 1);

            float fk = Mathf.Clamp(time * SimConstants.PoseTableHz, 0f, maxKey);
            int k0 = (int)fk;
            int k1 = k0 < maxKey ? k0 + 1 : k0;
            float frac = fk - k0;

            ref readonly CompactPose a = ref _table[k0 * ObjectCapacity + slotIndex];
            if (k0 == k1 || frac <= 0.0001f)
            {
                pos = a.localPos;
                rot = a.localRot;
                return;
            }

            ref readonly CompactPose b = ref _table[k1 * ObjectCapacity + slotIndex];
            pos = Vector3.LerpUnclamped(a.localPos, b.localPos, frac);
            rot = Quaternion.SlerpUnclamped(a.localRot, b.localRot, frac);
        }

        /// <summary>
        /// O(1) lookup for a pre-baked contact shadow disc (position + baked radius).
        /// </summary>
        public void SampleShadow(int shadowIndex, float time, out Vector3 localPos, out float radius)
        {
            if (_bakedKeyframes <= 0 || shadowIndex < 0 || shadowIndex >= _activeShadowCount)
            {
                localPos = new Vector3(0f, SimConstants.NowStageFloorLocalY + 0.002f, 0f);
                radius = 0f;
                return;
            }

            int maxKey = Mathf.Max(0, _bakedKeyframes - 1);
            float fk = Mathf.Clamp(time * SimConstants.PoseTableHz, 0f, maxKey);
            int k0 = (int)fk;
            int k1 = k0 < maxKey ? k0 + 1 : k0;
            float frac = fk - k0;

            ref readonly CompactPose a = ref _table[k0 * ObjectCapacity + ShadowSlotBase + shadowIndex];
            if (k0 == k1 || frac <= 0.0001f)
            {
                localPos = a.localPos;
                radius = a.localRot.x;
                return;
            }

            ref readonly CompactPose b = ref _table[k1 * ObjectCapacity + ShadowSlotBase + shadowIndex];
            localPos = Vector3.LerpUnclamped(a.localPos, b.localPos, frac);
            radius = Mathf.LerpUnclamped(a.localRot.x, b.localRot.x, frac);
        }

        /// <summary>
        /// Direct keyframe read of the pre-edit Ghost trajectory for drawing Ghost Worldlines (0 B GC).
        /// </summary>
        public CompactPose GetGhostBodyPose(int keyframe, int bodyIndex)
        {
            int k = Mathf.Clamp(keyframe, 0, KeyframeCount - 1);
            int b = Mathf.Clamp(bodyIndex, 0, SimConstants.MaxBodies - 1);
            return _ghostBodyTable[k * SimConstants.MaxBodies + b];
        }

        /// <summary>
        /// Direct keyframe read of the live body pose table (0 B GC).
        /// </summary>
        public CompactPose GetBodyPoseAtKeyframe(int keyframe, int bodyIndex)
        {
            int k = Mathf.Clamp(keyframe, 0, Mathf.Max(0, _bakedKeyframes - 1));
            int b = Mathf.Clamp(bodyIndex, 0, SimConstants.MaxBodies - 1);
            return _table[k * ObjectCapacity + BodySlotBase + b];
        }

        public int ActiveBodyCount => _activeBodyCount;
        public int ActiveShadowCount => _activeShadowCount;
    }
}
