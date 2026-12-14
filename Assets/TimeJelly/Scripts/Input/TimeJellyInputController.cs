using ByteDance.PICO.SpatialAdapter;
using TimeJelly.Sim;
using TimeJelly.Visual;
using UnityEngine;
using UnityEngine.InputSystem.EnhancedTouch;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace TimeJelly.Input
{
    /// <summary>
    /// Zero-GC SpatialAdapter EnhancedTouch + SpatialInputSupport input controller for TimeJelly v2.0.0.
    /// Supports:
    /// - Pinch-dragging the glowing vertical Now-Slice plane or Scrubber Bead (O(1) pose table + magnetic-tape audio)
    /// - Single-hand nudging / tilting / stretching editable props (TranslateXZ, TiltZ, bidirectional TimeStretchX)
    /// - Two-hand pinch-spread / squeeze dilation on Chapter 2 Time Stretch levels (0.25x slow <-> 2.0x fast)
    /// - Independent 3D grabbing and repositioning of Freeze Control Panel, Ending/Codex Box, and Pinned Moment Boxes
    /// - Pulling/tapping collision beads to pin freeze-frame dioramas
    /// - L24 Twin Switch A/B direct interaction & 90s Roadshow trigger
    /// </summary>
    public sealed class TimeJellyInputController : MonoBehaviour
    {
        public TimeJellyStageController stageController;

        private struct ActiveDrag
        {
            public bool active;
            public int interactionId;
            public TimeJellyInteractable target;
            public Vector3 startPointerWorld;
            public Vector3 currentPointerWorld;
            public Vector3 startEditPosOffset;
            public Vector3 startEditEulerOffset;
            public Vector3 startPanelWorldPos;
            public float startScrubTime;
            public bool movedPastTapThreshold;
            public bool pinTriggeredDuringDrag;
        }

        private const int MaxSimultaneousDrags = 8;
        private const float TapDragThresholdMeters = 0.028f;
        private const float PullUpPinThresholdMeters = 0.045f;

        // Preallocated fixed array eliminates Dictionary enumerator/GC overhead per frame!
        private readonly ActiveDrag[] _drags = new ActiveDrag[MaxSimultaneousDrags];

        // Two-hand pinch-spread Time Stretch tracking (0 B GC)
        private bool _twoHandStretchActive;
        private float _twoHandStartDistance;
        private float _twoHandStartStretchFactor;

        private void OnEnable()
        {
            EnhancedTouchSupport.Enable();
        }

        private void OnDisable()
        {
            CancelAllDrags();
            EnhancedTouchSupport.Disable();
        }

        private void Update()
        {
            if (stageController == null || !stageController.IsBooted)
                return;

            var activeTouches = Touch.activeTouches;
            int touchCount = activeTouches.Count;
            for (int i = 0; i < touchCount; ++i)
            {
                SpatialInputState state = SpatialInputSupport.GetInputState(activeTouches[i]);
                int id = state.interactionId;
                if (id < 0) continue;

                switch (state.phase)
                {
                    case TouchPhase.Began:
                        HandleBegan(state, id);
                        break;
                    case TouchPhase.Moved:
                        HandleMoved(state, id);
                        break;
                    case TouchPhase.Ended:
                        HandleEnded(state, id, canceled: false);
                        break;
                    case TouchPhase.Canceled:
                    case TouchPhase.None:
                        HandleEnded(state, id, canceled: true);
                        break;
                }
            }

            UpdateTwoHandTimeStretchIfActive();
        }

        private int FindDragSlot(int interactionId)
        {
            for (int i = 0; i < MaxSimultaneousDrags; ++i)
            {
                if (_drags[i].active && _drags[i].interactionId == interactionId)
                    return i;
            }
            return -1;
        }

        private int AllocateDragSlot()
        {
            for (int i = 0; i < MaxSimultaneousDrags; ++i)
            {
                if (!_drags[i].active)
                    return i;
            }
            return -1;
        }

        private void HandleBegan(in SpatialInputState state, int interactionId)
        {
            GameObject hitGo = state.targetObject;
            if (hitGo == null)
                hitGo = SpatialInputSupport.GetTargetObject(interactionId);

            if (hitGo == null)
                return;

            TimeJellyInteractable interactable = hitGo.GetComponentInParent<TimeJellyInteractable>();
            if (interactable == null || !interactable.enabled)
                return;

            int existing = FindDragSlot(interactionId);
            if (existing >= 0)
                HandleEnded(state, interactionId, canceled: true);

            int slot = AllocateDragSlot();
            if (slot < 0)
                return;

            Vector3 panelStart = Vector3.zero;
            if (interactable.kind == InteractableKind.GrabPanelFreeze && stageController.controlsRoot != null)
                panelStart = stageController.controlsRoot.position;
            else if (interactable.kind == InteractableKind.GrabPanelEnding && stageController.endingBoxRoot != null)
                panelStart = stageController.endingBoxRoot.position;
            else if (interactable.kind == InteractableKind.GrabPanelPinned)
                panelStart = stageController.GetPinnedBoxWorldPosition(interactable.slotIndex);

            _drags[slot] = new ActiveDrag
            {
                active = true,
                interactionId = interactionId,
                target = interactable,
                startPointerWorld = state.currentPosition,
                currentPointerWorld = state.currentPosition,
                startEditPosOffset = stageController.CurrentEdit.positionOffset,
                startEditEulerOffset = stageController.CurrentEdit.eulerOffset,
                startPanelWorldPos = panelStart,
                startScrubTime = stageController.CurrentTime,
                movedPastTapThreshold = false,
                pinTriggeredDuringDrag = false
            };

            if (interactable.kind == InteractableKind.EditableProp)
            {
                stageController.BeginEditableDrag();
            }
            else if (interactable.kind == InteractableKind.GrabPanelFreeze ||
                     interactable.kind == InteractableKind.GrabPanelEnding ||
                     interactable.kind == InteractableKind.GrabPanelPinned)
            {
                stageController.audioController?.PlayPinPop();
            }
        }

        private void HandleMoved(in SpatialInputState state, int interactionId)
        {
            int slot = FindDragSlot(interactionId);
            if (slot < 0 || _drags[slot].target == null)
                return;

            ref ActiveDrag drag = ref _drags[slot];
            drag.currentPointerWorld = state.currentPosition;

            Vector3 delta = state.currentPosition - drag.startPointerWorld;
            if (delta.magnitude >= TapDragThresholdMeters)
                drag.movedPastTapThreshold = true;

            // If two-hand Time Stretch is active, let the bimanual handler drive dilation cleanly
            if (_twoHandStretchActive &&
                (drag.target.kind == InteractableKind.EditableProp || drag.target.kind == InteractableKind.NowSlice))
            {
                return;
            }

            switch (drag.target.kind)
            {
                case InteractableKind.ScrubberBead:
                {
                    if (stageController.timeRailRoot != null)
                    {
                        Vector3 localPt = stageController.timeRailRoot.InverseTransformPoint(state.currentPosition);
                        float t = stageController.RailLocalXToTime(localPt.x);
                        stageController.SetScrubTime(t, playAudioTicks: true);
                    }
                    else
                    {
                        float span = Mathf.Max(0.2f, stageController.ActiveRailHalfLength * 2f);
                        float deltaT = (delta.x / span) * SimConstants.TotalDuration;
                        stageController.SetScrubTime(drag.startScrubTime + deltaT, playAudioTicks: true);
                    }
                    break;
                }

                case InteractableKind.NowSlice:
                {
                    if (stageController.nowStageRoot != null)
                    {
                        Vector3 localPt = stageController.nowStageRoot.InverseTransformPoint(state.currentPosition);
                        float u = Mathf.InverseLerp(-0.285f, 0.285f, localPt.x);
                        stageController.SetScrubTime(u * SimConstants.TotalDuration, playAudioTicks: true);
                    }
                    else
                    {
                        float deltaT = (delta.x / SimConstants.NowStageWidth) * SimConstants.TotalDuration;
                        stageController.SetScrubTime(drag.startScrubTime + deltaT, playAudioTicks: true);
                    }
                    break;
                }

                case InteractableKind.EditableProp:
                {
                    LevelSpec level = stageController.CurrentLevel;
                    if (level != null)
                    {
                        BodySpec spec = level.bodies[level.editableBodyIndex];
                        Vector3 localDelta = stageController.nowStageRoot != null
                            ? stageController.nowStageRoot.InverseTransformVector(delta)
                            : delta;

                        if (spec.editMode == EditMode.TranslateXZ)
                        {
                            stageController.UpdateEditableDragOffset(
                                drag.startEditPosOffset + new Vector3(localDelta.x, 0f, localDelta.z),
                                Vector3.zero);
                        }
                        else if (spec.editMode == EditMode.TiltZ)
                        {
                            float angleDelta = delta.y * 260f;
                            stageController.UpdateEditableDragOffset(
                                Vector3.zero,
                                drag.startEditEulerOffset + new Vector3(0f, 0f, angleDelta));
                        }
                        else // Bidirectional TimeStretchX (+X slow 0.25x <-> -X fast 2.0x)
                        {
                            stageController.UpdateEditableDragOffset(
                                drag.startEditPosOffset + new Vector3(localDelta.x, 0f, 0f),
                                Vector3.zero);
                        }
                    }
                    break;
                }

                case InteractableKind.CollisionBead:
                {
                    if (!drag.pinTriggeredDuringDrag && delta.y >= PullUpPinThresholdMeters)
                    {
                        drag.pinTriggeredDuringDrag = true;
                        stageController.TogglePinCollisionBead(drag.target.slotIndex);
                    }
                    break;
                }

                case InteractableKind.GrabPanelFreeze:
                    stageController.MoveFreezeControlPanel(drag.startPanelWorldPos + delta);
                    break;

                case InteractableKind.GrabPanelEnding:
                    stageController.MoveEndingCodexPanel(drag.startPanelWorldPos + delta);
                    break;

                case InteractableKind.GrabPanelPinned:
                    stageController.MovePinnedBoxPanel(drag.target.slotIndex, drag.startPanelWorldPos + delta);
                    break;
            }
        }

        private void UpdateTwoHandTimeStretchIfActive()
        {
            LevelSpec level = stageController.CurrentLevel;
            if (level == null || !level.usesTimeStretch)
            {
                _twoHandStretchActive = false;
                return;
            }

            // Look for 2 active drags on EditableProp or NowSlice (bimanual stretch/squeeze gesture!)
            int first = -1;
            int second = -1;
            for (int i = 0; i < MaxSimultaneousDrags; ++i)
            {
                if (!_drags[i].active || _drags[i].target == null) continue;
                InteractableKind k = _drags[i].target.kind;
                if (k == InteractableKind.EditableProp || k == InteractableKind.NowSlice)
                {
                    if (first < 0) first = i;
                    else { second = i; break; }
                }
            }

            if (first >= 0 && second >= 0)
            {
                float dist = Vector3.Distance(_drags[first].currentPointerWorld, _drags[second].currentPointerWorld);
                if (!_twoHandStretchActive)
                {
                    _twoHandStretchActive = true;
                    _twoHandStartDistance = Mathf.Max(0.05f, dist);
                    _twoHandStartStretchFactor = stageController.CurrentEdit.timeStretchFactor;
                    stageController.BeginEditableDrag();
                }
                else
                {
                    // Spreading hands apart (+deltaDist) dilates time toward 0.25x slow-mo;
                    // squeezing hands together (-deltaDist) compresses time toward 2.0x fast-forward!
                    float deltaDist = dist - _twoHandStartDistance;
                    float factor = _twoHandStartStretchFactor;
                    if (deltaDist >= 0f)
                        factor = Mathf.Lerp(_twoHandStartStretchFactor, 0.25f, Mathf.Clamp01(deltaDist / 0.22f));
                    else
                        factor = Mathf.Lerp(_twoHandStartStretchFactor, 2.0f, Mathf.Clamp01(-deltaDist / 0.22f));

                    stageController.UpdateTwoHandTimeStretch(factor);
                }
            }
            else if (_twoHandStretchActive)
            {
                _twoHandStretchActive = false;
                stageController.EndEditableDrag();
            }
        }

        private void HandleEnded(in SpatialInputState state, int interactionId, bool canceled)
        {
            int slot = FindDragSlot(interactionId);
            if (slot < 0)
                return;

            ActiveDrag drag = _drags[slot];
            _drags[slot].active = false;
            _drags[slot].target = null;

            if (drag.target == null)
                return;

            switch (drag.target.kind)
            {
                case InteractableKind.EditableProp:
                    stageController.EndEditableDrag();
                    break;

                case InteractableKind.CollisionBead:
                    if (!canceled && !drag.movedPastTapThreshold && !drag.pinTriggeredDuringDrag)
                        stageController.TogglePinCollisionBead(drag.target.slotIndex);
                    break;

                case InteractableKind.ButtonNextLevel:
                case InteractableKind.ButtonCycleLevel:
                    if (!canceled && !drag.movedPastTapThreshold)
                        stageController.NextLevel();
                    break;

                case InteractableKind.ButtonResetEdit:
                    if (!canceled && !drag.movedPastTapThreshold)
                        stageController.ResetCurrentEdit();
                    break;

                case InteractableKind.ButtonRoadshow:
                    if (!canceled && !drag.movedPastTapThreshold)
                        stageController.RequestRoadshowMode();
                    break;

                case InteractableKind.ButtonToggleSpace:
                    if (!canceled && !drag.movedPastTapThreshold)
                        stageController.ToggleSpaceMode("ui_button");
                    break;

                case InteractableKind.TwinSwitchA:
                    if (!canceled && !drag.movedPastTapThreshold)
                        stageController.TriggerTwinSwitchA();
                    break;

                case InteractableKind.TwinSwitchB:
                    if (!canceled && !drag.movedPastTapThreshold)
                        stageController.TriggerTwinSwitchB();
                    break;
            }
        }

        private void CancelAllDrags()
        {
            _twoHandStretchActive = false;
            for (int i = 0; i < MaxSimultaneousDrags; ++i)
            {
                if (_drags[i].active)
                {
                    if (_drags[i].target != null && _drags[i].target.kind == InteractableKind.EditableProp && stageController != null)
                        stageController.EndEditableDrag();
                    _drags[i].active = false;
                    _drags[i].target = null;
                }
            }
        }
    }
}
