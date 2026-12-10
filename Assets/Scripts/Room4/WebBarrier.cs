using System;
using System.Collections;
using UnityEngine;

namespace ProjectShrink.Room4
{
    /// <summary>
    /// Kén nhện bịt kín lối ra cuối Map 4 (ROOM_04_SPIDER_NEST):
    /// - Chỉ cho phép tương tác đốt kén sau khi Mini-Boss Spider_Boss đã bị tiêu diệt.
    /// - Nhấn E khi đứng gần để mở minigame SliderUI (WebSliderPuzzleUI).
    /// - Khi hoàn thành Slider Puzzle: đốt cháy kén nhện, tắt Collider chặn đường và mở cửa thoát sang Map 5.
    /// </summary>
    public class WebBarrier : MonoBehaviour
    {
        public static event Action OnWebBarrierBurned;

        [Header("Cấu Hình Kén Nhện Chắn Cửa")]
        public float interactRange = 0.42f;
        public KeyCode interactKey = KeyCode.E;
        public WebSliderPuzzleUI sliderPuzzleUI;
        public GameObject exitPortalIndicator;

        public bool IsBossDefeated { get; private set; }
        public bool IsBurned { get; private set; }

        private Transform playerTransform;
        private bool isPlayerInRange = false;
        private bool isBurningAnim = false;
        private static GUIStyle s_promptStyle;

        private void OnEnable()
        {
            SpiderBossAI.OnSpiderBossDefeated += HandleBossDefeated;
        }

        private void OnDisable()
        {
            SpiderBossAI.OnSpiderBossDefeated -= HandleBossDefeated;
        }

        private void Start()
        {
            if (sliderPuzzleUI == null)
            {
                sliderPuzzleUI = FindFirstObjectByType<WebSliderPuzzleUI>();
                if (sliderPuzzleUI == null)
                {
                    sliderPuzzleUI = gameObject.AddComponent<WebSliderPuzzleUI>();
                }
            }

            if (exitPortalIndicator != null)
            {
                exitPortalIndicator.SetActive(false);
            }
        }

        private void HandleBossDefeated(SpiderBossAI boss)
        {
            IsBossDefeated = true;
            Debug.Log("🔓 [WEB BARRIER] Boss đã bị hạ! Kén nhện đã sẵn sàng để đốt phá.");
        }

        public void ForceUnlockAfterBoss()
        {
            IsBossDefeated = true;
        }

        public void ForceBurnImmediate()
        {
            IsBossDefeated = true;
            if (IsBurned) return;
            IsBurned = true;
            isBurningAnim = false;

            foreach (Collider c in GetComponentsInChildren<Collider>(true))
            {
                if (c != null) c.enabled = false;
            }
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                if (r != null) r.enabled = false;
            }
            if (exitPortalIndicator != null)
            {
                exitPortalIndicator.SetActive(true);
            }
            OnWebBarrierBurned?.Invoke();
        }

        private void Update()
        {
            if (IsBurned || isBurningAnim) return;

            if (playerTransform == null)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) playerTransform = p.transform;
                else return;
            }

            Vector3 a = transform.position;
            Vector3 b = playerTransform.position;
            a.y = 0f;
            b.y = 0f;
            isPlayerInRange = Vector3.Distance(a, b) <= interactRange;

            if (!isPlayerInRange) return;
            if (sliderPuzzleUI != null && sliderPuzzleUI.IsOpen) return;

            if (InputCompat.GetKeyDown(interactKey))
            {
                if (!IsBossDefeated)
                {
                    GameAudioManager.PlayPuzzleError();
                    Debug.Log("🔒 [WEB BARRIER] Cần tiêu diệt Nhện Khổng Lồ (Mini-Boss) trước khi phá kén!");
                }
                else
                {
                    sliderPuzzleUI.OpenPuzzle(OnPuzzleSolved);
                }
            }
        }

        private void OnPuzzleSolved()
        {
            if (IsBurned || isBurningAnim) return;
            StartCoroutine(BurnAndDestroyRoutine());
        }

        private IEnumerator BurnAndDestroyRoutine()
        {
            isBurningAnim = true;
            GameAudioManager.PlayFireBurn(true);

            // Tắt toàn bộ collider để người chơi đi qua được ngay
            foreach (Collider c in GetComponentsInChildren<Collider>(true))
            {
                c.enabled = false;
            }

            // Tạo ánh sáng lửa cam cháy rực lúc phá kén
            GameObject fireLightGo = new GameObject("WebBurn_FireLight");
            fireLightGo.transform.position = transform.position + Vector3.up * 0.12f;
            Light fireLight = fireLightGo.AddComponent<Light>();
            fireLight.type = LightType.Point;
            fireLight.color = new Color(1f, 0.45f, 0.10f, 1f);
            fireLight.range = 1.2f;
            fireLight.intensity = 2.5f;

            Vector3 startScale = transform.localScale;
            float duration = 0.9f;
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float ratio = 1f - Mathf.Clamp01(t / duration);
                transform.localScale = startScale * Mathf.Max(0.01f, ratio);
                fireLight.intensity = 2.5f * ratio;
                yield return null;
            }

            Destroy(fireLightGo);
            IsBurned = true;
            isBurningAnim = false;

            if (exitPortalIndicator != null)
            {
                exitPortalIndicator.SetActive(true);
            }

            // Ẩn visual của kén nhện sau khi đốt xong
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                r.enabled = false;
            }

            OnWebBarrierBurned?.Invoke();
        }

        private void OnGUI()
        {
            if (IsBurned || isBurningAnim || !isPlayerInRange) return;
            if (sliderPuzzleUI != null && sliderPuzzleUI.IsOpen) return;
            if (Event.current.type != EventType.Repaint) return;

            if (s_promptStyle == null)
            {
                s_promptStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    fontSize = 16
                };
            }

            float w = 520f;
            float h = 40f;
            float x = (Screen.width - w) * 0.5f;
            float y = Screen.height - 135f;

            GUI.color = new Color(0.08f, 0.10f, 0.14f, 0.90f);
            GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);

            if (!IsBossDefeated)
            {
                GUI.color = new Color(0.95f, 0.28f, 0.25f, 1f);
                GUI.Box(new Rect(x, y, w, h), "");
                GUI.color = Color.white;
                s_promptStyle.normal.textColor = new Color(1f, 0.65f, 0.55f, 1f);
                GUI.Label(new Rect(x, y, w, h), "KÉN NHỆN BỊT CỬA — Cần tiêu diệt Nhện Khổng Lồ trước!", s_promptStyle);
            }
            else
            {
                GUI.color = new Color(0.95f, 0.58f, 0.18f, 1f);
                GUI.Box(new Rect(x, y, w, h), "");
                GUI.color = Color.white;
                s_promptStyle.normal.textColor = new Color(1f, 0.92f, 0.45f, 1f);
                GUI.Label(new Rect(x, y, w, h), "[NHẤN E] Đốt phá Kén Nhện mở cửa sang Map 5 (Slider Puzzle)", s_promptStyle);
            }
        }
    }
}
