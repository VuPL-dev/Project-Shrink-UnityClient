using UnityEngine;

namespace ProjectShrink.Room5
{
    /// <summary>
    /// Điểm tương tác nhấn [E] cho Công tắc tắt Laser Tầng 1 (Sequence) và Trạm An Ninh Trung Tâm (Circuit).
    /// Tách riêng 1 file trùng tên class để Unity serialize GUID chuẩn 100% khi lưu Scene.
    /// </summary>
    public class Room5ConsoleTrigger : MonoBehaviour
    {
        public enum ConsoleMode { Laser1Sequence, MainSecurityCircuit }

        public ConsoleMode mode = ConsoleMode.Laser1Sequence;
        public float interactRange = 0.16f;
        public KeyCode interactKey = KeyCode.E;

        public SequencePuzzleUI sequenceUI;
        public CircuitPuzzleUI circuitUI;
        public Room5QuestManager questManager;

        public bool IsSolved { get; private set; }
        private Transform playerTransform;
        private bool inRange = false;
        private static GUIStyle s_promptStyle;

        private bool IsPlayerRightInFrontOfConsole(Vector3 playerPos)
        {
            Renderer[] rends = GetComponentsInChildren<Renderer>(true);
            if (rends != null && rends.Length > 0)
            {
                Bounds b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);

                // Đo khoảng cách thực tế từ nhân vật đến mép gần nhất của bàn điều khiển trên mặt phẳng XZ
                Vector3 samplePos = new Vector3(playerPos.x, b.center.y, playerPos.z);
                Vector3 closest = b.ClosestPoint(samplePos);
                float dx = playerPos.x - closest.x;
                float dz = playerPos.z - closest.z;
                float distToEdge = Mathf.Sqrt(dx * dx + dz * dz);

                // Phải đứng thật sát mép bàn (<= 0.16m) mới mở được Puzzle
                float maxDist = Mathf.Min(interactRange, 0.16f);
                return distToEdge <= maxDist;
            }

            Vector3 a = transform.position;
            a.y = 0f;
            playerPos.y = 0f;
            return Vector3.Distance(a, playerPos) <= 0.18f;
        }

        private void Update()
        {
            if (IsSolved) return;

            if (playerTransform == null)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) playerTransform = p.transform;
                else return;
            }

            if (questManager == null) questManager = FindFirstObjectByType<Room5QuestManager>();
            if (sequenceUI == null) sequenceUI = FindFirstObjectByType<SequencePuzzleUI>();
            if (circuitUI == null) circuitUI = FindFirstObjectByType<CircuitPuzzleUI>();

            inRange = IsPlayerRightInFrontOfConsole(playerTransform.position);

            if (!inRange) return;
            if ((sequenceUI != null && sequenceUI.IsOpen) || (circuitUI != null && circuitUI.IsOpen)) return;

            if (InputCompat.GetKeyDown(interactKey))
            {
                if (mode == ConsoleMode.Laser1Sequence && sequenceUI != null)
                {
                    sequenceUI.OpenPuzzle(() =>
                    {
                        IsSolved = true;
                        if (questManager != null) questManager.NotifyLaser1Disabled();
                    });
                }
                else if (mode == ConsoleMode.MainSecurityCircuit && circuitUI != null)
                {
                    if (questManager != null && !questManager.mission3GuardsDone)
                    {
                        Debug.Log("🔒 [MAIN CONSOLE] Cần tiêu diệt hết côn trùng tuần tra (3 Ant + 2 Beetle) trước khi Hack!");
                        return;
                    }
                    circuitUI.OpenPuzzle(() =>
                    {
                        IsSolved = true;
                        if (questManager != null) questManager.NotifyMainSecurityOverridden();
                    });
                }
            }
        }

        private void OnGUI()
        {
            if (IsSolved || !inRange || Event.current.type != EventType.Repaint) return;
            if ((sequenceUI != null && sequenceUI.IsOpen) || (circuitUI != null && circuitUI.IsOpen)) return;

            if (s_promptStyle == null)
            {
                s_promptStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    fontSize = 15
                };
            }

            float w = 540f;
            float h = 38f;
            float x = (Screen.width - w) * 0.5f;
            float y = Screen.height - 135f;

            GUI.color = new Color(0.06f, 0.10f, 0.14f, 0.90f);
            GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);

            if (mode == ConsoleMode.MainSecurityCircuit && questManager != null && !questManager.mission3GuardsDone)
            {
                GUI.color = new Color(0.95f, 0.30f, 0.25f, 1f);
                GUI.Box(new Rect(x, y, w, h), "");
                GUI.color = Color.white;
                s_promptStyle.normal.textColor = new Color(1f, 0.65f, 0.55f, 1f);
                GUI.Label(new Rect(x, y, w, h), "TRẠM AN NINH BỊ KHÓA — Hãy dọn sạch 3 Ant + 2 Beetle trước!", s_promptStyle);
            }
            else
            {
                GUI.color = new Color(0.25f, 0.85f, 1f, 1f);
                GUI.Box(new Rect(x, y, w, h), "");
                GUI.color = Color.white;
                s_promptStyle.normal.textColor = new Color(0.55f, 0.96f, 1f, 1f);
                string msg = (mode == ConsoleMode.Laser1Sequence)
                    ? "[NHẤN E] Chỉnh tần số phá nhiễu tắt Laser Tầng 1"
                    : "[NHẤN E] Hack Trạm An Ninh Trung Tâm (Ma Trận 3x3)";
                GUI.Label(new Rect(x, y, w, h), msg, s_promptStyle);
            }
        }
    }
}
