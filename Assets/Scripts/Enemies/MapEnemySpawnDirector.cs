using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using ProjectShrink.Rendering;
using ProjectShrink.Room4;
using ProjectShrink.Security;

namespace ProjectShrink.Enemies
{
    /// <summary>
    /// Điều phối số lượng quái xuất hiện theo từng Map (1–7) và xử lý lệnh "Spawn Quái Tức Thời" từ Web Admin:
    /// - Luôn khởi tạo từ Asset 3D thật (Prefab / FBX kèm Animator & Texture gốc theo loài), TUYỆT ĐỐI KHÔNG dùng khối Capsule ("viên nhộng").
    /// - Giữ nguyên ràng buộc nhiệm vụ đối với Quái Boss (Boss Map 1, SpiderBoss Map 4, FinalBoss Map 7): không tự bù (auto top-up) Boss khi chưa tới nhiệm vụ mở khóa.
    /// </summary>
    /// <summary>
    /// Đánh dấu quái được tự động triệu hồi từ Điểm Spawn cố định theo Nhiệm vụ Web.
    /// </summary>
    public class QuestSpawnedEnemyTag : MonoBehaviour
    {
        public string questKey;
        public string stepKey;
        public string speciesNorm;
        public string spawnerId;
    }

    public class MapEnemySpawnDirector : MonoBehaviour
    {
        [Serializable]
        public class FixedMapSpawnerPoint
        {
            public string id;
            public int mapIndex;
            public string label;
            public Vector3 position;

            public FixedMapSpawnerPoint(string id, int mapIndex, string label, float x, float y, float z)
            {
                this.id = id;
                this.mapIndex = mapIndex;
                this.label = label;
                this.position = new Vector3(x, y, z);
            }
        }

        // 21 Điểm / Ổ Spawn Quái cố định trên 7 Map (kiểu Mob Spawner của Minecraft — đồng bộ 1:1 với AdminWeb)
        private static readonly FixedMapSpawnerPoint[] s_fixedMapSpawners = new FixedMapSpawnerPoint[]
        {
            // Map 1: Phòng Mổ Phẫu Thuật (SampleScene)
            new FixedMapSpawnerPoint("M1_SP1", 1, "Ổ Spawn #1 (Khu Bàn Mổ Trung Tâm)", 1.55f, 0.05f, 0.45f),
            new FixedMapSpawnerPoint("M1_SP2", 1, "Ổ Spawn #2 (Góc Kệ Dụng Cụ Đông)", 1.78f, 0.05f, 0.10f),
            new FixedMapSpawnerPoint("M1_SP3", 1, "Ổ Spawn #3 (Hành Lang Gần Ống Gió)", 1.58f, 0.05f, 1.05f),

            // Map 2: Hệ Thống Ống Thông Gió (room2)
            new FixedMapSpawnerPoint("M2_SP1", 2, "Ổ Spawn #1 (Đoạn Ống Gió Đầu)", 1.65f, 0.05f, 0.45f),
            new FixedMapSpawnerPoint("M2_SP2", 2, "Ổ Spawn #2 (Ngã Ba Ống Gió Giữa)", 1.65f, 0.05f, 1.05f),
            new FixedMapSpawnerPoint("M2_SP3", 2, "Ổ Spawn #3 (Hành Lang Trước Quạt Gió)", 1.65f, 0.05f, 1.65f),

            // Map 3: Kho Lưu Trữ Hóa Chất (rom3 / room3)
            new FixedMapSpawnerPoint("M3_SP1", 3, "Ổ Spawn #1 (Sàn Kho Lối Vào)", -14.35f, 0.00f, 3.15f),
            new FixedMapSpawnerPoint("M3_SP2", 3, "Ổ Spawn #2 (Giữa Dãy Kệ Sắt)", -13.75f, 0.00f, 2.95f),
            new FixedMapSpawnerPoint("M3_SP3", 3, "Ổ Spawn #3 (Khu Bàn Máy Gần Cổng)", -13.25f, 0.00f, 2.50f),

            // Map 4: Khu Sinh Học & Tổ Nhện (Room4_Security)
            new FixedMapSpawnerPoint("M4_SP1", 4, "Ổ Spawn #1 (Hành Lang Đầu Tổ Nhện)", -0.48f, 0.05f, 0.10f),
            new FixedMapSpawnerPoint("M4_SP2", 4, "Ổ Spawn #2 (Sảnh Nuôi Cấy Trung Tâm)", -0.15f, 0.05f, 0.12f),
            new FixedMapSpawnerPoint("M4_SP3", 4, "Ổ Spawn #3 (Góc Kén Sinh Học)", 0.18f, 0.05f, 0.08f),

            // Map 5: Hành Lang An Ninh Laser (Map5)
            new FixedMapSpawnerPoint("M5_SP1", 5, "Ổ Spawn #1 (Khu An Ninh Tầng 1)", -0.32f, 0.08f, 0.05f),
            new FixedMapSpawnerPoint("M5_SP2", 5, "Ổ Spawn #2 (Sảnh Giữa Hành Lang Laser)", 0.05f, 0.08f, 0.05f),
            new FixedMapSpawnerPoint("M5_SP3", 5, "Ổ Spawn #3 (Trước Trạm Điều Khiển Chính)", 0.35f, 0.08f, 0.05f),

            // Map 6: Phòng Nghiên Cứu Huyết Thanh (Map6)
            new FixedMapSpawnerPoint("M6_SP1", 6, "Ổ Spawn #1 (Dãy Thùng Phía Bắc)", -0.92f, 0.01f, -8.50f),
            new FixedMapSpawnerPoint("M6_SP2", 6, "Ổ Spawn #2 (Khu Máy Ly Tâm Trung Tâm)", -0.90f, 0.01f, -8.28f),
            new FixedMapSpawnerPoint("M6_SP3", 6, "Ổ Spawn #3 (Gần Cổng Lõi Phản Ứng)", -0.92f, 0.01f, -8.12f),

            // Map 7: Phòng Lõi Trung Tâm (room7)
            new FixedMapSpawnerPoint("M7_SP1", 7, "Ổ Spawn #1 (Sảnh Trước Máy Phục Hồi)", 2.80f, 0.04f, 0.70f),
            new FixedMapSpawnerPoint("M7_SP2", 7, "Ổ Spawn #2 (Khu Trạm Năng Lượng Alpha)", 2.35f, 0.04f, 1.28f),
            new FixedMapSpawnerPoint("M7_SP3", 7, "Ổ Spawn #3 (Khu Trạm Năng Lượng Beta)", 4.85f, 0.04f, 1.25f),
        };
        [Serializable]
        public class MapCountEntry
        {
            public int mapIndex;
            public string enemyId;
            public int count;
        }

        [Serializable]
        public class LiveSpawnCommand
        {
            public int commandId;
            public int mapIndex;
            public string enemyId;
            public int count;
            public string timestamp;
        }

        private static readonly Dictionary<string, int> s_configuredCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, int> s_lastAppliedSceneCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, GameObject> s_cachedAssetPrefabs = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
        private static Scene s_lastAppliedScene;
        private static int s_lastProcessedCommandId = -1;
        private static bool s_initializedCommandBaseline = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            s_configuredCounts.Clear();
            s_lastAppliedSceneCounts.Clear();
            s_cachedAssetPrefabs.Clear();
            s_lastAppliedScene = default;
            s_lastProcessedCommandId = -1;
            s_initializedCommandBaseline = false;
        }

        public static int GetCurrentMapIndex()
        {
            string s = SceneManager.GetActiveScene().name;
            if (string.Equals(s, "SampleScene", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "Map1", StringComparison.OrdinalIgnoreCase)) return 1;
            if (string.Equals(s, "room2", StringComparison.OrdinalIgnoreCase) || s.IndexOf("Map2", StringComparison.OrdinalIgnoreCase) >= 0) return 2;
            if (string.Equals(s, "rom3", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "room3", StringComparison.OrdinalIgnoreCase) || s.IndexOf("Map3", StringComparison.OrdinalIgnoreCase) >= 0) return 3;
            if (s.IndexOf("Room4", StringComparison.OrdinalIgnoreCase) >= 0 || s.IndexOf("Map4", StringComparison.OrdinalIgnoreCase) >= 0) return 4;
            if (s.IndexOf("Map5", StringComparison.OrdinalIgnoreCase) >= 0 || s.IndexOf("Room5", StringComparison.OrdinalIgnoreCase) >= 0) return 5;
            if (s.IndexOf("Map6", StringComparison.OrdinalIgnoreCase) >= 0 || s.IndexOf("Room6", StringComparison.OrdinalIgnoreCase) >= 0) return 6;
            if (s.IndexOf("room7", StringComparison.OrdinalIgnoreCase) >= 0 || s.IndexOf("Map7", StringComparison.OrdinalIgnoreCase) >= 0) return 7;
            return 1;
        }

        /// <summary>
        /// Kiểm tra quái có phải là Quái Boss có ràng buộc nhiệm vụ mới được xuất hiện hay không.
        /// </summary>
        public static bool IsMissionGatedBoss(int mapIndex, string enemyId)
        {
            string norm = NormalizeEnemyId(enemyId);
            if (norm == "boss_final" || norm == "finalboss") return true;
            if (norm == "spiderboss") return true;
            // Boss Bọ Cánh Cứng ở Map 1 chỉ được mở khóa khi tới Nhiệm vụ 5 (sau khi chế tạo Búa Đá)
            if (mapIndex == 1 && norm == "beetle") return true;
            return false;
        }

        public static void ApplyServerMapSpawns(List<MapCountEntry> counts, LiveSpawnCommand liveCommand)
        {
            if (counts != null)
            {
                s_configuredCounts.Clear();
                for (int i = 0; i < counts.Count; i++)
                {
                    MapCountEntry entry = counts[i];
                    if (entry == null || string.IsNullOrWhiteSpace(entry.enemyId)) continue;
                    string key = BuildCountKey(entry.mapIndex, entry.enemyId);
                    s_configuredCounts[key] = Mathf.Clamp(entry.count, 0, 30);
                }

                // Chỉ tự bù số lượng đối với quái thường; giữ nguyên ràng buộc nhiệm vụ của Quái Boss
                TopUpCurrentMapConfiguredEnemies();
            }

            if (liveCommand != null && liveCommand.commandId > 0)
            {
                if (!s_initializedCommandBaseline)
                {
                    s_initializedCommandBaseline = true;
                    bool isRecent = false;
                    if (!string.IsNullOrEmpty(liveCommand.timestamp) && DateTime.TryParse(liveCommand.timestamp, out DateTime parsed))
                    {
                        isRecent = (DateTime.UtcNow - parsed.ToUniversalTime()).TotalSeconds <= 30.0;
                    }
                    if (!isRecent)
                    {
                        s_lastProcessedCommandId = liveCommand.commandId;
                        return;
                    }
                }

                if (liveCommand.commandId > s_lastProcessedCommandId)
                {
                    s_lastProcessedCommandId = liveCommand.commandId;
                    ExecuteLiveSpawnCommand(liveCommand);
                }
            }
        }

        public static int GetConfiguredCount(int mapIndex, string enemyId, int fallback)
        {
            string key = BuildCountKey(mapIndex, enemyId);
            if (s_configuredCounts.TryGetValue(key, out int count))
            {
                return Mathf.Clamp(count, 0, 30);
            }
            return fallback;
        }

        private static string NormalizeEnemyId(string enemyId)
        {
            string n = (enemyId ?? "Ant").Trim().ToLowerInvariant().Replace(" ", "").Replace("-", "");
            if (n == "finalboss") return "boss_final";
            if (n == "spider_boss") return "spiderboss";
            if (n == "mutant_blue_ant") return "mutantblueant";
            if (n == "rhino_beetle") return "rhinobeetle";
            if (n == "blight_drone") return "blightdrone";
            if (n == "security_drone" || n == "dragonfly") return "securitydrone";
            return n;
        }

        private static string BuildCountKey(int mapIndex, string enemyId)
        {
            return $"{mapIndex}:{NormalizeEnemyId(enemyId)}";
        }

        private static void TopUpCurrentMapConfiguredEnemies()
        {
            Scene currentScene = SceneManager.GetActiveScene();
            if (!currentScene.IsValid()) return;

            if (currentScene != s_lastAppliedScene)
            {
                s_lastAppliedScene = currentScene;
                s_lastAppliedSceneCounts.Clear();
            }

            int activeMap = GetCurrentMapIndex();
            foreach (var kv in s_configuredCounts)
            {
                int colon = kv.Key.IndexOf(':');
                if (colon <= 0) continue;
                if (!int.TryParse(kv.Key.Substring(0, colon), out int mapIdx) || mapIdx != activeMap) continue;
                string enemyId = kv.Key.Substring(colon + 1);

                // Giữ nguyên logic khóa theo nhiệm vụ cho Quái Boss (không tự động thả Boss sớm)
                if (IsMissionGatedBoss(activeMap, enemyId)) continue;
                // Map 6 là màn phòng thủ Máy Ly Tâm theo đợt (Wave), không thả tràn trước khi bật máy
                if (activeMap == 6) continue;

                int desiredCount = kv.Value;

                if (!s_lastAppliedSceneCounts.TryGetValue(kv.Key, out int prevConfigured))
                {
                    // Lần đồng bộ đầu tiên khi mới vào Scene: chỉ bù 1 lần nếu thiếu so với cấu hình Server
                    int existingCount = CountAliveEnemiesOfType(enemyId);
                    if (desiredCount > existingCount)
                    {
                        int delta = Mathf.Min(15, desiredCount - existingCount);
                        SpawnEnemiesInActiveScene(enemyId, delta, showToast: false);
                    }
                }
                else if (desiredCount > prevConfigured)
                {
                    // Trong cùng Scene: chỉ thả thêm đúng phần chênh lệch nếu Admin Web thực sự tăng số lượng cấu hình
                    // (KHÔNG tự hồi sinh lại quái mà người chơi đã tiêu diệt)
                    int delta = Mathf.Min(15, desiredCount - prevConfigured);
                    SpawnEnemiesInActiveScene(enemyId, delta, showToast: false);
                }

                s_lastAppliedSceneCounts[kv.Key] = desiredCount;
            }
        }

        private static int CountAliveEnemiesOfType(string enemyId)
        {
            string norm = NormalizeEnemyId(enemyId);
            if (norm == "securitydrone")
            {
                int dCount = 0;
                for (int i = 0; i < SecurityDroneAI.ActiveDrones.Count; i++)
                {
                    if (SecurityDroneAI.ActiveDrones[i] != null && SecurityDroneAI.ActiveDrones[i].IsAlive) dCount++;
                }
                if (dCount > 0) return dCount;
            }

            int count = 0;
            for (int i = 0; i < EnemyAI.ActiveEnemies.Count; i++)
            {
                EnemyAI e = EnemyAI.ActiveEnemies[i];
                if (e == null || !e.gameObject.activeInHierarchy || e.currentHealth <= 0f) continue;

                if (norm == "boss_final")
                {
                    if (e.GetComponent<FinalBossAI>() != null || e.species == EnemyAI.EnemySpecies.FinalBoss) count++;
                    continue;
                }
                if (norm == "spiderboss")
                {
                    if (e is SpiderBossAI) count++;
                    continue;
                }

                string sp = e.species.ToString().ToLowerInvariant();
                if (sp == norm)
                {
                    count++;
                }
            }
            return count;
        }

        private static void ExecuteLiveSpawnCommand(LiveSpawnCommand cmd)
        {
            int activeMap = GetCurrentMapIndex();
            if (cmd.mapIndex > 0 && cmd.mapIndex != activeMap)
            {
                return;
            }

            int qty = Mathf.Clamp(cmd.count, 1, 15);
            SpawnEnemiesInActiveScene(cmd.enemyId, qty, showToast: true);
        }

        public static void SpawnEnemiesInActiveScene(string enemyId, int count, bool showToast)
        {
            string norm = NormalizeEnemyId(enemyId);
            int activeMap = GetCurrentMapIndex();
            PlayerController pc = PlayerController.Instance ?? FindAnyObjectByType<PlayerController>();
            Vector3 playerPos = pc != null ? pc.transform.position : Vector3.zero;
            float groundY = pc != null ? pc.groundY : playerPos.y;
            float scaleMul = pc != null ? Mathf.Clamp(pc.worldScaleMultiplier, 0.5f, 4f) : (activeMap == 7 ? 3.2f : 1f);

            EnemyAI exactSceneTemplate = FindExactSceneEnemyTemplate(norm);
            GameObject assetPrefab = exactSceneTemplate == null ? ResolveReal3DEnemyPrefab(norm) : null;

            int spawned = 0;
            for (int i = 0; i < count; i++)
            {
                float angle = (i * (360f / Mathf.Max(1, count)) + UnityEngine.Random.Range(-18f, 18f)) * Mathf.Deg2Rad;
                float radius = UnityEngine.Random.Range(0.45f, 0.92f) * scaleMul;
                Vector3 pos = new Vector3(
                    playerPos.x + Mathf.Cos(angle) * radius,
                    groundY,
                    playerPos.z + Mathf.Sin(angle) * radius
                );
                if (pc != null && pc.limitToRoom)
                {
                    if (pc.maxX > pc.minX + 0.20f) pos.x = Mathf.Clamp(pos.x, pc.minX + 0.10f, pc.maxX - 0.10f);
                    if (pc.maxZ > pc.minZ + 0.20f) pos.z = Mathf.Clamp(pos.z, pc.minZ + 0.10f, pc.maxZ - 0.10f);
                }

                Quaternion facing = Quaternion.identity;
                Vector3 toPlayer = playerPos - pos;
                toPlayer.y = 0f;
                if (toPlayer.sqrMagnitude > 0.0004f)
                {
                    facing = Quaternion.LookRotation(toPlayer.normalized);
                }

                GameObject go = InstantiateRealEnemyInstance(norm, exactSceneTemplate, assetPrefab, pos, facing, scaleMul, activeMap, pc);
                if (go != null)
                {
                    go.name = $"AdminSpawn_{enemyId}_{Time.frameCount}_{i + 1}";
                    go.SetActive(true);
                    spawned++;
                }
            }

            if (showToast && spawned > 0)
            {
                ItemPickup.ShowToast($"👾 Admin vừa thả {spawned}x [{GetVietnameseEnemyLabel(norm)}] (Asset 3D) vào Map {activeMap}!");
            }
        }

        private static List<FixedMapSpawnerPoint> GetSpawnersForMap(int mapIndex)
        {
            List<FixedMapSpawnerPoint> list = new List<FixedMapSpawnerPoint>(3);
            for (int i = 0; i < s_fixedMapSpawners.Length; i++)
            {
                if (s_fixedMapSpawners[i].mapIndex == mapIndex)
                {
                    list.Add(s_fixedMapSpawners[i]);
                }
            }
            return list;
        }

        private static FixedMapSpawnerPoint ResolveSpawnerPoint(int mapIndex, string spawnerId, int cycleIndex)
        {
            if (!string.IsNullOrWhiteSpace(spawnerId) && !string.Equals(spawnerId.Trim(), "AUTO", StringComparison.OrdinalIgnoreCase))
            {
                string clean = spawnerId.Trim();
                for (int i = 0; i < s_fixedMapSpawners.Length; i++)
                {
                    if (s_fixedMapSpawners[i].mapIndex == mapIndex &&
                        string.Equals(s_fixedMapSpawners[i].id, clean, StringComparison.OrdinalIgnoreCase))
                    {
                        return s_fixedMapSpawners[i];
                    }
                }
            }

            List<FixedMapSpawnerPoint> mapList = GetSpawnersForMap(mapIndex);
            if (mapList.Count > 0)
            {
                return mapList[Mathf.Abs(cycleIndex) % mapList.Count];
            }
            return null;
        }

        private static Vector3 SnapSpawnPositionToFloor(Vector3 rawPos, float fallbackGroundY, PlayerController pc)
        {
            Vector3 pos = rawPos;
            if (pc != null && pc.limitToRoom)
            {
                if (pc.maxX > pc.minX + 0.20f) pos.x = Mathf.Clamp(pos.x, pc.minX + 0.10f, pc.maxX - 0.10f);
                if (pc.maxZ > pc.minZ + 0.20f) pos.z = Mathf.Clamp(pos.z, pc.minZ + 0.10f, pc.maxZ - 0.10f);
            }

            Vector3 rayOrigin = new Vector3(pos.x, Mathf.Max(pos.y, fallbackGroundY) + 0.35f, pos.z);
            RaycastHit[] hits = Physics.RaycastAll(rayOrigin, Vector3.down, 0.90f);
            float bestY = float.MinValue;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null || col.isTrigger) continue;
                if (col.GetComponentInParent<PlayerController>() != null || col.GetComponentInParent<EnemyAI>() != null) continue;
                if (hits[i].point.y > bestY)
                {
                    bestY = hits[i].point.y;
                }
            }

            pos.y = bestY > float.MinValue * 0.5f ? bestY : fallbackGroundY;
            return pos;
        }

        private static void EnsureFixedSpawnerVisualPad(FixedMapSpawnerPoint sp, Vector3 floorPos, float scaleMul)
        {
            if (sp == null) return;
            string padName = $"QuestMobSpawner_{sp.id}";
            if (GameObject.Find(padName) != null) return;

            GameObject root = new GameObject(padName);
            root.transform.position = new Vector3(floorPos.x, floorPos.y + 0.003f, floorPos.z);
            root.transform.localScale = Vector3.one * Mathf.Clamp(scaleMul, 0.8f, 3.2f);

            Material outerRingMat = ItemModelFactory.MakeMat(new Color(0.10f, 0.72f, 0.54f), 0.55f, 0.35f);
            Material corePadMat = ItemModelFactory.MakeMat(new Color(0.07f, 0.12f, 0.18f), 0.65f, 0.05f);
            Material runeMat = ItemModelFactory.MakeMat(new Color(0.96f, 0.52f, 0.14f), 0.50f, 0.48f);

            CreatePart(PrimitiveType.Cylinder, "SpawnerOuterRing", root.transform, Vector3.zero, Vector3.zero, new Vector3(0.18f, 0.0025f, 0.18f), outerRingMat);
            CreatePart(PrimitiveType.Cylinder, "SpawnerInnerPlate", root.transform, new Vector3(0f, 0.001f, 0f), Vector3.zero, new Vector3(0.14f, 0.0028f, 0.14f), corePadMat);
            CreatePart(PrimitiveType.Sphere, "SpawnerBioCore", root.transform, new Vector3(0f, 0.008f, 0f), Vector3.zero, new Vector3(0.032f, 0.014f, 0.032f), runeMat);
        }

        /// <summary>
        /// Tự động triệu hồi đúng chủng loại & số lượng quái còn thiếu cho Bước nhiệm vụ Đánh Quái tại Điểm Spawn cố định trên Map.
        /// Không bao giờ nhân đôi quái mỗi chu kỳ đồng bộ và tự động bù đúng số lượng nếu người chơi chuyển Map quay lại hoặc Admin tăng mục tiêu.
        /// </summary>
        public static int SyncQuestStepMonsterSpawns(
            string questKey,
            string stepKey,
            string enemyId,
            int targetTotalCount,
            int currentKilledCount,
            int targetMapIndex,
            string spawnerId,
            ref int totalSpawnedSoFar,
            ref string lastSpawnedSpecies,
            ref int lastSpawnedMapIndex,
            bool showToast,
            string questTitle,
            int stepNumber = 1,
            int totalSteps = 1)
        {
            if (string.IsNullOrWhiteSpace(questKey) || string.IsNullOrWhiteSpace(stepKey)) return 0;

            int activeMap = GetCurrentMapIndex();
            if (targetMapIndex > 0 && targetMapIndex != activeMap)
            {
                return 0;
            }

            string norm = NormalizeEnemyId(enemyId);

            // Nếu người chơi vừa chuyển sang Map này, khôi phục bộ đếm để số quái còn lại (chưa giết) xuất hiện tại Ổ Spawn của Map
            if (lastSpawnedMapIndex != activeMap)
            {
                lastSpawnedMapIndex = activeMap;
                totalSpawnedSoFar = Mathf.Clamp(currentKilledCount, 0, targetTotalCount);
            }

            // Nếu Admin đổi chủng loại quái của bước nhiệm vụ trên Web -> thu hồi quái cũ và spawn chủng loại mới
            if (!string.IsNullOrEmpty(lastSpawnedSpecies) && !string.Equals(lastSpawnedSpecies, norm, StringComparison.OrdinalIgnoreCase))
            {
                CleanupQuestSpawnedMonsters(questKey, stepKey);
                totalSpawnedSoFar = Mathf.Clamp(currentKilledCount, 0, targetTotalCount);
            }
            lastSpawnedSpecies = norm;

            // Đếm số quái thuộc đúng (questKey, stepKey) vẫn đang còn sống trên bản đồ
            int aliveTagged = 0;
            QuestSpawnedEnemyTag[] tags = FindObjectsByType<QuestSpawnedEnemyTag>(FindObjectsSortMode.None);
            for (int i = 0; i < tags.Length; i++)
            {
                QuestSpawnedEnemyTag tag = tags[i];
                if (tag == null || !tag.gameObject.activeInHierarchy) continue;
                if (!string.Equals(tag.questKey, questKey, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(tag.stepKey, stepKey, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                EnemyAI e = tag.GetComponent<EnemyAI>();
                if (e != null && e.currentHealth > 0f)
                {
                    aliveTagged++;
                }
            }

            int remainingToKill = Mathf.Max(0, targetTotalCount - currentKilledCount);
            int budgetLeft = Mathf.Max(0, targetTotalCount - totalSpawnedSoFar);
            int missingOnField = Mathf.Max(0, remainingToKill - aliveTagged);
            int toSpawn = Mathf.Clamp(Mathf.Min(budgetLeft, missingOnField), 0, 50);
            if (toSpawn <= 0) return 0;

            PlayerController pc = PlayerController.Instance ?? FindAnyObjectByType<PlayerController>();
            Vector3 playerPos = pc != null ? pc.transform.position : Vector3.zero;
            float groundY = pc != null ? pc.groundY : playerPos.y;
            float scaleMul = pc != null ? Mathf.Clamp(pc.worldScaleMultiplier, 0.5f, 4f) : (activeMap == 7 ? 3.2f : 1f);

            EnemyAI exactSceneTemplate = FindExactSceneEnemyTemplate(norm);
            GameObject assetPrefab = exactSceneTemplate == null ? ResolveReal3DEnemyPrefab(norm) : null;

            bool isAutoSpread = string.IsNullOrWhiteSpace(spawnerId) || string.Equals(spawnerId.Trim(), "AUTO", StringComparison.OrdinalIgnoreCase);
            FixedMapSpawnerPoint primarySpawner = ResolveSpawnerPoint(activeMap, spawnerId, 0);

            int spawned = 0;
            for (int i = 0; i < toSpawn; i++)
            {
                FixedMapSpawnerPoint sp = isAutoSpread
                    ? ResolveSpawnerPoint(activeMap, "AUTO", i)
                    : primarySpawner;

                Vector3 center = sp != null ? sp.position : playerPos;
                center.y = groundY;
                Vector3 snappedCenter = SnapSpawnPositionToFloor(center, groundY, pc);
                if (sp != null)
                {
                    EnsureFixedSpawnerVisualPad(sp, snappedCenter, scaleMul);
                }

                float angle = ((i * (360f / Mathf.Max(1, toSpawn))) + 25f) * Mathf.Deg2Rad;
                float ringRadius = (toSpawn == 1 ? 0.06f : UnityEngine.Random.Range(0.11f, 0.24f)) * scaleMul;
                Vector3 candidatePos = new Vector3(
                    snappedCenter.x + Mathf.Cos(angle) * ringRadius,
                    snappedCenter.y,
                    snappedCenter.z + Mathf.Sin(angle) * ringRadius
                );
                Vector3 finalPos = SnapSpawnPositionToFloor(candidatePos, snappedCenter.y, pc);

                Quaternion facing = Quaternion.identity;
                Vector3 toPlayer = playerPos - finalPos;
                toPlayer.y = 0f;
                if (toPlayer.sqrMagnitude > 0.0004f)
                {
                    facing = Quaternion.LookRotation(toPlayer.normalized);
                }

                GameObject go = InstantiateRealEnemyInstance(norm, exactSceneTemplate, assetPrefab, finalPos, facing, scaleMul, activeMap, pc);
                if (go != null)
                {
                    go.name = $"QuestSpawn_{questKey}_{norm}_{totalSpawnedSoFar + spawned + 1}";
                    QuestSpawnedEnemyTag tag = go.GetComponent<QuestSpawnedEnemyTag>();
                    if (tag == null) tag = go.AddComponent<QuestSpawnedEnemyTag>();
                    tag.questKey = questKey;
                    tag.stepKey = stepKey;
                    tag.speciesNorm = norm;
                    tag.spawnerId = sp != null ? sp.id : "AUTO";
                    go.SetActive(true);
                    spawned++;
                }
            }

            totalSpawnedSoFar += spawned;

            if (showToast && spawned > 0)
            {
                string spLabel = (!isAutoSpread && primarySpawner != null) ? primarySpawner.label : $"các Ổ Spawn cố định Map {activeMap}";
                string stepPrefix = totalSteps > 1 ? $"[{questTitle} — Đợt Bước {stepNumber}/{totalSteps}]" : $"Nhiệm vụ [{questTitle}]";
                ItemPickup.ShowToast($"👾 {stepPrefix}: Xuất hiện {spawned}x {GetVietnameseEnemyLabel(norm)} tại {spLabel}!");
            }

            return spawned;
        }

        public static void CleanupQuestSpawnedMonsters(string questKey, string stepKey = null, bool onlyAlive = false)
        {
            if (string.IsNullOrWhiteSpace(questKey)) return;
            QuestSpawnedEnemyTag[] tags = FindObjectsByType<QuestSpawnedEnemyTag>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < tags.Length; i++)
            {
                QuestSpawnedEnemyTag tag = tags[i];
                if (tag == null) continue;
                if (!string.Equals(tag.questKey, questKey, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrEmpty(stepKey) && !string.Equals(tag.stepKey, stepKey, StringComparison.OrdinalIgnoreCase)) continue;
                if (onlyAlive)
                {
                    EnemyAI e = tag.GetComponent<EnemyAI>();
                    if (e != null && e.currentHealth <= 0f) continue;
                }
                Destroy(tag.gameObject);
            }
        }

        private static EnemyAI FindExactSceneEnemyTemplate(string norm)
        {
            int activeMap = GetCurrentMapIndex();
            EnemyAI[] all = FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                EnemyAI e = all[i];
                if (e == null) continue;
                // Không dùng bản sao quái nhiệm vụ hoặc quái đã chết làm mẫu clone
                if (e.GetComponent<QuestSpawnedEnemyTag>() != null) continue;
                if (e.gameObject.activeInHierarchy && e.currentHealth <= 0f) continue;
                // Ở Map 1, Enemy_Beetle có sẵn trong scene là Boss Bọ Cánh Cứng (tỷ lệ lớn 1.35x) -> dùng Prefab Beetle thường cho quái nhiệm vụ
                if (activeMap == 1 && norm == "beetle" && !string.IsNullOrEmpty(e.enemyName) && e.enemyName.Contains("Boss"))
                {
                    continue;
                }
                // Phải có MeshRenderer hoặc SkinnedMeshRenderer thật (tránh tuyệt đối clone nhầm object rỗng)
                if (e.GetComponentInChildren<SkinnedMeshRenderer>(true) == null &&
                    e.GetComponentInChildren<MeshRenderer>(true) == null)
                {
                    continue;
                }

                bool isFinal = e.GetComponent<FinalBossAI>() != null || e.species == EnemyAI.EnemySpecies.FinalBoss;
                bool isSpider = e is SpiderBossAI;

                if (norm == "boss_final" && isFinal) return e;
                if (norm == "spiderboss" && isSpider) return e;
                if (isFinal || isSpider) continue;

                string sp = e.species.ToString().ToLowerInvariant();
                if (sp == norm)
                {
                    return e;
                }
            }
            return null;
        }

        private static GameObject ResolveReal3DEnemyPrefab(string norm)
        {
            if (s_cachedAssetPrefabs.TryGetValue(norm, out GameObject cached) && cached != null)
            {
                return cached;
            }

            GameObject loaded = null;

            // 1. Thử nạp từ thư mục Resources (có sẵn cả trong Editor lẫn bản Build)
            switch (norm)
            {
                case "ant":
                    loaded = Resources.Load<GameObject>("Enemy_Ant");
                    break;
                case "mutantblueant":
                    loaded = Resources.Load<GameObject>("Room2_MutantBlueAnt");
                    break;
                case "rhinobeetle":
                    loaded = Resources.Load<GameObject>("Room2_RhinoBeetle");
                    break;
                case "blightdrone":
                case "securitydrone":
                    loaded = Resources.Load<GameObject>("Room2_BlightDrone");
                    break;
                case "beetle":
                case "boss_final":
                    loaded = Resources.Load<GameObject>("Enemy_Beetle");
                    break;
            }

#if UNITY_EDITOR
            // 2. Trong Unity Editor: Nạp trực tiếp đúng Prefab / Model FBX 3D gốc của từng loài trong dự án
            if (loaded == null)
            {
                string[] candidatePaths = GetEditorAssetPathsForSpecies(norm);
                for (int i = 0; i < candidatePaths.Length; i++)
                {
                    loaded = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(candidatePaths[i]);
                    if (loaded != null) break;
                }
            }
#endif

            if (loaded != null)
            {
                s_cachedAssetPrefabs[norm] = loaded;
            }
            return loaded;
        }

#if UNITY_EDITOR
        private static string[] GetEditorAssetPathsForSpecies(string norm)
        {
            switch (norm)
            {
                case "ant":
                    return new[]
                    {
                        "Assets/Prefabs/Enemy_Ant.prefab",
                        "Assets/enemy côn trùng/enemy côn trùng/Stylized Ant Character/Stylized Ant Character/Prefabs/Ant_Red.prefab",
                        "Assets/enemy côn trùng/enemy côn trùng/Stylized Ant Character/Stylized Ant Character/FBX/Mesh/SK_Ant.fbx"
                    };
                case "mutantblueant":
                    return new[]
                    {
                        "Assets/Resources/Room2_MutantBlueAnt.prefab",
                        "Assets/enemy côn trùng/enemy côn trùng/Stylized Ant Character/Stylized Ant Character/Prefabs/Ant_Blue.prefab",
                        "Assets/Prefabs/Enemy_Ant.prefab"
                    };
                case "beetle":
                case "boss_final":
                    return new[]
                    {
                        "Assets/Prefabs/Enemy_Beetle.prefab",
                        "Assets/enemy côn trùng/enemy côn trùng/Nightmare Beetle/Nightmare Beetle/prefab/Nightmare Beetle.prefab",
                        "Assets/enemy côn trùng/enemy côn trùng/Nightmare Beetle/Nightmare Beetle/Base mesh/Base mesh.fbx"
                    };
                case "rhinobeetle":
                    return new[]
                    {
                        "Assets/Resources/Room2_RhinoBeetle.prefab",
                        "Assets/enemy côn trùng/enemy côn trùng/a-rhino-beetle/a-rhino-beetle/source/rhino_beetle_study.fbx"
                    };
                case "blightdrone":
                case "securitydrone":
                    return new[]
                    {
                        "Assets/Resources/Room2_BlightDrone.prefab",
                        "Assets/enemy côn trùng/enemy côn trùng/vampirical-blight-drone/vampirical-blight-drone/source/Fireborne Blight.fbx"
                    };
                case "spiderboss":
                    return new[]
                    {
                        "Assets/AssetStorage/Room4/Spider/fbx/model.fbx"
                    };
                default:
                    return new[]
                    {
                        "Assets/Prefabs/Enemy_Ant.prefab",
                        "Assets/Prefabs/Enemy_Beetle.prefab"
                    };
            }
        }
#endif

        private static GameObject InstantiateRealEnemyInstance(
            string norm,
            EnemyAI exactSceneTemplate,
            GameObject assetPrefab,
            Vector3 pos,
            Quaternion facing,
            float scaleMul,
            int activeMap,
            PlayerController pc)
        {
            GameObject go = null;
            bool clonedFromConfiguredSceneEnemy = false;

            if (exactSceneTemplate != null)
            {
                bool wasActive = exactSceneTemplate.gameObject.activeSelf;
                exactSceneTemplate.gameObject.SetActive(false);
                go = UnityEngine.Object.Instantiate(exactSceneTemplate.gameObject, pos, facing);
                exactSceneTemplate.gameObject.SetActive(wasActive);
                clonedFromConfiguredSceneEnemy = true;
            }
            else if (assetPrefab != null)
            {
                go = UnityEngine.Object.Instantiate(assetPrefab, pos, facing);
            }
            else
            {
                // Phòng hờ cuối cùng trên bản Build độc lập không có Resources: lắp mô hình Côn Trùng 3D đa khớp (đầu, ngực, bụng, 6 chân, càng, mắt kép) - KHÔNG BAO GIỜ dùng viên nhộng Capsule
                go = BuildArticulated3DInsectModel(norm);
                go.transform.SetPositionAndRotation(pos, facing);
            }

            if (go == null) return null;

            EnemyAI.EnemySpecies targetSpecies = MapNormToSpecies(norm);

            // Gắn Animator Controller chuẩn cho các model FBX gốc nếu chưa được gán sẵn
            AttachSpeciesAnimatorControllerIfNeeded(go, norm);

            // Chuẩn hóa kích thước hiển thị 3D thực tế khớp với tỷ lệ Map hiện tại (tránh FBX gốc quá khổng lồ hoặc quá bé)
            if (!clonedFromConfiguredSceneEnemy)
            {
                float baseScale = GetDefaultTransformScale(norm) * scaleMul;
                go.transform.localScale = Vector3.one * baseScale;
                float desiredWorldSize = GetDesiredWorldVisualSize(norm) * scaleMul;
                NormalizeEnemyVisualBounds(go, desiredWorldSize);
            }

            // Đảm bảo có Trigger Collider phục vụ va chạm cận chiến của PlayerController
            EnsureTriggerCollider(go);

            // Gắn đúng script AI theo loài (SpiderBossAI / FinalBossAI / EnemyAI)
            EnemyAI ai = ConfigureEnemyAIComponent(go, norm, targetSpecies, pos, scaleMul, activeMap, pc);

            // Quét bảo vệ Shader + gán Texture màu gốc theo loài để quái luôn có màu sắc chân thực trên mọi Map
            if (ai != null)
            {
                AssetMaterialColorGuard.EnsureEnemyColored(ai);
            }
            else
            {
                AssetMaterialColorGuard.EnsureGameObjectColored(go, AssetMaterialColorGuard.GetSpeciesFallbackColor(targetSpecies), null, null, tintWhiteUntextured: true);
            }

            return go;
        }

        private static EnemyAI.EnemySpecies MapNormToSpecies(string norm)
        {
            switch (norm)
            {
                case "beetle": return EnemyAI.EnemySpecies.Beetle;
                case "mutantblueant": return EnemyAI.EnemySpecies.MutantBlueAnt;
                case "rhinobeetle": return EnemyAI.EnemySpecies.RhinoBeetle;
                case "blightdrone":
                case "securitydrone": return EnemyAI.EnemySpecies.BlightDrone;
                case "boss_final": return EnemyAI.EnemySpecies.FinalBoss;
                case "spiderboss": return EnemyAI.EnemySpecies.BlightDrone;
                case "ant":
                default: return EnemyAI.EnemySpecies.Ant;
            }
        }

        private static void AttachSpeciesAnimatorControllerIfNeeded(GameObject go, string norm)
        {
#if UNITY_EDITOR
            Animator anim = go.GetComponentInChildren<Animator>(true);
            if (anim == null) anim = go.AddComponent<Animator>();
            if (anim.runtimeAnimatorController != null) return;

            string controllerPath = null;
            if (norm == "spiderboss")
            {
                controllerPath = "Assets/AssetStorage/Room4/Spider/SpiderBoss_Animator.controller";
            }
            else if (norm == "ant" || norm == "mutantblueant")
            {
                controllerPath = "Assets/Prefabs/Enemy_Ant_Animator.controller";
            }
            else if (norm == "beetle" || norm == "boss_final")
            {
                controllerPath = "Assets/enemy côn trùng/enemy côn trùng/Nightmare Beetle/Nightmare Beetle/Nightmare Beetle Animator Controller.controller";
            }

            if (!string.IsNullOrEmpty(controllerPath))
            {
                RuntimeAnimatorController ctrl = UnityEditor.AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(controllerPath);
                if (ctrl != null)
                {
                    anim.runtimeAnimatorController = ctrl;
                }
            }
#endif
        }

        private static float GetDefaultTransformScale(string norm)
        {
            switch (norm)
            {
                case "boss_final": return 0.034f;
                case "spiderboss": return 0.16f;
                case "rhinobeetle": return 0.024f;
                case "beetle": return 0.019f;
                case "blightdrone":
                case "securitydrone": return 0.022f;
                default: return 0.020f;
            }
        }

        private static float GetDesiredWorldVisualSize(string norm)
        {
            switch (norm)
            {
                case "boss_final": return 0.22f;
                case "spiderboss": return 0.18f;
                case "rhinobeetle": return 0.125f;
                case "beetle": return 0.105f;
                case "blightdrone":
                case "securitydrone": return 0.110f;
                case "ant":
                case "mutantblueant":
                default: return 0.095f;
            }
        }

        private static void NormalizeEnemyVisualBounds(GameObject enemyGo, float desiredWorldSize)
        {
            Renderer[] renderers = enemyGo.GetComponentsInChildren<Renderer>(true);
            if (renderers == null || renderers.Length == 0) return;

            Bounds b = default;
            bool hasBounds = false;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null || r is LineRenderer || r is ParticleSystemRenderer) continue;
                if (r.gameObject.name.IndexOf("Stand", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    r.gameObject.name.Equals("Plane", StringComparison.OrdinalIgnoreCase))
                {
                    r.gameObject.SetActive(false);
                    continue;
                }
                if (!hasBounds)
                {
                    b = r.bounds;
                    hasBounds = true;
                }
                else
                {
                    b.Encapsulate(r.bounds);
                }
            }

            if (!hasBounds) return;
            float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (maxDim > 0.0001f && (maxDim > desiredWorldSize * 1.55f || maxDim < desiredWorldSize * 0.48f))
            {
                float factor = desiredWorldSize / maxDim;
                enemyGo.transform.localScale *= factor;
            }
        }

        private static void EnsureTriggerCollider(GameObject go)
        {
            Collider existing = go.GetComponent<Collider>();
            if (existing == null)
            {
                SphereCollider sc = go.AddComponent<SphereCollider>();
                sc.isTrigger = true;
                sc.radius = 0.85f;
            }
            foreach (Collider c in go.GetComponentsInChildren<Collider>(true))
            {
                if (c != null) c.isTrigger = true;
            }
        }

        private static EnemyAI ConfigureEnemyAIComponent(
            GameObject go,
            string norm,
            EnemyAI.EnemySpecies targetSpecies,
            Vector3 pos,
            float scaleMul,
            int activeMap,
            PlayerController pc)
        {
            if (norm == "spiderboss")
            {
                EnemyAI oldPlain = go.GetComponent<EnemyAI>();
                if (oldPlain != null && !(oldPlain is SpiderBossAI))
                {
                    UnityEngine.Object.DestroyImmediate(oldPlain);
                }
                SpiderBossAI spider = go.GetComponent<SpiderBossAI>();
                if (spider == null) spider = go.AddComponent<SpiderBossAI>();
                spider.species = EnemyAI.EnemySpecies.BlightDrone;
                spider.preserveCustomScale = true;
                spider.enemyName = "NHỆN KHỔNG LỒ (MINI-BOSS)";
                spider.bossMaxHealth = 220f;
                spider.maxHealth = 220f;
                spider.currentHealth = 220f;
                spider.bossAttackDamage = 18f;
                spider.attackDamage = 18f;
                spider.moveSpeed = 0.24f * scaleMul;
                spider.patrolSpeed = 0.14f * scaleMul;
                spider.detectionRange = 0.75f * scaleMul;
                spider.attackRange = 0.20f * scaleMul;
                spider.territoryCenter = pos;
                spider.arenaGroundY = pos.y;
                spider.clampToArena = (activeMap == 4);
                spider.animator = go.GetComponentInChildren<Animator>(true);
                spider.ApplyServerConfig();
                return spider;
            }

            EnemyAI ai = go.GetComponent<EnemyAI>();
            if (ai == null) ai = go.AddComponent<EnemyAI>();

            ai.species = targetSpecies;
            ai.preserveCustomScale = true;
            ai.enemyName = GetVietnameseEnemyLabel(norm);
            ai.territoryCenter = pos;
            ai.territoryRadius = 0.42f * scaleMul;
            ai.useTerritoryPatrol = true;
            ai.animator = go.GetComponentInChildren<Animator>(true);

            ApplyDefaultStatsByNorm(ai, norm, scaleMul);

            if (norm == "boss_final")
            {
                FinalBossAI finalBoss = go.GetComponent<FinalBossAI>();
                if (finalBoss == null) finalBoss = go.AddComponent<FinalBossAI>();
                finalBoss.floorY = pos.y;
                finalBoss.worldScaleFactor = scaleMul;
                if (pc != null && pc.limitToRoom && pc.maxX > pc.minX)
                {
                    finalBoss.arenaMinX = pc.minX + 0.12f;
                    finalBoss.arenaMaxX = pc.maxX - 0.12f;
                    finalBoss.arenaMinZ = pc.minZ + 0.12f;
                    finalBoss.arenaMaxZ = pc.maxZ - 0.12f;
                }
                finalBoss.SetBossWorldScale(go.transform.localScale.x, 1.45f);
                finalBoss.ApplyServerConfig();
            }
            else
            {
                ai.ApplyServerConfig();
                ai.RebuildWaypoints();
            }

            return ai;
        }

        private static void ApplyDefaultStatsByNorm(EnemyAI ai, string norm, float scaleMul)
        {
            switch (norm)
            {
                case "beetle":
                    ai.maxHealth = 50f;
                    ai.currentHealth = 50f;
                    ai.attackDamage = 13f;
                    ai.moveSpeed = 0.22f * scaleMul;
                    break;
                case "mutantblueant":
                    ai.maxHealth = 55f;
                    ai.currentHealth = 55f;
                    ai.attackDamage = 14f;
                    ai.moveSpeed = 0.25f * scaleMul;
                    break;
                case "rhinobeetle":
                    ai.maxHealth = 85f;
                    ai.currentHealth = 85f;
                    ai.attackDamage = 18f;
                    ai.moveSpeed = 0.20f * scaleMul;
                    break;
                case "blightdrone":
                case "securitydrone":
                    ai.maxHealth = 60f;
                    ai.currentHealth = 60f;
                    ai.attackDamage = 15f;
                    ai.moveSpeed = 0.27f * scaleMul;
                    break;
                case "boss_final":
                    ai.maxHealth = 320f;
                    ai.currentHealth = 320f;
                    ai.attackDamage = 20f;
                    ai.moveSpeed = 0.30f * scaleMul;
                    ai.showTopScreenHealthBar = true;
                    break;
                case "ant":
                default:
                    ai.maxHealth = 35f;
                    ai.currentHealth = 35f;
                    ai.attackDamage = 10f;
                    ai.moveSpeed = 0.24f * scaleMul;
                    break;
            }
            ai.patrolSpeed = ai.moveSpeed * 0.65f;
            ai.detectionRange = 0.55f * scaleMul;
            ai.attackRange = 0.16f * scaleMul;
            ai.minStopDistance = 0.09f * scaleMul;
            ai.showHealthBar = true;
            ai.healthBarVisibleDistance = 0.55f * scaleMul;
            ai.healthBarHeightOffset = 0.085f * scaleMul;
        }

        /// <summary>
        /// Mô hình Côn Trùng 3D đa khớp dự phòng cho bản Build độc lập (gồm đầu, mắt kép phát sáng, càng/sừng, ngực, bụng, 6 chân đốt, cánh).
        /// Tuyệt đối không dùng khối viên nhộng đơn lẻ.
        /// </summary>
        private static GameObject BuildArticulated3DInsectModel(string norm)
        {
            EnemyAI.EnemySpecies sp = MapNormToSpecies(norm);
            Color carapaceCol = AssetMaterialColorGuard.GetSpeciesFallbackColor(sp, norm == "spiderboss", norm == "boss_final");
            Color darkLimbCol = new Color(carapaceCol.r * 0.55f, carapaceCol.g * 0.55f, carapaceCol.b * 0.58f, 1f);
            Color eyeCol = (norm == "mutantblueant" || norm == "securitydrone")
                ? new Color(0.20f, 0.92f, 1.0f, 1f)
                : new Color(0.95f, 0.22f, 0.16f, 1f);

            Material shellMat = ItemModelFactory.MakeMat(carapaceCol, 0.48f, 0.04f);
            Material limbMat = ItemModelFactory.MakeMat(darkLimbCol, 0.32f, 0f);
            Material eyeMat = ItemModelFactory.MakeMat(eyeCol, 0.65f, 0.45f);

            GameObject root = new GameObject($"Insect3D_{norm}");

            CreatePart(PrimitiveType.Sphere, "Abdomen", root.transform, new Vector3(0f, 0.38f, -0.58f), Vector3.zero, new Vector3(0.82f, 0.64f, 1.12f), shellMat);
            CreatePart(PrimitiveType.Sphere, "Thorax", root.transform, new Vector3(0f, 0.36f, 0.15f), Vector3.zero, new Vector3(0.62f, 0.52f, 0.72f), shellMat);
            CreatePart(PrimitiveType.Sphere, "Head", root.transform, new Vector3(0f, 0.40f, 0.72f), Vector3.zero, new Vector3(0.48f, 0.42f, 0.48f), shellMat);

            CreatePart(PrimitiveType.Sphere, "Eye_L", root.transform, new Vector3(-0.18f, 0.46f, 0.88f), Vector3.zero, new Vector3(0.13f, 0.13f, 0.13f), eyeMat);
            CreatePart(PrimitiveType.Sphere, "Eye_R", root.transform, new Vector3(0.18f, 0.46f, 0.88f), Vector3.zero, new Vector3(0.13f, 0.13f, 0.13f), eyeMat);

            CreatePart(PrimitiveType.Cube, "Mandible_L", root.transform, new Vector3(-0.12f, 0.34f, 1.02f), new Vector3(0f, 22f, 0f), new Vector3(0.06f, 0.06f, 0.26f), limbMat);
            CreatePart(PrimitiveType.Cube, "Mandible_R", root.transform, new Vector3(0.12f, 0.34f, 1.02f), new Vector3(0f, -22f, 0f), new Vector3(0.06f, 0.06f, 0.26f), limbMat);

            if (norm == "rhinobeetle" || norm == "boss_final")
            {
                CreatePart(PrimitiveType.Cylinder, "RhinoHorn", root.transform, new Vector3(0f, 0.66f, 1.02f), new Vector3(46f, 0f, 0f), new Vector3(0.11f, 0.36f, 0.11f), limbMat);
            }

            int legPairs = norm == "spiderboss" ? 4 : 3;
            for (int p = 0; p < legPairs; p++)
            {
                float zOff = 0.42f - p * 0.34f;
                for (int side = -1; side <= 1; side += 2)
                {
                    CreatePart(PrimitiveType.Cube, $"Femur_{p}_{side}", root.transform,
                        new Vector3(side * 0.44f, 0.34f, zOff),
                        new Vector3(0f, side * (p - 1) * 14f, side * -24f),
                        new Vector3(0.46f, 0.07f, 0.07f), limbMat);
                    CreatePart(PrimitiveType.Cube, $"Tibia_{p}_{side}", root.transform,
                        new Vector3(side * 0.72f, 0.16f, zOff),
                        new Vector3(0f, side * (p - 1) * 14f, side * 52f),
                        new Vector3(0.42f, 0.055f, 0.055f), limbMat);
                }
            }

            if (norm == "blightdrone" || norm == "securitydrone")
            {
                Material wingMat = ItemModelFactory.MakeGlassMat(new Color(0.75f, 0.92f, 1f, 1f), 0.35f, 0.72f);
                CreatePart(PrimitiveType.Cube, "Wing_L", root.transform, new Vector3(-0.56f, 0.64f, 0.08f), new Vector3(6f, -14f, 12f), new Vector3(0.88f, 0.02f, 0.32f), wingMat);
                CreatePart(PrimitiveType.Cube, "Wing_R", root.transform, new Vector3(0.56f, 0.64f, 0.08f), new Vector3(6f, 14f, -12f), new Vector3(0.88f, 0.02f, 0.32f), wingMat);
            }

            return root;
        }

        private static void CreatePart(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 localEuler, Vector3 localScale, Material mat)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            part.name = name;
            Collider col = part.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.Destroy(col);
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPos;
            part.transform.localRotation = Quaternion.Euler(localEuler);
            part.transform.localScale = localScale;
            Renderer r = part.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
        }

        private static string GetVietnameseEnemyLabel(string norm)
        {
            switch (norm)
            {
                case "beetle": return "Bọ Cánh Cứng Độc";
                case "ant": return "Kiến Khổng Lồ";
                case "mutantblueant": return "Kiến Băng Đột Biến";
                case "rhinobeetle": return "Bọ Tê Giác Hắc Ám";
                case "blightdrone": return "Nhện Quỷ Ống Gió";
                case "spiderboss": return "Nhện Khổng Lồ (Mini-Boss)";
                case "securitydrone": return "Robot Chuồn Chuồn";
                case "boss_final": return "👑 Thủ Lĩnh Đột Biến";
                default: return "Quái Vật Đột Biến";
            }
        }
    }
}
