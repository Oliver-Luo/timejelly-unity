using UnityEngine;

namespace TimeJelly.Input
{
    public enum InteractableKind
    {
        ScrubberBead = 0,
        EditableProp = 1,
        CollisionBead = 2,
        NowSlice = 3,
        ButtonNextLevel = 4,
        ButtonResetEdit = 5,
        ButtonCycleLevel = 6,
        ButtonRoadshow = 7,
        GrabPanelFreeze = 8,
        GrabPanelEnding = 9,
        GrabPanelPinned = 10,
        TwinSwitchA = 11,
        TwinSwitchB = 12,
        ButtonToggleSpace = 13
    }

    /// <summary>
    /// Marker component attached to pre-baked interactable objects in TimeJellyMain.unity.
    /// Every object carrying this component has a permanent, matching 3D Collider baked at Editor time.
    /// </summary>
    public sealed class TimeJellyInteractable : MonoBehaviour
    {
        public InteractableKind kind;
        public int slotIndex = -1;
    }
}
