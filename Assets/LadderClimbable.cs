using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Thang Leo Đặt Trong Thế Giới (Placeable Climbable Ladder):
/// - Hỗ trợ cơ chế "Vị Trí Chỉ Định Đặt Thang" (Designated Placement Spot):
///   + Ban đầu thang ở trạng thái ẩn (chưa dựng), dưới đất hiển thị Vòng Sáng Định Vị.
///   + Sau khi người chơi chế tạo Thang Leo trong [Phím C], hệ thống hiển thị chỉ dẫn 3D nổi
///     dẫn người chơi tới Vị Trí Chỉ Định Đặt Thang.
///   + Khi người chơi lại gần và bấm [Phím E] (hoặc Click nút trên màn hình / dùng Thang trong Túi Đồ),
///     chiếc thang tại vị trí đó sẽ được dựng lên và kích hoạt cơ chế leo trèo như hiện tại.
/// </summary>
public class LadderClimbable : MonoBehaviour
{
    public static readonly List<LadderClimbable> AllLadders = new List<LadderClimbable>();

    [Header("1. Thông Số Thang Leo")]
    public float ladderHeight = 0.36f;
    public float climbRadius = 0.20f;
    public float bottomY = 0.0f;
    public float topY = 0.25f;
    public bool hasPlatformLanding = false;
    public Vector3 platformLandingPos = Vector3.zero;
    public string ladderLabel = "🪜 THANG LEO LÊN KỆ";

    [Header("2. Cơ Chế Đặt Thang Tại Vị Trí Chỉ Định")]
    public bool requiresPlacement = false;
    public bool isPlacedAndErected = true;
    public int placementGroupId = 0;
    public bool isPrimaryPlacementSpot = true;
    public string placementSpotTitle = "Bàn Máy / Kệ Cao";
    public float placementInteractRadius = 0.26f;
    public readonly List<GameObject> linkedVisualsToActivate = new List<GameObject>();
    public GameObject placementBeaconVisual;

    private static GUIStyle s_ladderTagStyle;
    private static GUIStyle s_ladderBtnStyle;
    private static GUIStyle s_beaconTagStyle;
    private static Camera s_cachedCam;

    void OnEnable()
    {
        if (!AllLadders.Contains(this))
            AllLadders.Add(this);
    }

    void OnDisable()
    {
        AllLadders.Remove(this);
    }

    void Start()
    {
        bottomY = transform.position.y;
        if (topY <= bottomY + 0.05f)
        {
            topY = bottomY + ladderHeight;
        }
    }

    public static bool HasPlayerCraftedOrOwnedLadder()
    {
        if (Map3QuestManager.Instance != null && Map3QuestManager.Instance.hasCraftedLadderInMap3)
            return true;
        if (InventoryManager.Instance != null && InventoryManager.Instance.HasItem("ladder", 1))
            return true;
        return false;
    }

    /// <summary>
    /// Tìm thang leo ĐÃ DỰNG gần nhất với vị trí của nhân vật (tôn trọng climbRadius riêng của từng thang)
    /// </summary>
    public static LadderClimbable GetNearbyLadder(Vector3 playerPos, float defaultMaxDist)
    {
        LadderClimbable best = null;
        float bestDistSq = float.MaxValue;

        for (int i = 0; i < AllLadders.Count; i++)
        {
            LadderClimbable ladder = AllLadders[i];
            if (ladder == null) continue;
            if (ladder.requiresPlacement && !ladder.isPlacedAndErected) continue;

            float allowedRad = Mathf.Max(defaultMaxDist, ladder.climbRadius);
            Vector3 ladderPos = ladder.transform.position;
            float dx = ladderPos.x - playerPos.x;
            float dz = ladderPos.z - playerPos.z;
            float horizontalDistSq = dx * dx + dz * dz;

            if (horizontalDistSq <= allowedRad * allowedRad && horizontalDistSq < bestDistSq)
            {
                if (playerPos.y >= ladder.bottomY - 0.06f && playerPos.y <= ladder.topY + 0.14f)
                {
                    bestDistSq = horizontalDistSq;
                    best = ladder;
                }
            }
        }

        return best;
    }

    /// <summary>
    /// Tìm Vị Trí Chỉ Định Đặt Thang (chưa dựng) gần người chơi nhất
    /// </summary>
    public static LadderClimbable GetNearbyUnplacedSpot(Vector3 playerPos, float maxDist)
    {
        LadderClimbable best = null;
        float bestDistSq = float.MaxValue;

        for (int i = 0; i < AllLadders.Count; i++)
        {
            LadderClimbable spot = AllLadders[i];
            if (spot == null || !spot.requiresPlacement || spot.isPlacedAndErected) continue;
            if (!spot.isPrimaryPlacementSpot) continue;

            float allowedRad = Mathf.Max(maxDist, spot.placementInteractRadius);
            Vector3 spotPos = spot.transform.position;
            float dx = spotPos.x - playerPos.x;
            float dz = spotPos.z - playerPos.z;
            float distSq = dx * dx + dz * dz;

            if (distSq <= allowedRad * allowedRad && distSq < bestDistSq)
            {
                bestDistSq = distSq;
                best = spot;
            }
        }

        return best;
    }

    /// <summary>
    /// Dựng thang tại vị trí chỉ định này (và kích hoạt toàn bộ vùng leo + model 3D cùng nhóm kệ)
    /// </summary>
    public void ErectThisSpot()
    {
        if (!requiresPlacement || isPlacedAndErected) return;

        int group = placementGroupId;
        for (int i = 0; i < AllLadders.Count; i++)
        {
            LadderClimbable l = AllLadders[i];
            if (l == null) continue;
            if ((group != 0 && l.placementGroupId == group) || l == this)
            {
                l.isPlacedAndErected = true;
                if (l.placementBeaconVisual != null)
                {
                    l.placementBeaconVisual.SetActive(false);
                }
                for (int v = 0; v < l.linkedVisualsToActivate.Count; v++)
                {
                    if (l.linkedVisualsToActivate[v] != null)
                    {
                        l.linkedVisualsToActivate[v].SetActive(true);
                    }
                }
            }
        }

        // Trừ 1 Thang Leo trong túi đồ nếu có
        if (InventoryManager.Instance != null && InventoryManager.Instance.HasItem("ladder", 1))
        {
            InventoryManager.Instance.ConsumeItem("ladder", 1);
        }

        if (Map3QuestManager.Instance != null)
        {
            Map3QuestManager.Instance.NotifyLadderPlacedAtSpot(placementSpotTitle);
        }

        GameAudioManager.PlayPlaceLadder();
        ItemPickup.ShowToast($"🪜 ĐÃ DỰNG THANG TẠI [{placementSpotTitle.ToUpper()}]! Lại gần thang và bấm [Phím Q] để leo lên!");
    }

    void Update()
    {
        if (!requiresPlacement || isPlacedAndErected || !isPrimaryPlacementSpot) return;

        // Hiệu ứng xoay vòng sáng định vị dưới sàn
        if (placementBeaconVisual != null && placementBeaconVisual.activeSelf)
        {
            placementBeaconVisual.transform.Rotate(0f, 75f * Time.deltaTime, 0f, Space.World);
        }

        if (PlayerController.Instance == null) return;
        if (InventoryManager.Instance != null && InventoryManager.Instance.isInventoryOpen) return;
        if (CodeLockUI.Instance != null && CodeLockUI.Instance.isKeypadOpen) return;
        if (NoteClueItem.IsPopupOpen) return;

        LadderClimbable nearestSpot = GetNearbyUnplacedSpot(PlayerController.Instance.transform.position, placementInteractRadius);
        if (nearestSpot == this && InputCompat.GetKeyDown(KeyCode.E))
        {
            if (HasPlayerCraftedOrOwnedLadder())
            {
                ErectThisSpot();
            }
            else if (InventoryManager.Instance != null)
            {
                InventoryManager.Instance.OpenCraftingTab();
                ItemPickup.ShowToast("🛠️ Hãy xếp Gậy + Dây Thừng để chế tạo [Thang Leo] trước khi đặt tại Vị Trí Chỉ Định!");
            }
        }
    }

    public Vector3 GetTopLandingPosition()
    {
        if (hasPlatformLanding)
        {
            return new Vector3(platformLandingPos.x, topY, platformLandingPos.z);
        }
        return new Vector3(transform.position.x, topY, transform.position.z);
    }

    /// <summary>
    /// Hướng mặt nhân vật quay thẳng vào bậc thang / cạnh kệ khi đang leo
    /// </summary>
    public Vector3 GetClimbFacingDirection()
    {
        if (hasPlatformLanding)
        {
            Vector3 d = new Vector3(platformLandingPos.x - transform.position.x, 0f, platformLandingPos.z - transform.position.z);
            if (d.sqrMagnitude > 0.0001f) return d.normalized;
        }
        return transform.forward;
    }

    /// <summary>
    /// Vị trí đứng bám ngay mặt ngoài bậc thang (cách tâm thang 2.2cm về phía người chơi để nhân vật không chìm vào trong thanh thang)
    /// </summary>
    public Vector3 GetClimbStandPosition()
    {
        Vector3 faceDir = GetClimbFacingDirection();
        return transform.position - faceDir * 0.022f;
    }

    private static void EnsureGuiStyles()
    {
        if (s_ladderTagStyle != null) return;
        s_ladderTagStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 12,
            normal = { textColor = new Color(0.45f, 0.96f, 1f, 1f) }
        };
        s_beaconTagStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 12,
            normal = { textColor = new Color(1f, 0.94f, 0.35f, 1f) }
        };
        s_ladderBtnStyle = new GUIStyle(GUI.skin.button)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 13,
            normal = { textColor = Color.white }
        };
    }

    void OnGUI()
    {
        if (PlayerController.Instance == null) return;
        if (InventoryManager.Instance != null && InventoryManager.Instance.isInventoryOpen) return;
        if (CodeLockUI.Instance != null && CodeLockUI.Instance.isKeypadOpen) return;
        if (NoteClueItem.IsPopupOpen) return;

        EnsureGuiStyles();

        float uiScale = Mathf.Max(1f, Screen.height / 540f);
        Matrix4x4 prev = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(uiScale, uiScale, 1f));
        float vW = Screen.width / uiScale;
        float vH = Screen.height / uiScale;
        PlayerController pc = PlayerController.Instance;

        // TRƯỜNG HỢP 1: Vị trí chỉ định đặt thang CHƯA ĐƯỢC DỰNG
        if (requiresPlacement && !isPlacedAndErected)
        {
            if (!isPrimaryPlacementSpot)
            {
                GUI.matrix = prev;
                return;
            }

            bool hasLadderReady = HasPlayerCraftedOrOwnedLadder();
            float dx = transform.position.x - pc.transform.position.x;
            float dz = transform.position.z - pc.transform.position.z;
            float dist = Mathf.Sqrt(dx * dx + dz * dz);

            // Chỉ hiện vòng sáng định vị & nhãn 3D khi nhân vật tiến lại gần vị trí đặt thang (dist <= 0.48m)
            if (placementBeaconVisual != null)
            {
                bool shouldShowBeacon = dist <= 0.65f;
                if (placementBeaconVisual.activeSelf != shouldShowBeacon)
                {
                    placementBeaconVisual.SetActive(shouldShowBeacon);
                }
            }

            if (dist <= 0.48f)
            {
                if (s_cachedCam == null) s_cachedCam = Camera.main;
                if (s_cachedCam != null)
                {
                    Vector3 worldTagPos = transform.position + Vector3.up * 0.14f;
                    Vector3 sp = s_cachedCam.WorldToScreenPoint(worldTagPos);
                    if (sp.z > 0f)
                    {
                        float tw = 260f;
                        float th = 34f;
                        float ty = Mathf.Clamp(((Screen.height - sp.y) / uiScale) - th * 0.5f, 46f, vH - 95f);
                        float maxRightX = (ty < 185f) ? (vW - tw - 310f) : (vW - tw - 10f);
                        if (maxRightX < 12f) maxRightX = 12f;
                        float tx = Mathf.Clamp((sp.x / uiScale) - tw * 0.5f, 12f, maxRightX);

                        GUI.color = hasLadderReady
                            ? new Color(0.18f, 0.96f, 0.52f, 0.95f)
                            : new Color(1.0f, 0.78f, 0.25f, 0.92f);
                        GUI.DrawTexture(new Rect(tx - 1.5f, ty - 1.5f, tw + 3f, th + 3f), Texture2D.whiteTexture);

                        GUI.color = new Color(0.04f, 0.09f, 0.14f, 0.94f);
                        GUI.DrawTexture(new Rect(tx, ty, tw, th), Texture2D.whiteTexture);
                        GUI.color = Color.white;

                        s_beaconTagStyle.wordWrap = true;
                        s_ladderTagStyle.wordWrap = true;
                        string tagText = hasLadderReady
                            ? $"📍 ĐẶT THANG: {placementSpotTitle} [E]"
                            : $"🔒 ĐẶT THANG: {placementSpotTitle} (Chế tạo [C])";
                        GUI.Label(new Rect(tx + 6f, ty + 2f, tw - 12f, th - 4f), tagText, hasLadderReady ? s_beaconTagStyle : s_ladderTagStyle);
                    }
                }
            }

            // Nếu đứng sát trong bán kính tương tác (<= 0.26m) của Vị Trí Chỉ Định Đặt Thang -> Hiện nút bấm tương tác
            LadderClimbable nearestSpot = GetNearbyUnplacedSpot(pc.transform.position, placementInteractRadius);
            if (nearestSpot == this)
            {
                float boxW = 500f;
                float boxH = 36f;
                float boxX = (vW - boxW) * 0.5f;
                float boxY = vH - 98f;

                Color prevBg = GUI.backgroundColor;
                if (hasLadderReady)
                {
                    GUI.backgroundColor = new Color(0.15f, 0.82f, 0.45f, 0.98f);
                    string placeText = $"🪜 [Bấm Phím E hoặc Click] Đặt & Dựng Thang: {placementSpotTitle}";
                    if (GUI.Button(new Rect(boxX, boxY, boxW, boxH), placeText, s_ladderBtnStyle))
                    {
                        ErectThisSpot();
                    }
                }
                else
                {
                    GUI.backgroundColor = new Color(0.85f, 0.55f, 0.14f, 0.96f);
                    string craftHintText = "🛠️ [Bấm Phím C hoặc Click] Chế Tạo Thang Leo Để Đặt Tại Đây";
                    if (GUI.Button(new Rect(boxX, boxY, boxW, boxH), craftHintText, s_ladderBtnStyle))
                    {
                        if (InventoryManager.Instance != null)
                        {
                            InventoryManager.Instance.OpenCraftingTab();
                        }
                    }
                }
                GUI.backgroundColor = prevBg;
            }

            GUI.matrix = prev;
            return;
        }

        // TRƯỜNG HỢP 2: Thang ĐÃ ĐƯỢC DỰNG -> Chỉ hiện nút leo thang khi đứng sát thang và không đang đứng đọc Mảnh Ghi Chú
        if (NoteClueItem.IsPlayerNearAnyClue)
        {
            GUI.matrix = prev;
            return;
        }

        LadderClimbable nearest = GetNearbyLadder(pc.transform.position, 0.18f);
        if (nearest != this)
        {
            GUI.matrix = prev;
            return;
        }

        bool isAtTop = pc.transform.position.y >= topY - 0.03f;

        float climbBoxW = 350f;
        float climbBoxH = 34f;
        float climbBoxX = (vW - climbBoxW) * 0.5f;
        float climbBoxY = vH - 96f;

        Color prevClimbBg = GUI.backgroundColor;
        GUI.backgroundColor = isAtTop
            ? new Color(0.22f, 0.58f, 0.85f, 0.95f)
            : new Color(0.16f, 0.78f, 0.46f, 0.95f);

        string btnText = isAtTop
            ? "🪜 [Bấm Phím Q hoặc Click] Leo Xuống Chân Thang"
            : "🪜 [Bấm Phím Q hoặc Click] Bắt Đầu Leo Lên Đỉnh Kệ";

        if (GUI.Button(new Rect(climbBoxX, climbBoxY, climbBoxW, climbBoxH), btnText, s_ladderBtnStyle))
        {
            if (isAtTop)
            {
                pc.TeleportToLadderBottom(this);
            }
            else
            {
                pc.TeleportToLadderTop(this);
            }
        }

        GUI.backgroundColor = prevClimbBg;
        GUI.matrix = prev;
    }
}
