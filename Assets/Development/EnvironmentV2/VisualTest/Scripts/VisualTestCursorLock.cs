// TEST-ONLY helper for CozyWoodland_VisualTest.unity.
// The production PlayerMovement/CameraFollow only respond while the cursor is locked
// (normally handled by game managers that are intentionally absent from this test scene).
// Click in the Game view to lock; press Escape to release.
using UnityEngine;
using UnityEngine.InputSystem;

namespace Fyp.Development.EnvironmentV2.VisualTest
{
    public class VisualTestCursorLock : MonoBehaviour
    {
        void Update()
        {
            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }
    }
}
