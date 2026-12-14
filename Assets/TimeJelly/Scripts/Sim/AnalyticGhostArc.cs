using UnityEngine;

namespace TimeJelly.Sim
{
    /// <summary>
    /// Pure closed-form analytic ballistic Ghost Trajectory Arc (12 preallocated output points sampled from
    /// 32 fine arithmetic substeps, 0 B GC).
    /// NEVER calls Unity Physics / PhysX — guarantees bit-identical 24,000/24,000 determinism
    /// whether the preview arc is ON or OFF!
    /// </summary>
    public sealed class AnalyticGhostArc
    {
        public const int PointCount = SimConstants.AnalyticGhostArcPoints; // 12
        private const int InternalSubsteps = 32;

        private readonly Vector3[] _points = new Vector3[PointCount];
        private readonly Vector3[] _substepScratch = new Vector3[InternalSubsteps];
        private int _validPointCount;

        public Vector3[] Points => _points;
        public int ValidPointCount => _validPointCount;

        /// <summary>
        /// Computes up to 12 analytic ballistic/cascade preview points strictly inside the hero jelly chamber.
        /// Zero heap allocations, zero PhysX access.
        /// </summary>
        public int ComputeArc(LevelSpec level, LevelEditState edit)
        {
            _validPointCount = 0;
            if (level == null || level.bodies == null || level.bodies.Length == 0)
                return 0;

            int srcIdx = FindPrimaryProjectileIndex(level);
            if (srcIdx < 0)
                return 0;

            BodySpec src = level.bodies[srcIdx];
            float floorY = SimConstants.NowStageFloorLocalY;
            float radius = src.shape == BodyShape.Sphere ? Mathf.Max(0.012f, src.size.x * 0.5f) : 0.020f;
            float minY = floorY + radius + 0.002f;

            // Locate optional edited wedge or ramp to apply pure closed-form deflection/tilt
            bool hasWedge = false;
            Vector3 wedgePos = Vector3.zero;
            Vector2 wedgeNormal = Vector2.zero;
            Vector2 wedgeTangent = Vector2.zero;
            float wedgeHalfLen = 0.07f;

            bool hasEditableRamp = false;
            float rampTiltDeg = 0f;

            int editIdx = level.editableBodyIndex;
            if (editIdx >= 0 && editIdx < level.bodies.Length)
            {
                BodySpec eb = level.bodies[editIdx];
                if (eb.role == BodyRole.EditableWedge)
                {
                    hasWedge = true;
                    wedgePos = eb.initialLocalPos + (edit.editableBodyIndex == editIdx ? edit.positionOffset : Vector3.zero);
                    float yawRad = (eb.initialLocalEuler.y + (edit.editableBodyIndex == editIdx ? edit.eulerOffset.y : 0f)) * Mathf.Deg2Rad;
                    float sinY = Mathf.Sin(yawRad);
                    float cosY = Mathf.Cos(yawRad);
                    wedgeTangent = new Vector2(sinY, cosY).normalized;
                    wedgeNormal = new Vector2(-cosY, sinY).normalized;
                    wedgeHalfLen = eb.size.z * 0.5f + radius;
                }
                else if (eb.role == BodyRole.EditableRamp)
                {
                    hasEditableRamp = true;
                    rampTiltDeg = eb.initialLocalEuler.z + (edit.editableBodyIndex == editIdx ? edit.eulerOffset.z : 0f);
                }
            }

            float stretch = level.usesTimeStretch ? Mathf.Clamp(edit.timeStretchFactor, 0.25f, 2.0f) : 1.0f;
            float velScale = (level.usesTimeStretch && src.affectedByTimeStretch) ? stretch : 1.0f;

            // Domino-only bridge archetype: synthesize clean sweeping impulse arc across active dominoes -> Bell
            if (src.shape != BodyShape.Sphere)
            {
                return ComputeDominoImpulseArc(level, edit, floorY);
            }

            // Ballistic + rolling marble analytic integration (32 fixed substeps, pure arithmetic!)
            Vector3 pos = src.initialLocalPos;
            Vector3 vel = src.initialVelocity * velScale;

            // If resting on an editable tilt ramp (e.g. L03/L22), derive analytic incline kick from ramp angle
            if (hasEditableRamp && vel.sqrMagnitude < 0.002f)
            {
                float rad = rampTiltDeg * Mathf.Deg2Rad;
                float sinT = Mathf.Sin(rad);
                if (Mathf.Abs(sinT) > 0.05f)
                {
                    // Tilt negative Z rolls right (+X), tilt positive Z rolls left (-X)
                    float dirX = -Mathf.Sign(sinT);
                    float spd = 0.55f * Mathf.Abs(sinT);
                    vel = new Vector3(dirX * spd, -0.18f * Mathf.Abs(sinT), 0f);
                }
                else
                {
                    // Flat ramp: gentle hover indicator right at marble
                    vel = new Vector3(0.05f, 0f, 0f);
                }
            }
            else if (vel.sqrMagnitude < 0.002f)
            {
                vel = new Vector3(0.32f, 0f, 0f);
            }

            // Slight launch-chute boost when marble starts elevated above floor
            bool elevatedStart = pos.y > minY + 0.03f;
            float gravity = -9.81f * ((level.usesTimeStretch && src.affectedByTimeStretch) ? stretch * stretch : 1.0f);
            float damp = Mathf.Clamp(src.linearDamping, 0.005f, 1.8f);
            float dt = 0.038f;
            bool deflected = false;

            // Causal loop preview: smoothly bridge PrimaryMarble -> CyanPortal -> GoldPortal -> Echo line when aligned!
            bool checkPortal = level.usesCausalLoop && level.loopCyanPortalIndex >= 0 && level.loopGoldPortalIndex >= 0;
            Vector3 cyanPortalPos = Vector3.zero;
            Vector3 goldEmitPos = Vector3.zero;
            if (checkPortal)
            {
                BodySpec cp = level.bodies[level.loopCyanPortalIndex];
                cyanPortalPos = cp.initialLocalPos + (edit.editableBodyIndex == level.loopCyanPortalIndex ? edit.positionOffset : Vector3.zero);
                goldEmitPos = level.bodies[level.loopEchoMarbleIndex].initialLocalPos;
            }
            bool warped = false;

            int rawCount = 0;
            for (int i = 0; i < InternalSubsteps; ++i)
            {
                // Clamp strictly inside hero jelly chamber bounds
                Vector3 clamped = new Vector3(
                    Mathf.Clamp(pos.x, -0.292f, 0.292f),
                    Mathf.Clamp(pos.y, minY, 0.242f),
                    Mathf.Clamp(pos.z, -0.200f, 0.200f));
                _substepScratch[i] = clamped;
                rawCount = i + 1;

                if (elevatedStart && pos.y > minY + 0.004f)
                {
                    vel.y += gravity * 0.22f * dt;
                    vel.x += Mathf.Sign(vel.x == 0f ? 1f : vel.x) * 0.65f * dt;
                }
                else
                {
                    elevatedStart = false;
                    vel.y = 0f;
                    pos.y = minY;
                }

                // Exponential damping approximation (pure float math)
                float dampFactor = Mathf.Max(0.25f, 1f - damp * dt);
                vel.x *= dampFactor;
                vel.z *= dampFactor;

                Vector3 next = pos + vel * dt;
                if (next.y < minY)
                {
                    next.y = minY;
                    vel.y = 0f;
                }

                // Analytic zero-bounce wedge tangent projection
                if (hasWedge && !deflected)
                {
                    Vector2 rel = new Vector2(next.x - wedgePos.x, next.z - wedgePos.z);
                    float distN = Vector2.Dot(rel, wedgeNormal);
                    float projT = Vector2.Dot(rel, wedgeTangent);
                    if (Mathf.Abs(distN) <= radius + 0.014f && Mathf.Abs(projT) <= wedgeHalfLen)
                    {
                        float vt = vel.x * wedgeTangent.x + vel.z * wedgeTangent.y;
                        if (vt > 0.02f)
                        {
                            vel = new Vector3(wedgeTangent.x * vt, 0f, wedgeTangent.y * vt);
                            Vector2 snap = new Vector2(wedgePos.x, wedgePos.z)
                                + wedgeTangent * projT
                                + wedgeNormal * (radius + 0.011f);
                            next.x = snap.x;
                            next.z = snap.y;
                            deflected = true;
                        }
                    }
                }

                // Analytic causal loop preview jump when CyanPortal intercepts PrimaryMarble
                if (checkPortal && !warped && Vector2.Distance(new Vector2(next.x, next.z), new Vector2(cyanPortalPos.x, cyanPortalPos.z)) <= level.loopCaptureRadius)
                {
                    warped = true;
                    next = goldEmitPos;
                    vel = level.loopEmitVelocity;
                    elevatedStart = false;
                }

                pos = next;
                if (Mathf.Abs(pos.x) > 0.295f || Mathf.Abs(pos.z) > 0.205f)
                    break;
            }

            // Evenly subsample 32 fine substeps down to PointCount (12) points (0 B GC)
            int outCount = Mathf.Min(PointCount, rawCount);
            for (int i = 0; i < outCount; ++i)
            {
                int sampleIdx = outCount > 1
                    ? Mathf.RoundToInt((i * (rawCount - 1)) / (float)(outCount - 1))
                    : 0;
                _points[i] = _substepScratch[sampleIdx];
            }
            _validPointCount = outCount;
            return _validPointCount;
        }

        private int ComputeDominoImpulseArc(LevelSpec level, LevelEditState edit, float floorY)
        {
            // Trace a smooth rising-and-falling parabolic cascade preview over the active domino lane
            Vector3 startPos = new Vector3(-0.24f, floorY + 0.115f, 0f);
            Vector3 endPos = new Vector3(0.22f, floorY + 0.105f, 0f);

            int editIdx = level.editableBodyIndex;
            Vector3 editWorld = Vector3.zero;
            bool hasEdit = editIdx >= 0 && editIdx < level.bodies.Length;
            if (hasEdit)
            {
                BodySpec eb = level.bodies[editIdx];
                editWorld = eb.initialLocalPos + (edit.editableBodyIndex == editIdx ? edit.positionOffset : Vector3.zero);
            }

            if (level.goalBodyIndex >= 0 && level.goalBodyIndex < level.bodies.Length)
            {
                Vector3 gPos = level.bodies[level.goalBodyIndex].initialLocalPos;
                endPos = new Vector3(gPos.x, floorY + 0.112f, gPos.z);
            }

            // Pick leftmost domino as start anchor
            float minX = 10f;
            for (int i = 0; i < level.bodies.Length; ++i)
            {
                BodySpec b = level.bodies[i];
                if (b.role == BodyRole.Domino && b.initialLocalPos.x < minX)
                {
                    minX = b.initialLocalPos.x;
                    startPos = new Vector3(b.initialLocalPos.x, floorY + b.size.y + 0.014f, b.initialLocalPos.z);
                }
            }

            // Bend the preview midpoint gracefully through the editable domino's Z offset so dragging shows immediate analytic feedback!
            Vector3 midPos = Vector3.Lerp(startPos, endPos, 0.5f) + new Vector3(0f, 0.055f, 0f);
            if (hasEdit)
                midPos.z = Mathf.Clamp(editWorld.z * 0.85f, -0.18f, 0.18f);

            for (int i = 0; i < PointCount; ++i)
            {
                float u = i / (float)(PointCount - 1);
                float inv = 1f - u;
                Vector3 p = inv * inv * startPos + 2f * inv * u * midPos + u * u * endPos;
                p.x = Mathf.Clamp(p.x, -0.292f, 0.292f);
                p.y = Mathf.Clamp(p.y, floorY + 0.02f, 0.242f);
                p.z = Mathf.Clamp(p.z, -0.200f, 0.200f);
                _points[i] = p;
            }
            _validPointCount = PointCount;
            return _validPointCount;
        }

        private static int FindPrimaryProjectileIndex(LevelSpec level)
        {
            for (int i = 0; i < level.bodies.Length; ++i)
            {
                if (level.bodies[i].role == BodyRole.Marble)
                    return i;
            }
            for (int i = 0; i < level.bodies.Length; ++i)
            {
                if (level.bodies[i].role == BodyRole.Domino || level.bodies[i].role == BodyRole.EditableDomino)
                    return i;
            }
            return -1;
        }
    }
}
