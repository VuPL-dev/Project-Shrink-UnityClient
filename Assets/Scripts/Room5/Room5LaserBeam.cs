using UnityEngine;

namespace ProjectShrink.Room5
{
    /// <summary>
    /// Tia Laser đỏ bật/tắt theo chu kỳ cho Map 5 (gắn vào cột maylaze.glb):
    /// - Chạm vào người chơi mất 20 HP (có cooldown 1.0s + SFX tiếng tia laser).
    /// - Có thể tắt từ xa khi người chơi giải xong Sequence Puzzle (Tầng 1) hoặc Circuit Puzzle (Toàn bộ).
    /// </summary>
    public class Room5LaserBeam : MonoBehaviour
    {
        public int laserGroupId = 1; // 1 = Laser Tầng 1 (Sequence), 2 = Laser Cổng Ra (Circuit)
        public Vector3 startWorldPoint;
        public Vector3 endWorldPoint;
        public bool useCycling = true;
        public float onDuration = 2.4f;
        public float offDuration = 1.6f;
        public float cycleOffset = 0f;
        public float damagePerHit = 20f;
        public float hitRadius = 0.065f;
        public float hitCooldown = 1.0f;

        public bool IsPermanentlyDisabled { get; private set; }
        public bool IsBeamCurrentlyOn { get; private set; }

        private LineRenderer lineRenderer;
        private AudioSource sfxSource;
        private Transform playerTransform;
        private float lastHitTime = -10f;

        private void Awake()
        {
            EnsureLineRenderer();
            sfxSource = GetComponent<AudioSource>();
            if (sfxSource == null) sfxSource = gameObject.AddComponent<AudioSource>();
        }

        private void EnsureLineRenderer()
        {
            lineRenderer = GetComponent<LineRenderer>();
            if (lineRenderer == null) lineRenderer = gameObject.AddComponent<LineRenderer>();
            lineRenderer.positionCount = 2;
            lineRenderer.useWorldSpace = true;
            lineRenderer.startWidth = 0.016f;
            lineRenderer.endWidth = 0.016f;

            Shader s = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Standard");
            Material m = new Material(s);
            m.color = new Color(1f, 0.08f, 0.08f, 1f);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", m.color);
            lineRenderer.material = m;
            lineRenderer.startColor = new Color(1f, 0.1f, 0.1f, 1f);
            lineRenderer.endColor = new Color(1f, 0.1f, 0.1f, 1f);
            lineRenderer.SetPosition(0, startWorldPoint);
            lineRenderer.SetPosition(1, endWorldPoint);
        }

        public void DisableLaser()
        {
            IsPermanentlyDisabled = true;
            IsBeamCurrentlyOn = false;
            if (lineRenderer != null)
            {
                lineRenderer.enabled = false;
                lineRenderer.positionCount = 0;
            }
            gameObject.SetActive(false);
        }

        private void Update()
        {
            if (IsPermanentlyDisabled) return;

            if (useCycling)
            {
                float period = Mathf.Max(0.2f, onDuration + offDuration);
                float t = (Time.time + cycleOffset) % period;
                IsBeamCurrentlyOn = t < onDuration;
            }
            else
            {
                IsBeamCurrentlyOn = true;
            }

            if (lineRenderer != null)
            {
                lineRenderer.enabled = IsBeamCurrentlyOn;
                if (IsBeamCurrentlyOn)
                {
                    lineRenderer.SetPosition(0, startWorldPoint);
                    lineRenderer.SetPosition(1, endWorldPoint);
                }
            }

            if (!IsBeamCurrentlyOn || Time.time - lastHitTime < hitCooldown) return;

            if (playerTransform == null)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) playerTransform = p.transform;
                else return;
            }

            Vector3 pPos = playerTransform.position + Vector3.up * 0.04f;
            float dist = DistancePointToSegment(pPos, startWorldPoint, endWorldPoint);
            if (dist <= hitRadius)
            {
                PlayerController pc = playerTransform.GetComponent<PlayerController>();
                if (pc != null && pc.isDodging) return;

                lastHitTime = Time.time;
                GameAudioManager.PlayLaserZap();
                PlayerHealth ph = playerTransform.GetComponent<PlayerHealth>();
                if (ph != null) ph.TakeDamage(damagePerHit);
                Debug.Log($"⚡ [ROOM 5 LASER] Chạm tia Laser nhóm {laserGroupId}! Mất {damagePerHit} HP.");
            }
        }

        private static float DistancePointToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 0.00001f) return Vector3.Distance(p, a);
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / lenSq);
            return Vector3.Distance(p, a + ab * t);
        }
    }
}
