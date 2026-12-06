using System.Collections.Generic;
using UnityEngine;

namespace ProjectShrink.Room5
{
    /// <summary>
    /// Chặn va chạm cứng cho toàn bộ vật thể/đồ đạc trong Map 5 (tủ, kệ, thùng, bàn thí nghiệm,
    /// bồn ống nghiệm, cột laser, bàn điều khiển...) mà không cần sửa PlayerController.cs.
    /// Tự động quét Renderer vật cản 1 lần lúc Start() và đẩy Player ra khỏi vật cản ở LateUpdate().
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class Room5ObstacleBlocker : MonoBehaviour
    {
        public float playerRadius = 0.030f;

        private readonly List<Bounds> solidObstacles = new List<Bounds>();
        private Transform playerTransform;
        private bool initialized = false;

        public bool IsPositionClear(Vector3 pos, float clearance = 0.08f)
        {
            if (!initialized) TryInitialize();
            for (int i = 0; i < solidObstacles.Count; i++)
            {
                Bounds b = solidObstacles[i];
                if (pos.x >= b.min.x - clearance && pos.x <= b.max.x + clearance &&
                    pos.z >= b.min.z - clearance && pos.z <= b.max.z + clearance)
                {
                    return false;
                }
            }
            return true;
        }

        private void Start()
        {
            TryInitialize();
        }

        private void TryInitialize()
        {
            if (initialized) return;

            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p == null) return;
            playerTransform = p.transform;
            float floorY = playerTransform.position.y;

            solidObstacles.Clear();

            // 1. Quét toàn bộ đồ đạc/vật cản trong Map 5 (tủ kệ, hộp, bàn, bồn ống nghiệm, khối trứng...)
            Renderer[] allRenderers = FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            for (int i = 0; i < allRenderers.Length; i++)
            {
                Renderer r = allRenderers[i];
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;

                // Bỏ qua nhân vật, quái vật, vật phẩm nhặt được, tia laser, cổng thoát
                if (r.transform.root == playerTransform.root) continue;
                if (r.GetComponentInParent<EnemyAI>() != null) continue;
                if (r.GetComponentInParent<ItemPickup>() != null) continue;
                if (r.GetComponentInParent<Room5LaserBeam>() != null) continue;
                if (r.GetComponentInParent<Room5LightScanner>() != null) continue;

                string goName = r.gameObject.name.ToLowerInvariant();
                if (goName.Contains("nen_kim_loai") || goName.Contains("floor") || goName.Contains("ceiling") ||
                    goName.Contains("exit_to_map6") || goName.Contains("den") || goName.Contains("light"))
                    continue;

                // Kiểm tra material của sàn/đèn
                bool isFloorOrLightMat = false;
                if (r.sharedMaterials != null)
                {
                    for (int m = 0; m < r.sharedMaterials.Length; m++)
                    {
                        if (r.sharedMaterials[m] == null) continue;
                        string mn = r.sharedMaterials[m].name.ToLowerInvariant();
                        if (mn.Contains("nen_kim_loai") || mn == "den" || mn == "den1")
                        {
                            isFloorOrLightMat = true;
                            break;
                        }
                    }
                }
                if (isFloorOrLightMat) continue;

                Bounds b = r.bounds;

                // Bỏ qua vật thể quá thấp (nằm dưới/sát sàn) hoặc treo cao trên đầu
                if (b.max.y <= floorY + 0.025f || b.min.y >= floorY + 0.14f) continue;

                // Bỏ qua mesh vỏ phòng khổng lồ bao trùm cả căn phòng (tránh nhốt player)
                if (b.size.x > 1.8f && b.size.z > 1.1f) continue;

                // Bỏ qua vật thể đang chứa ngay điểm spawn ban đầu của player
                if (b.Contains(new Vector3(playerTransform.position.x, b.center.y, playerTransform.position.z)))
                    continue;

                // Thu nhẹ 1.5cm ở cạnh để di chuyển quanh góc đồ đạc mượt hơn
                Vector3 shrunkSize = new Vector3(
                    Mathf.Max(0.02f, b.size.x - 0.03f),
                    b.size.y,
                    Mathf.Max(0.02f, b.size.z - 0.03f)
                );
                solidObstacles.Add(new Bounds(b.center, shrunkSize));
            }

            initialized = true;
            Debug.Log($"🧱 [Room5ObstacleBlocker] Đã đăng ký {solidObstacles.Count} vật cản rắn trong Map 5 (chặn xuyên vật phẩm/tủ/bàn/console).");
        }

        private void LateUpdate()
        {
            if (!initialized)
            {
                TryInitialize();
                if (!initialized) return;
            }

            if (playerTransform == null || solidObstacles.Count == 0) return;

            Vector3 p = playerTransform.position;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < solidObstacles.Count; i++)
                {
                    Bounds b = solidObstacles[i];
                    float minX = b.min.x - playerRadius;
                    float maxX = b.max.x + playerRadius;
                    float minZ = b.min.z - playerRadius;
                    float maxZ = b.max.z + playerRadius;

                    if (p.x > minX && p.x < maxX && p.z > minZ && p.z < maxZ)
                    {
                        float pushLeft = Mathf.Abs(p.x - minX);
                        float pushRight = Mathf.Abs(maxX - p.x);
                        float pushBack = Mathf.Abs(p.z - minZ);
                        float pushFront = Mathf.Abs(maxZ - p.z);

                        float minPen = Mathf.Min(Mathf.Min(pushLeft, pushRight), Mathf.Min(pushBack, pushFront));
                        if (minPen == pushLeft) p.x = minX;
                        else if (minPen == pushRight) p.x = maxX;
                        else if (minPen == pushBack) p.z = minZ;
                        else p.z = maxZ;
                    }
                }
            }
            playerTransform.position = p;
        }
    }
}
