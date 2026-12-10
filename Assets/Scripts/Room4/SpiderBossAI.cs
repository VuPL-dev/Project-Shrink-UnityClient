using System;
using UnityEngine;

namespace ProjectShrink.Room4
{
    /// <summary>
    /// Mini-Boss Nhện Khổng Lồ cho Map 4 (ROOM_04_SPIDER_NEST):
    /// - Kế thừa EnemyAI để tương thích 100% với đòn đánh Giáo Gai Độc (+25 DMG) trong PlayerController và thanh máu Boss.
    /// - Bổ sung kỹ năng Phun Tơ Tầm Xa (WebProjectile) làm chậm người chơi 50% trong 2 giây.
    /// - Phát sự kiện OnSpiderBossDefeated khi bị tiêu diệt để hoàn thành MS_ROOM4_DEFEAT_SPIDER và mở khóa WebBarrier.
    /// </summary>
    public class SpiderBossAI : EnemyAI
    {
        public static event Action<SpiderBossAI> OnSpiderBossDefeated;

        [Header("8. Cấu Hình Mini-Boss Nhện (Map 4)")]
        public float bossMaxHealth = 220f;
        public float bossAttackDamage = 18f;
        public float webShootCooldown = 5.0f;
        public float webMinRange = 0.24f;
        public float webMaxRange = 1.15f;
        public float webProjectileSpeed = 1.05f;
        public float webDamage = 8f;
        public float webSlowMultiplier = 0.5f;
        public float webSlowDuration = 2.0f;

        [Header("9. Giới Hạn Di Chuyển Trong Hành Lang Map 4")]
        public bool clampToArena = true;
        public float arenaMinX = -0.75f;
        public float arenaMaxX = 0.78f;
        public float arenaMinZ = -0.35f;
        public float arenaMaxZ = 0.35f;
        public float arenaGroundY = 0.045f;

        [Header("10. Model Đạn Tơ (Tùy Chọn)")]
        public GameObject webVisualPrefab;

        private float lastWebShootTime = -10f;
        private bool defeatEventFired = false;
        private bool initializedBossStats = false;
        private string currentAnimState = "";

        private void Awake()
        {
            // Giữ nguyên tỉ lệ khổng lồ của Mini-Boss Nhện (không cho EnemyAI.Start thu nhỏ về 0.019)
            preserveCustomScale = true;
        }

        private void LateUpdate()
        {
            if (!initializedBossStats)
            {
                initializedBossStats = true;
                enemyName = "NHỆN KHỔNG LỒ (MINI-BOSS)";
                maxHealth = bossMaxHealth;
                if (currentHealth > 0f && currentHealth < bossMaxHealth)
                {
                    currentHealth = bossMaxHealth;
                }
                attackDamage = bossAttackDamage;
                ApplyServerConfig();
                useTerritoryPatrol = false;
                showHealthBar = true;
                showTopScreenHealthBar = true;
                alwaysShowTopBar = true;
                ProjectShrink.Rendering.AssetMaterialColorGuard.EnsureEnemyColored(this);
            }

            // Kiểm tra Boss đã bị tiêu diệt chưa -> Chạy ngay Animation Die (Armature|die)
            if (currentHealth <= 0f || CurrentState == EnemyState.Dead)
            {
                if (!defeatEventFired)
                {
                    defeatEventFired = true;
                    PlaySpiderAnimation("Spider_Die", 0.05f);
                    Debug.Log("🏆 [MAP 4 BOSS] Nhện Khổng Lồ đã bị tiêu diệt! Chạy Animation Die & mở khóa Kén Nhện.");
                    OnSpiderBossDefeated?.Invoke(this);
                }
                return;
            }

            // Đồng bộ Animation Walk / Run / Attack theo trạng thái EnemyAI
            UpdateBossAnimation();

            // Giữ Boss nằm gọn trong đấu trường hành lang Map 4
            if (clampToArena)
            {
                Vector3 p = transform.position;
                p.x = Mathf.Clamp(p.x, arenaMinX, arenaMaxX);
                p.z = Mathf.Clamp(p.z, arenaMinZ, arenaMaxZ);
                p.y = arenaGroundY;
                transform.position = p;
            }

            // Kỹ năng đặc trưng của Mini-Boss: Phun tơ làm chậm người chơi 2 giây
            TryShootWebAtPlayer();
        }

        private void UpdateBossAnimation()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>(true);
            if (animator == null || animator.runtimeAnimatorController == null) return;

            string targetState = "Spider_Walk";
            if (CurrentState == EnemyState.Attack) targetState = "Spider_Attack";
            else if (CurrentState == EnemyState.Chase) targetState = "Spider_Run";

            PlaySpiderAnimation(targetState, 0.12f);
        }

        private void PlaySpiderAnimation(string stateName, float fadeDuration)
        {
            if (currentAnimState == stateName) return;
            if (animator == null) animator = GetComponentInChildren<Animator>(true);
            if (animator == null || animator.runtimeAnimatorController == null) return;

            int stateHash = Animator.StringToHash(stateName);
            if (animator.HasState(0, stateHash))
            {
                currentAnimState = stateName;
                animator.CrossFade(stateHash, fadeDuration, 0, 0f);
            }
        }

        private void TryShootWebAtPlayer()
        {
            if (targetPlayer == null)
            {
                GameObject playerGo = GameObject.FindGameObjectWithTag("Player");
                if (playerGo != null) targetPlayer = playerGo.transform;
                else return;
            }

            if (Time.time - lastWebShootTime < webShootCooldown) return;

            Vector3 toPlayer = targetPlayer.position - transform.position;
            toPlayer.y = 0f;
            float dist = toPlayer.magnitude;

            if (dist >= webMinRange && dist <= webMaxRange)
            {
                lastWebShootTime = Time.time;
                SpawnWebProjectile(toPlayer.normalized);
            }
        }

        private void SpawnWebProjectile(Vector3 dir)
        {
            Vector3 spawnPos = transform.position + Vector3.up * 0.06f + dir * 0.08f;

            GameObject projGo;
            if (webVisualPrefab != null)
            {
                projGo = Instantiate(webVisualPrefab, spawnPos, Quaternion.identity);
                projGo.transform.localScale = Vector3.one * 0.05f;
            }
            else
            {
                projGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                projGo.transform.position = spawnPos;
                projGo.transform.localScale = new Vector3(0.055f, 0.04f, 0.08f);
                Collider col = projGo.GetComponent<Collider>();
                if (col != null) Destroy(col);

                Renderer r = projGo.GetComponent<Renderer>();
                if (r != null)
                {
                    Shader s = ProjectShrink.Rendering.AssetMaterialColorGuard.ResolveActiveLitShader();
                    Material m = new Material(s);
                    m.color = new Color(0.82f, 0.98f, 0.88f, 1f);
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", m.color);
                    if (m.HasProperty("_EmissionColor"))
                    {
                        m.EnableKeyword("_EMISSION");
                        m.SetColor("_EmissionColor", new Color(0.25f, 0.75f, 0.45f, 1f));
                    }
                    r.material = m;
                }
            }

            projGo.name = "Spider_Web_Projectile";
            WebProjectile wp = projGo.AddComponent<WebProjectile>();
            wp.speed = webProjectileSpeed;
            wp.damage = webDamage;
            wp.slowMultiplier = webSlowMultiplier;
            wp.slowDuration = webSlowDuration;
            wp.Initialize(dir, targetPlayer);
            GameAudioManager.PlayWebShoot();

            Debug.Log("🕸️ [SPIDER BOSS] Phun tơ nhện về phía người chơi!");
        }
    }
}
