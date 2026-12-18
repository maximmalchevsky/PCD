using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Task4_5
{
    public class CameraController : MonoBehaviour
    {
        public Camera[] cameras;
        public string[] cameraNames;
        public int activeIndex = 0;

        void Start()
        {
            UpdateActiveCamera();
        }

        void Update()
        {
            if (Task12_16.DieselInspection.InputBlocked) return;
            if (Task12_16.VehicleBase.GetActiveVehicle() != null) return;
            bool toggleKey = Input.GetKeyDown(KeyCode.V) || Input.GetKeyDown(KeyCode.C) || Input.GetKeyDown(KeyCode.Tab);
            int pressedNum = -1;
            for (int k = 0; k < 9; k++)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1 + k) || Input.GetKeyDown(KeyCode.Keypad1 + k))
                {
                    pressedNum = k;
                    break;
                }
            }

#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null)
            {
                toggleKey |= Keyboard.current.vKey.wasPressedThisFrame || Keyboard.current.cKey.wasPressedThisFrame || Keyboard.current.tabKey.wasPressedThisFrame;
                if (Keyboard.current.digit1Key.wasPressedThisFrame || Keyboard.current.numpad1Key.wasPressedThisFrame) pressedNum = 0;
                else if (Keyboard.current.digit2Key.wasPressedThisFrame || Keyboard.current.numpad2Key.wasPressedThisFrame) pressedNum = 1;
                else if (Keyboard.current.digit3Key.wasPressedThisFrame || Keyboard.current.numpad3Key.wasPressedThisFrame) pressedNum = 2;
                else if (Keyboard.current.digit4Key.wasPressedThisFrame || Keyboard.current.numpad4Key.wasPressedThisFrame) pressedNum = 3;
            }
#endif

            if (toggleKey && cameras != null && cameras.Length > 0)
            {
                activeIndex = (activeIndex + 1) % cameras.Length;
                UpdateActiveCamera();
            }
            else if (pressedNum >= 0 && cameras != null && pressedNum < cameras.Length)
            {
                SwitchTo(pressedNum);
            }
        }

        public void SwitchTo(int index)
        {
            if (cameras != null && index >= 0 && index < cameras.Length)
            {
                activeIndex = index;
                UpdateActiveCamera();
            }
        }

        public void UpdateActiveCamera()
        {
            if (cameras == null || cameras.Length == 0) return;

            for (int i = 0; i < cameras.Length; i++)
            {
                if (cameras[i] != null)
                {
                    bool isActive = (i == activeIndex);
                    cameras[i].enabled = isActive;
                    cameras[i].gameObject.SetActive(isActive);
                    cameras[i].depth = isActive ? 100f : -100f;
                    if (isActive)
                    {
                        cameras[i].tag = "MainCamera";
                    }
                    AudioListener listener = cameras[i].GetComponent<AudioListener>();
                    if (listener != null)
                    {
                        listener.enabled = isActive;
                    }
                }
            }

            if (activeIndex == 0)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            else
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        public string GetCurrentCameraName()
        {
            if (cameraNames != null && activeIndex < cameraNames.Length)
            {
                return cameraNames[activeIndex];
            }
            return "Камера " + (activeIndex + 1);
        }

        public int GetActiveIndex()
        {
            return activeIndex;
        }

        void OnGUI()
        {
            if (Task12_16.DieselInspection.InputBlocked) return;
            if (Task12_16.VehicleBase.GetActiveVehicle() != null) return;
            if (cameras == null || cameras.Length == 0) return;
            const float gap = 5f;
            const float margin = 20f;
            Rect safe = Screen.safeArea;
            float available = Mathf.Max(1f, safe.width - margin * 2f);
            int columns = Mathf.Clamp(Mathf.FloorToInt((available + gap) / 150f), 1, cameras.Length);
            float width = Mathf.Min(154f, (available + gap) / columns - gap);
            float left = safe.xMax - margin - columns * (width + gap) + gap;
            float top = Screen.height - safe.yMax + 32f;
            GUIStyle style = new GUIStyle(GUI.skin.button) { fontSize = 15, wordWrap = true };
            for (int i = 0; i < cameras.Length; i++)
            {
                string title = (cameraNames != null && i < cameraNames.Length) ? cameraNames[i] : ("Кам " + (i + 1));
                Rect button = new Rect(left + (i % columns) * (width + gap), top + (i / columns) * 43f, width, 38f);
                style.fontStyle = activeIndex == i ? FontStyle.Bold : FontStyle.Normal;
                if (GUI.Button(button, $"[{i + 1}] {title}", style)) SwitchTo(i);
            }
        }
    }
}
