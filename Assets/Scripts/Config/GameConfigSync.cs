using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

namespace ProjectShrink.Config
{
    /// <summary>
    /// Đồng bộ thông số nhân vật và quái vật từ Web Admin CMS qua REST API.
    /// - URL: GET /api/v1/game/attributes (hoặc cấu hình tùy chỉnh).
    /// - Khi bật game: Tự động gửi request kéo thông số mới nhất về cập nhật vào Player & Enemy.
    /// - Fallback an toàn: Nếu Web chưa bật hoặc mất mạng, tự động dùng thông số mặc định trong Inspector.
    /// </summary>
    public class GameConfigSync : MonoBehaviour
    {
        [Header("1. Cấu hình Kết Nối Web")]
        [Tooltip("Địa chỉ Backend API")]
        public string apiBaseUrl = "http://localhost:3000";
        public string endpoint = "/api/v1/game/attributes";
        public bool syncOnStart = true;
        public float requestTimeout = 3.0f;

        [Header("2. Trạng Thái Đồng Bộ (Read Only)")]
        [SerializeField] private bool isSyncing = false;
        public bool isSuccess = false;
        [SerializeField] private string lastSyncMessage = "Chưa đồng bộ";

        [Header("3. Thông Số Runtime Đã Nhận")]
        public GameAttributesData currentAttributes = new GameAttributesData();

        [System.Serializable]
        public class GameAttributesData
        {
            public float playerHealthBase = 100f;
            public float walkSpeed = 0.55f;
            public float runSpeed = 1.35f;
            public float punchDamage = 15f;
            public float kickDamage = 25f;

            public float enemyHealth = 100f;
            public float enemyDamage = 15f;
            public float patrolSpeed = 0.35f;
            public float chaseSpeed = 0.85f;
            public float viewRadius = 3.5f;
            public float viewAngle = 110f;
            public float hearingRadius = 8.0f;
        }

        [System.Serializable]
        private class NestedCharacterDto
        {
            public float maxHP;
            public float walkSpeed;
            public float runSpeed;
            public float attackDamage;
            public float jumpForce;
        }

        [System.Serializable]
        private class NestedEnemyItemDto
        {
            public string enemyId;
            public float hp;
            public float damage;
            public float speed;
            public float attackRange;
            public float detectionRange;
        }

        [System.Serializable]
        private class NestedEnemiesWrapperDto
        {
            public System.Collections.Generic.List<NestedEnemyItemDto> enemies;
        }

        [System.Serializable]
        private class NestedGlobalDto
        {
            public float gameSpeed;
            public float enemyDamageMultiplier;
            public float playerHealthBase;
        }

        [System.Serializable]
        private class NestedAttrsDataDto
        {
            public NestedCharacterDto character;
            public NestedEnemiesWrapperDto enemies;
            public NestedGlobalDto globalConfig;
        }

        [System.Serializable]
        private class ApiResponseWrapper
        {
            public string status;
            public string message;
            public NestedAttrsDataDto data;
        }

        void Start()
        {
            if (syncOnStart)
            {
                StartCoroutine(FetchConfigFromWeb());
            }
        }

        public void ManualSync()
        {
            if (!isSyncing)
            {
                StartCoroutine(FetchConfigFromWeb());
            }
        }

        private IEnumerator FetchConfigFromWeb()
        {
            isSyncing = true;
            lastSyncMessage = "Đang kết nối tới Web Server...";
            string fullUrl = $"{apiBaseUrl.TrimEnd('/')}/{endpoint.TrimStart('/')}";

            using (UnityWebRequest request = UnityWebRequest.Get(fullUrl))
            {
                request.timeout = (int)requestTimeout;
                yield return request.SendWebRequest();

                if (request.result == UnityWebRequest.Result.Success)
                {
                    string json = request.downloadHandler.text;
                    try
                    {
                        // Hỗ trợ cả JSON chuẩn { data: { character, enemies, globalConfig } } lẫn JSON phẳng
                        if (json.Contains("\"character\"") || json.Contains("\"globalConfig\""))
                        {
                            ApiResponseWrapper wrapper = JsonUtility.FromJson<ApiResponseWrapper>(json);
                            if (wrapper != null && wrapper.data != null)
                            {
                                float dmgMult = (wrapper.data.globalConfig != null && wrapper.data.globalConfig.enemyDamageMultiplier > 0.01f)
                                    ? wrapper.data.globalConfig.enemyDamageMultiplier
                                    : 1f;

                                if (wrapper.data.character != null)
                                {
                                    if (wrapper.data.character.maxHP > 0f) currentAttributes.playerHealthBase = wrapper.data.character.maxHP;
                                    if (wrapper.data.character.walkSpeed > 0f) currentAttributes.walkSpeed = wrapper.data.character.walkSpeed;
                                    if (wrapper.data.character.runSpeed > 0f) currentAttributes.runSpeed = wrapper.data.character.runSpeed;
                                    if (wrapper.data.character.attackDamage > 0f) currentAttributes.punchDamage = wrapper.data.character.attackDamage;
                                }
                                else if (wrapper.data.globalConfig != null && wrapper.data.globalConfig.playerHealthBase > 0f)
                                {
                                    currentAttributes.playerHealthBase = wrapper.data.globalConfig.playerHealthBase;
                                }

                                if (wrapper.data.enemies != null && wrapper.data.enemies.enemies != null && wrapper.data.enemies.enemies.Count > 0)
                                {
                                    var first = wrapper.data.enemies.enemies[0];
                                    if (first.hp > 0f) currentAttributes.enemyHealth = first.hp;
                                    if (first.damage > 0f) currentAttributes.enemyDamage = first.damage * dmgMult;
                                    if (first.speed > 0f) currentAttributes.patrolSpeed = first.speed;
                                    if (first.detectionRange > 0f) currentAttributes.viewRadius = first.detectionRange;
                                }
                            }
                        }
                        else
                        {
                            JsonUtility.FromJsonOverwrite(json, currentAttributes);
                        }

                        ApplyAttributesToEntities(currentAttributes);
                        isSuccess = true;
                        lastSyncMessage = $"Đồng bộ thành công lúc {DateTime.Now:HH:mm:ss}!";
                        Debug.Log($"✅ [GameConfigSync] Đã tải và áp dụng thành công thông số từ Web: {json}");
                    }
                    catch (Exception ex)
                    {
                        isSuccess = false;
                        lastSyncMessage = $"Lỗi đọc JSON: {ex.Message}";
                        Debug.LogWarning($"⚠️ [GameConfigSync] Nhận được dữ liệu nhưng lỗi định dạng JSON. Dùng thông số mặc định.");
                    }
                }
                else
                {
                    isSuccess = false;
                    lastSyncMessage = $"Server offline ({request.error}). Đang dùng thông số mặc định.";
                    Debug.Log($"ℹ️ [GameConfigSync] Web Server chưa bật ({fullUrl}). Game tự động chạy với thông số mặc định.");
                }
            }

            isSyncing = false;
        }

        private void ApplyAttributesToEntities(GameAttributesData data)
        {
            // 1. Cập nhật Player
            PlayerHealth playerHealth = FindAnyObjectByType<PlayerHealth>();
            if (playerHealth != null)
            {
                playerHealth.maxHealth = data.playerHealthBase;
                playerHealth.currentHealth = Mathf.Min(playerHealth.currentHealth, playerHealth.maxHealth);
            }

            PlayerController playerCtrl = FindAnyObjectByType<PlayerController>();
            if (playerCtrl != null)
            {
                playerCtrl.walkSpeed = data.walkSpeed;
                playerCtrl.runSpeed = data.runSpeed;
            }

            // 2. Cập nhật Enemy
            EnemyAI[] enemies = FindObjectsByType<EnemyAI>(FindObjectsSortMode.None);
            foreach (var enemy in enemies)
            {
                if (enemy == null) continue;
                if (data.enemyHealth > 0f)
                {
                    float oldMax = enemy.maxHealth;
                    enemy.maxHealth = data.enemyHealth;
                    if (enemy.currentHealth >= oldMax - 0.5f)
                    {
                        enemy.currentHealth = enemy.maxHealth;
                    }
                    else
                    {
                        enemy.currentHealth = Mathf.Min(enemy.currentHealth, enemy.maxHealth);
                    }
                }
                enemy.attackDamage = data.enemyDamage;
                enemy.patrolSpeed = data.patrolSpeed;
                enemy.chaseSpeed = data.chaseSpeed;
                enemy.viewRadius = data.viewRadius;
                enemy.viewAngle = data.viewAngle;
                enemy.hearingRadius = data.hearingRadius;
            }
        }
    }
}
