using System.Collections.Generic;
using UnityEngine;

namespace ProjectShrink.Room4
{
    /// <summary>
    /// Chặn cứng va chạm cho các bức tường ngăn giữa hành lang (và Kén Nhện chắn cửa) trong Map 4:
    /// - Chạy ở LateUpdate (ExecutionOrder 200) sau PlayerController & EnemyAI.
    /// - Đẩy cả Player và Spider_Boss ra ngoài mặt tường tức thì nếu chạm vào 2 cánh tường ngăn giữa hành lang,
    ///   chỉ cho phép đi qua đúng lỗ thủng ở giữa!
    /// - Không cần chỉnh sửa PlayerController.cs hay EnemyAI.cs (0% conflict với nhóm).
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class Room4WallBlocker : MonoBehaviour
    {
        [Header("Danh Sách Tường Chặn Cứng (BoxCollider)")]
        public List<BoxCollider> blockingWalls = new List<BoxCollider>();

        [Header("Bán Kính Va Chạm")]
        public float playerRadius = 0.032f;
        public float spiderRadius = 0.085f;

        private Transform playerTransform;
        private SpiderBossAI spiderBoss;

        private void Start()
        {
            // 1. Tối ưu BoxCollider của các bức tường giữa hành lang:
            //    - Thu gọn nhẹ phần dư để ôm sát thân tường, không lấn sang 2 cục đá nhỏ hay lỗ cửa đi qua.
            //    - Chuyển sang isTrigger = true để chỉ dùng PushOutOfWalls mượt mà, tránh xung đột với CharacterController gây dịch chuyển (teleport) sang góc khác.
            if (blockingWalls != null)
            {
                for (int i = 0; i < blockingWalls.Count; i++)
                {
                    BoxCollider wallBox = blockingWalls[i];
                    if (wallBox == null) continue;
                    wallBox.isTrigger = true;

                    Vector3 sz = wallBox.size;
                    if (sz.x > 0.06f) sz.x *= 0.88f;
                    if (sz.z > 0.06f) sz.z *= 0.90f;
                    wallBox.size = sz;
                }
            }

            // 2. Loại bỏ collider gây kẹt/bật teleport ở các cục đá nhỏ / chốt thấp trên sàn Map 4
            Collider[] allCols = FindObjectsByType<Collider>(FindObjectsSortMode.None);
            for (int i = 0; i < allCols.Length; i++)
            {
                Collider c = allCols[i];
                if (c == null || c.isTrigger) continue;
                if (c is CharacterController) continue;
                if (c.GetComponentInParent<PlayerController>() != null) continue;
                if (c.GetComponentInParent<EnemyAI>() != null) continue;
                if (blockingWalls != null && c is BoxCollider bc && blockingWalls.Contains(bc)) continue;

                Bounds b = c.bounds;
                bool isSmallFloorBump = b.size.y > 0.005f && b.size.y < 0.14f &&
                                        b.size.x < 0.45f && b.size.z < 0.45f &&
                                        b.max.y < 0.22f;
                if (isSmallFloorBump)
                {
                    c.enabled = false;
                }
            }
        }

        private void LateUpdate()
        {
            if (blockingWalls == null || blockingWalls.Count == 0) return;

            if (playerTransform == null)
            {
                if (PlayerController.Instance != null)
                {
                    playerTransform = PlayerController.Instance.transform;
                }
                else
                {
                    GameObject p = GameObject.FindGameObjectWithTag("Player");
                    if (p != null) playerTransform = p.transform;
                }
            }

            if (spiderBoss == null)
            {
                spiderBoss = FindFirstObjectByType<SpiderBossAI>();
            }

            if (playerTransform != null)
            {
                PushOutOfWalls(playerTransform, playerRadius);
            }

            if (spiderBoss != null && spiderBoss.currentHealth > 0f && spiderBoss.CurrentState != EnemyAI.EnemyState.Dead)
            {
                PushOutOfWalls(spiderBoss.transform, spiderRadius);
            }
        }

        private void PushOutOfWalls(Transform actor, float radius)
        {
            Vector3 p = actor.position;
            float checkY = p.y + 0.06f;
            bool pushed = false;

            for (int i = 0; i < blockingWalls.Count; i++)
            {
                BoxCollider box = blockingWalls[i];
                if (box == null || !box.enabled || !box.gameObject.activeInHierarchy) continue;

                Bounds b = box.bounds;
                if (checkY < b.min.y || checkY > b.max.y) continue;

                // Kiểm tra AABB mở rộng theo bán kính trên mặt phẳng XZ
                float minX = b.min.x - radius;
                float maxX = b.max.x + radius;
                float minZ = b.min.z - radius;
                float maxZ = b.max.z + radius;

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
                    pushed = true;
                }
            }

            if (!pushed) return;

            // Tạm tắt CharacterController khi đẩy nhẹ vị trí để PhysX không bật ngược/dịch chuyển nhân vật sang góc khác
            CharacterController cc = actor.GetComponent<CharacterController>();
            if (cc != null && cc.enabled)
            {
                cc.enabled = false;
                actor.position = p;
                cc.enabled = true;
            }
            else
            {
                actor.position = p;
            }
        }
    }
}
