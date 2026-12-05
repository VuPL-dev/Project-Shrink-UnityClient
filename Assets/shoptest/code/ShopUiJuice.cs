using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectShrink.Shop
{
    /// <summary>
    /// Hiệu ứng tương tác mượt mà (Hover phóng nhẹ, Click nhún xuống) chạy bằng unscaledDeltaTime
    /// nên hoạt động trơn tru ngay cả khi game đang tạm dừng.
    /// </summary>
    public class ShopButtonJuice : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        [Range(1f, 1.15f)] public float hoverScale = 1.03f;
        [Range(0.88f, 1f)] public float pressScale = 0.965f;
        public float lerpSpeed = 18f;
        public Graphic hoverGlowGraphic;
        [Range(0f, 1f)] public float idleGlowAlpha = 0f;
        [Range(0f, 1f)] public float hoverGlowAlpha = 0.22f;

        private bool isHovered;
        private bool isPressed;
        private Vector3 baseScale = Vector3.one;
        private bool initialized;

        private void Awake()
        {
            baseScale = transform.localScale;
            if (baseScale.sqrMagnitude < 0.001f) baseScale = Vector3.one;
            initialized = true;
        }

        private void OnEnable()
        {
            isHovered = false;
            isPressed = false;
            if (initialized) transform.localScale = baseScale;
            ApplyGlowImmediate(idleGlowAlpha);
        }

        private void OnDisable()
        {
            isHovered = false;
            isPressed = false;
            if (initialized) transform.localScale = baseScale;
        }

        private void Update()
        {
            float targetMul = isPressed ? pressScale : (isHovered ? hoverScale : 1f);
            Vector3 targetScale = baseScale * targetMul;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            transform.localScale = Vector3.Lerp(transform.localScale, targetScale, dt * lerpSpeed);

            if (hoverGlowGraphic != null)
            {
                float targetAlpha = isHovered ? hoverGlowAlpha : idleGlowAlpha;
                Color c = hoverGlowGraphic.color;
                c.a = Mathf.Lerp(c.a, targetAlpha, dt * lerpSpeed);
                hoverGlowGraphic.color = c;
            }
        }

        public void OnPointerEnter(PointerEventData eventData) => isHovered = true;
        public void OnPointerExit(PointerEventData eventData) { isHovered = false; isPressed = false; }
        public void OnPointerDown(PointerEventData eventData) => isPressed = true;
        public void OnPointerUp(PointerEventData eventData) => isPressed = false;

        private void ApplyGlowImmediate(float alpha)
        {
            if (hoverGlowGraphic == null) return;
            Color c = hoverGlowGraphic.color;
            c.a = alpha;
            hoverGlowGraphic.color = c;
        }
    }

    /// <summary>
    /// Điều khiển các chuyển động "Juice" của Cửa Hàng:
    /// - Mở/Đóng cửa sổ mượt (Fade + Scale Ease-Out Back)
    /// - Nảy nhẹ CoinBadge / DetailIconBox
    /// - Rung nút khi không đủ Xu hoặc hết hàng
    /// - Hào quang thở nhẹ sau Icon vật phẩm & thông báo Toast ngay trong cửa sổ Shop
    /// </summary>
    public class ShopUiMotion : MonoBehaviour
    {
        [Header("Hiệu Ứng Cửa Sổ")]
        public CanvasGroup rootCanvasGroup;
        public RectTransform windowRect;
        public float openDuration = 0.20f;
        public float closeDuration = 0.13f;

        [Header("Hào Quang Thở Nhẹ (Panel Chi Tiết)")]
        public Image detailGlowImage;
        public float glowPulseSpeed = 2.4f;
        public float glowMinAlpha = 0.16f;
        public float glowMaxAlpha = 0.34f;

        [Header("Toast Thông Báo Trong Shop")]
        public CanvasGroup toastCanvasGroup;
        public Image toastBackground;
        public Text toastLabel;

        private Coroutine windowRoutine;
        private Coroutine toastRoutine;
        private Coroutine coinPunchRoutine;
        private Coroutine iconPunchRoutine;
        private Coroutine shakeRoutine;
        private Vector2 shakeBasePos;
        private RectTransform lastShakenRect;

        private void Update()
        {
            if (detailGlowImage != null && detailGlowImage.gameObject.activeInHierarchy)
            {
                float wave = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * glowPulseSpeed);
                Color c = detailGlowImage.color;
                c.a = Mathf.Lerp(glowMinAlpha, glowMaxAlpha, wave);
                detailGlowImage.color = c;

                float s = Mathf.Lerp(0.96f, 1.07f, wave);
                detailGlowImage.rectTransform.localScale = new Vector3(s, s, 1f);
            }
        }

        public void PlayOpen(GameObject panelRoot)
        {
            if (panelRoot == null) return;
            panelRoot.SetActive(true);

            if (windowRoutine != null) StopCoroutine(windowRoutine);
            if (!isActiveAndEnabled)
            {
                if (rootCanvasGroup != null) rootCanvasGroup.alpha = 1f;
                if (windowRect != null) windowRect.localScale = Vector3.one;
                return;
            }
            windowRoutine = StartCoroutine(AnimateOpenRoutine());
        }

        public void PlayClose(GameObject panelRoot)
        {
            if (panelRoot == null) return;
            if (windowRoutine != null) StopCoroutine(windowRoutine);

            if (!isActiveAndEnabled || !panelRoot.activeInHierarchy)
            {
                panelRoot.SetActive(false);
                return;
            }
            windowRoutine = StartCoroutine(AnimateCloseRoutine(panelRoot));
        }

        public void PunchCoinBadge(RectTransform target)
        {
            if (target == null || !isActiveAndEnabled || !target.gameObject.activeInHierarchy) return;
            if (coinPunchRoutine != null) StopCoroutine(coinPunchRoutine);
            coinPunchRoutine = StartCoroutine(PunchScaleRoutine(target, 1.13f, 0.22f));
        }

        public void PunchDetailIcon(RectTransform target)
        {
            if (target == null || !isActiveAndEnabled || !target.gameObject.activeInHierarchy) return;
            if (iconPunchRoutine != null) StopCoroutine(iconPunchRoutine);
            iconPunchRoutine = StartCoroutine(PunchScaleRoutine(target, 1.08f, 0.18f));
        }

        public void ShakeButton(RectTransform target)
        {
            if (target == null || !isActiveAndEnabled || !target.gameObject.activeInHierarchy) return;
            if (shakeRoutine != null)
            {
                StopCoroutine(shakeRoutine);
                if (lastShakenRect != null) lastShakenRect.anchoredPosition = shakeBasePos;
            }
            lastShakenRect = target;
            shakeBasePos = target.anchoredPosition;
            shakeRoutine = StartCoroutine(ShakeRoutine(target, shakeBasePos, 10f, 0.24f));
        }

        public void ShowToast(string message, Color accentColor)
        {
            if (toastCanvasGroup == null || toastLabel == null || !isActiveAndEnabled) return;
            toastLabel.text = message;
            if (toastBackground != null) toastBackground.color = accentColor;

            if (toastRoutine != null) StopCoroutine(toastRoutine);
            toastRoutine = StartCoroutine(ToastRoutine());
        }

        private IEnumerator AnimateOpenRoutine()
        {
            float t = 0f;
            float dur = Mathf.Max(0.05f, openDuration);
            if (rootCanvasGroup != null) rootCanvasGroup.alpha = 0f;
            if (windowRect != null) windowRect.localScale = Vector3.one * 0.92f;

            while (t < dur)
            {
                t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                float p = Mathf.Clamp01(t / dur);
                // Ease-out cubic for alpha, gentle ease-out back for scale
                float alphaEase = 1f - Mathf.Pow(1f - p, 3f);
                float c1 = 1.45f;
                float c3 = c1 + 1f;
                float scaleEase = 1f + c3 * Mathf.Pow(p - 1f, 3f) + c1 * Mathf.Pow(p - 1f, 2f);

                if (rootCanvasGroup != null) rootCanvasGroup.alpha = alphaEase;
                if (windowRect != null)
                {
                    float s = Mathf.LerpUnclamped(0.92f, 1f, scaleEase);
                    windowRect.localScale = new Vector3(s, s, 1f);
                }
                yield return null;
            }

            if (rootCanvasGroup != null) rootCanvasGroup.alpha = 1f;
            if (windowRect != null) windowRect.localScale = Vector3.one;
            windowRoutine = null;
        }

        private IEnumerator AnimateCloseRoutine(GameObject panelRoot)
        {
            float t = 0f;
            float dur = Mathf.Max(0.04f, closeDuration);
            float startAlpha = rootCanvasGroup != null ? rootCanvasGroup.alpha : 1f;

            while (t < dur)
            {
                t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                float p = Mathf.Clamp01(t / dur);
                if (rootCanvasGroup != null) rootCanvasGroup.alpha = Mathf.Lerp(startAlpha, 0f, p);
                if (windowRect != null)
                {
                    float s = Mathf.Lerp(1f, 0.95f, p);
                    windowRect.localScale = new Vector3(s, s, 1f);
                }
                yield return null;
            }

            if (rootCanvasGroup != null) rootCanvasGroup.alpha = 1f;
            if (windowRect != null) windowRect.localScale = Vector3.one;
            panelRoot.SetActive(false);
            windowRoutine = null;
        }

        private IEnumerator PunchScaleRoutine(RectTransform target, float peakScale, float duration)
        {
            float t = 0f;
            while (t < duration && target != null)
            {
                t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                float p = Mathf.Clamp01(t / duration);
                float bump = Mathf.Sin(p * Mathf.PI) * (peakScale - 1f);
                float s = 1f + bump;
                target.localScale = new Vector3(s, s, 1f);
                yield return null;
            }
            if (target != null) target.localScale = Vector3.one;
        }

        private IEnumerator ShakeRoutine(RectTransform target, Vector2 origin, float amplitude, float duration)
        {
            float t = 0f;
            while (t < duration && target != null)
            {
                t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                float p = Mathf.Clamp01(t / duration);
                float damper = 1f - p;
                float offsetX = Mathf.Sin(p * Mathf.PI * 5f) * amplitude * damper;
                target.anchoredPosition = origin + new Vector2(offsetX, 0f);
                yield return null;
            }
            if (target != null) target.anchoredPosition = origin;
            shakeRoutine = null;
        }

        private IEnumerator ToastRoutine()
        {
            toastCanvasGroup.gameObject.SetActive(true);
            float t = 0f;
            while (t < 0.14f)
            {
                t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                toastCanvasGroup.alpha = Mathf.Clamp01(t / 0.14f);
                yield return null;
            }
            toastCanvasGroup.alpha = 1f;

            float hold = 0f;
            while (hold < 1.65f)
            {
                hold += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                yield return null;
            }

            t = 0f;
            while (t < 0.25f)
            {
                t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                toastCanvasGroup.alpha = 1f - Mathf.Clamp01(t / 0.25f);
                yield return null;
            }
            toastCanvasGroup.alpha = 0f;
            toastCanvasGroup.gameObject.SetActive(false);
            toastRoutine = null;
        }
    }
}
