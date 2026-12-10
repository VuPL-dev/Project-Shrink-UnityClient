using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.UI;
#endif

/// <summary>
/// Cầu nối Input đa năng cho Unity 6:
/// - Hoạt động mượt mà NGAY LẬP TỨC trên cả New Input System (activeInputHandler = 1),
///   Legacy Input Manager (0) lẫn chế độ Both (2) mà KHÔNG cần khởi động lại Unity Editor!
/// - Tự động chuyển đổi StandaloneInputModule sang InputSystemUIInputModule nếu tắt Legacy Input.
/// </summary>
public static class InputCompat
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void BootstrapEventSystemFix()
    {
        SceneManager.sceneLoaded -= OnSceneLoadedFixEventSystem;
        SceneManager.sceneLoaded += OnSceneLoadedFixEventSystem;
        FixEventSystemInActiveScene();
    }

    private static void OnSceneLoadedFixEventSystem(Scene scene, LoadSceneMode mode)
    {
        FixEventSystemInActiveScene();
    }

    private static void FixEventSystemInActiveScene()
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        StandaloneInputModule[] legacyModules = Object.FindObjectsByType<StandaloneInputModule>(FindObjectsSortMode.None);
        for (int i = 0; i < legacyModules.Length; i++)
        {
            if (legacyModules[i] == null) continue;
            GameObject go = legacyModules[i].gameObject;
            Object.Destroy(legacyModules[i]);
            if (go.GetComponent<InputSystemUIInputModule>() == null)
            {
                go.AddComponent<InputSystemUIInputModule>();
            }
        }
#endif
    }

    public static Vector3 MousePosition
    {
        get
        {
#if ENABLE_INPUT_SYSTEM
            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                Vector2 p = mouse.position.ReadValue();
                return new Vector3(p.x, p.y, 0f);
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            return Input.mousePosition;
#else
            return Vector3.zero;
#endif
        }
    }

    public static bool GetKey(KeyCode keyCode)
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            Key mapped = ToInputSystemKey(keyCode);
            if (mapped != Key.None && kb[mapped] != null && kb[mapped].isPressed)
                return true;
        }
        if (IsMouseKeyCode(keyCode, out int btn) && GetMouseButton(btn))
            return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKey(keyCode);
#else
        return false;
#endif
    }

    public static bool GetKeyDown(KeyCode keyCode)
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            Key mapped = ToInputSystemKey(keyCode);
            if (mapped != Key.None && kb[mapped] != null && kb[mapped].wasPressedThisFrame)
                return true;
        }
        if (IsMouseKeyCode(keyCode, out int btn) && GetMouseButtonDown(btn))
            return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(keyCode);
#else
        return false;
#endif
    }

    public static bool GetKeyUp(KeyCode keyCode)
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            Key mapped = ToInputSystemKey(keyCode);
            if (mapped != Key.None && kb[mapped] != null && kb[mapped].wasReleasedThisFrame)
                return true;
        }
        if (IsMouseKeyCode(keyCode, out int btn) && GetMouseButtonUp(btn))
            return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyUp(keyCode);
#else
        return false;
#endif
    }

    public static bool GetMouseButton(int button)
    {
#if ENABLE_INPUT_SYSTEM
        Mouse mouse = Mouse.current;
        if (mouse != null)
        {
            ButtonControl ctrl = button == 0 ? mouse.leftButton : (button == 1 ? mouse.rightButton : mouse.middleButton);
            if (ctrl != null && ctrl.isPressed)
                return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetMouseButton(button);
#else
        return false;
#endif
    }

    public static bool GetMouseButtonDown(int button)
    {
#if ENABLE_INPUT_SYSTEM
        Mouse mouse = Mouse.current;
        if (mouse != null)
        {
            ButtonControl ctrl = button == 0 ? mouse.leftButton : (button == 1 ? mouse.rightButton : mouse.middleButton);
            if (ctrl != null && ctrl.wasPressedThisFrame)
                return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetMouseButtonDown(button);
#else
        return false;
#endif
    }

    public static bool GetMouseButtonUp(int button)
    {
#if ENABLE_INPUT_SYSTEM
        Mouse mouse = Mouse.current;
        if (mouse != null)
        {
            ButtonControl ctrl = button == 0 ? mouse.leftButton : (button == 1 ? mouse.rightButton : mouse.middleButton);
            if (ctrl != null && ctrl.wasReleasedThisFrame)
                return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetMouseButtonUp(button);
#else
        return false;
#endif
    }

    public static bool GetJumpDown()
    {
        if (GetKeyDown(KeyCode.Space)) return true;
#if ENABLE_INPUT_SYSTEM
        Gamepad gp = Gamepad.current;
        if (gp != null && gp.buttonSouth.wasPressedThisFrame)
            return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetButtonDown("Jump")) return true;
#endif
        return false;
    }

    public static float GetAxisRaw(string axisName)
    {
        if (axisName == "Horizontal")
        {
            float h = 0f;
            if (GetKey(KeyCode.A) || GetKey(KeyCode.LeftArrow)) h -= 1f;
            if (GetKey(KeyCode.D) || GetKey(KeyCode.RightArrow)) h += 1f;
#if ENABLE_INPUT_SYSTEM
            if (Mathf.Abs(h) < 0.01f && Gamepad.current != null)
                h = Gamepad.current.leftStick.x.ReadValue();
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Mathf.Abs(h) < 0.01f)
                h = Input.GetAxisRaw("Horizontal");
#endif
            return Mathf.Clamp(h, -1f, 1f);
        }

        if (axisName == "Vertical")
        {
            float v = 0f;
            if (GetKey(KeyCode.S) || GetKey(KeyCode.DownArrow)) v -= 1f;
            if (GetKey(KeyCode.W) || GetKey(KeyCode.UpArrow)) v += 1f;
#if ENABLE_INPUT_SYSTEM
            if (Mathf.Abs(v) < 0.01f && Gamepad.current != null)
                v = Gamepad.current.leftStick.y.ReadValue();
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Mathf.Abs(v) < 0.01f)
                v = Input.GetAxisRaw("Vertical");
#endif
            return Mathf.Clamp(v, -1f, 1f);
        }

#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetAxisRaw(axisName);
#else
        return 0f;
#endif
    }

#if ENABLE_INPUT_SYSTEM
    private static bool IsMouseKeyCode(KeyCode kc, out int button)
    {
        switch (kc)
        {
            case KeyCode.Mouse0: button = 0; return true;
            case KeyCode.Mouse1: button = 1; return true;
            case KeyCode.Mouse2: button = 2; return true;
            default: button = 0; return false;
        }
    }

    private static Key ToInputSystemKey(KeyCode kc)
    {
        switch (kc)
        {
            case KeyCode.A: return Key.A;
            case KeyCode.B: return Key.B;
            case KeyCode.C: return Key.C;
            case KeyCode.D: return Key.D;
            case KeyCode.E: return Key.E;
            case KeyCode.F: return Key.F;
            case KeyCode.G: return Key.G;
            case KeyCode.H: return Key.H;
            case KeyCode.I: return Key.I;
            case KeyCode.J: return Key.J;
            case KeyCode.K: return Key.K;
            case KeyCode.L: return Key.L;
            case KeyCode.M: return Key.M;
            case KeyCode.N: return Key.N;
            case KeyCode.O: return Key.O;
            case KeyCode.P: return Key.P;
            case KeyCode.Q: return Key.Q;
            case KeyCode.R: return Key.R;
            case KeyCode.S: return Key.S;
            case KeyCode.T: return Key.T;
            case KeyCode.U: return Key.U;
            case KeyCode.V: return Key.V;
            case KeyCode.W: return Key.W;
            case KeyCode.X: return Key.X;
            case KeyCode.Y: return Key.Y;
            case KeyCode.Z: return Key.Z;

            case KeyCode.Alpha0: return Key.Digit0;
            case KeyCode.Alpha1: return Key.Digit1;
            case KeyCode.Alpha2: return Key.Digit2;
            case KeyCode.Alpha3: return Key.Digit3;
            case KeyCode.Alpha4: return Key.Digit4;
            case KeyCode.Alpha5: return Key.Digit5;
            case KeyCode.Alpha6: return Key.Digit6;
            case KeyCode.Alpha7: return Key.Digit7;
            case KeyCode.Alpha8: return Key.Digit8;
            case KeyCode.Alpha9: return Key.Digit9;

            case KeyCode.Keypad0: return Key.Numpad0;
            case KeyCode.Keypad1: return Key.Numpad1;
            case KeyCode.Keypad2: return Key.Numpad2;
            case KeyCode.Keypad3: return Key.Numpad3;
            case KeyCode.Keypad4: return Key.Numpad4;
            case KeyCode.Keypad5: return Key.Numpad5;
            case KeyCode.Keypad6: return Key.Numpad6;
            case KeyCode.Keypad7: return Key.Numpad7;
            case KeyCode.Keypad8: return Key.Numpad8;
            case KeyCode.Keypad9: return Key.Numpad9;

            case KeyCode.Space: return Key.Space;
            case KeyCode.Return: return Key.Enter;
            case KeyCode.KeypadEnter: return Key.NumpadEnter;
            case KeyCode.Escape: return Key.Escape;
            case KeyCode.Tab: return Key.Tab;
            case KeyCode.Backspace: return Key.Backspace;
            case KeyCode.LeftShift: return Key.LeftShift;
            case KeyCode.RightShift: return Key.RightShift;
            case KeyCode.LeftControl: return Key.LeftCtrl;
            case KeyCode.RightControl: return Key.RightCtrl;
            case KeyCode.LeftAlt: return Key.LeftAlt;
            case KeyCode.RightAlt: return Key.RightAlt;

            case KeyCode.UpArrow: return Key.UpArrow;
            case KeyCode.DownArrow: return Key.DownArrow;
            case KeyCode.LeftArrow: return Key.LeftArrow;
            case KeyCode.RightArrow: return Key.RightArrow;

            case KeyCode.F1: return Key.F1;
            case KeyCode.F2: return Key.F2;
            case KeyCode.F3: return Key.F3;
            case KeyCode.F4: return Key.F4;
            case KeyCode.F5: return Key.F5;
            case KeyCode.F6: return Key.F6;
            case KeyCode.F7: return Key.F7;
            case KeyCode.F8: return Key.F8;
            case KeyCode.F9: return Key.F9;
            case KeyCode.F10: return Key.F10;
            case KeyCode.F11: return Key.F11;
            case KeyCode.F12: return Key.F12;
            default: return Key.None;
        }
    }
#endif
}
