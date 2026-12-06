using UnityEngine;

namespace ProjectShrink.Room4
{
    /// <summary>
    /// Component tạm thời gắn lên Player khi dính tơ nhện để làm chậm tốc độ di chuyển trong vài giây
    /// mà không cần sửa trực tiếp PlayerController.cs (tránh conflict với nhóm).
    /// </summary>
    public class PlayerSlowEffect : MonoBehaviour
    {
        private PlayerController pc;
        private float originalWalkSpeed;
        private float originalRunSpeed;
        private bool isSlowed = false;
        private float slowEndTime = 0f;

        private static GUIStyle s_slowStyle;

        public void ApplySlow(float speedMultiplier, float duration)
        {
            if (pc == null) pc = GetComponent<PlayerController>();
            if (pc == null) return;

            if (!isSlowed)
            {
                originalWalkSpeed = pc.walkSpeed;
                originalRunSpeed = pc.runSpeed;
                isSlowed = true;
            }

            pc.walkSpeed = originalWalkSpeed * Mathf.Clamp(speedMultiplier, 0.2f, 1f);
            pc.runSpeed = originalRunSpeed * Mathf.Clamp(speedMultiplier, 0.2f, 1f);
            slowEndTime = Time.time + duration;
        }

        private void Update()
        {
            if (!isSlowed) return;
            if (Time.time >= slowEndTime)
            {
                if (pc != null)
                {
                    pc.walkSpeed = originalWalkSpeed;
                    pc.runSpeed = originalRunSpeed;
                }
                isSlowed = false;
            }
        }

        private void OnDisable()
        {
            if (isSlowed && pc != null)
            {
                pc.walkSpeed = originalWalkSpeed;
                pc.runSpeed = originalRunSpeed;
                isSlowed = false;
            }
        }

        private void OnGUI()
        {
            if (!isSlowed || Event.current.type != EventType.Repaint) return;

            if (s_slowStyle == null)
            {
                s_slowStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    fontSize = 18
                };
            }

            float remain = Mathf.Max(0f, slowEndTime - Time.time);
            float w = 360f;
            float h = 36f;
            float x = (Screen.width - w) * 0.5f;
            float y = Screen.height * 0.22f;

            GUI.color = new Color(0.10f, 0.22f, 0.16f, 0.85f);
            GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);
            GUI.color = Color.white;
            s_slowStyle.normal.textColor = new Color(0.75f, 1f, 0.85f, 1f);
            GUI.Label(new Rect(x, y, w, h), $"BỊ DÍNH TƠ NHỆN — CHẬM 50% ({remain:0.0}s)", s_slowStyle);
        }
    }

    /// <summary>
    /// Đạn tơ nhện do SpiderBossAI phun ra:
    /// - Bay thẳng về phía người chơi.
    /// - Trúng mục tiêu sẽ gây sát thương nhẹ và làm chậm tốc độ di chuyển 50% trong 2 giây.
    /// </summary>
    public class WebProjectile : MonoBehaviour
    {
        public float speed = 1.15f;
        public float damage = 8f;
        public float slowMultiplier = 0.5f;
        public float slowDuration = 2.0f;
        public float hitRadius = 0.08f;
        public float lifeTime = 3.0f;

        private Vector3 moveDirection;
        private Transform targetPlayer;
        private float spawnTime;

        public void Initialize(Vector3 direction, Transform player)
        {
            moveDirection = new Vector3(direction.x, 0f, direction.z).normalized;
            if (moveDirection.sqrMagnitude < 0.001f) moveDirection = Vector3.forward;
            targetPlayer = player;
            spawnTime = Time.time;
            transform.rotation = Quaternion.LookRotation(moveDirection);
        }

        private void Update()
        {
            transform.position += moveDirection * speed * Time.deltaTime;
            transform.Rotate(0f, 0f, 240f * Time.deltaTime, Space.Self);

            if (Time.time - spawnTime >= lifeTime)
            {
                Destroy(gameObject);
                return;
            }

            if (targetPlayer != null)
            {
                Vector3 a = transform.position;
                Vector3 b = targetPlayer.position;
                a.y = 0f;
                b.y = 0f;
                if (Vector3.Distance(a, b) <= hitRadius)
                {
                    OnHitPlayer(targetPlayer.gameObject);
                }
            }
        }

        private void OnHitPlayer(GameObject playerGo)
        {
            PlayerController pc = playerGo.GetComponent<PlayerController>();
            if (pc != null && pc.isDodging)
            {
                GameAudioManager.PlayDodgeSuccess();
                Debug.Log("💨 [SPIDER WEB] Người chơi đã NÉ thành công đạn tơ nhện!");
                Destroy(gameObject);
                return;
            }

            PlayerHealth ph = playerGo.GetComponent<PlayerHealth>();
            if (ph != null)
            {
                ph.TakeDamage(damage);
                ph.AddPoison(8f);
            }

            PlayerSlowEffect slow = playerGo.GetComponent<PlayerSlowEffect>();
            if (slow == null) slow = playerGo.AddComponent<PlayerSlowEffect>();
            slow.ApplySlow(slowMultiplier, slowDuration);

            Debug.Log($"🕸️ [SPIDER WEB] Trúng tơ nhện! Mất {damage} HP và bị làm chậm {slowDuration}s.");
            Destroy(gameObject);
        }
    }
}
