using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using ProjectShrink.UI;

namespace ProjectShrink.Shop
{
    /// <summary>
    /// Gắn script này lên NPC bán hàng (Npc_male hoặc Npc_female) trong bất kỳ Scene nào.
    /// - Khi người chơi đi vào tầm tương tác: hiện thẻ gợi ý bấm [E] để Trò Chuyện / Mở Cửa Hàng.
    /// - Hỗ trợ hệ thống hội thoại Sci-Fi Dark-Glass (chữ chạy mượt + chọn nhánh trò chuyện + mở Shop).
    /// - Tự động điều khiển Animation NPC (Idle / Talk / Thank) và xoay nhẹ về phía người chơi.
    /// </summary>
    public class ShopNpcInteractable : MonoBehaviour
    {
        public static ShopNpcInteractable ActiveDialogueNpc { get; private set; }
        public static bool IsAnyDialogueOpen => ActiveDialogueNpc != null;

        [Header("1. Thông Tin NPC & Cửa Hàng")]
        public string npcDisplayName = "Thương Nhân Nano";
        public string npcRoleTitle = "Tiếp Tế & Trao Đổi Vật Phẩm";

        [Tooltip("Bật cho NPC Nam (Shop VIP dùng Đồng Vàng). Tắt cho NPC Nữ (Shop Bình Thường dùng Xu).")]
        public bool isVipMerchant = false;

        [Tooltip("Danh mục hàng bán riêng của NPC này (để trống sẽ tự dùng DefaultShopCatalog cho Nữ hoặc VipShopCatalog cho Nam)")]
        public ShopCatalog shopCatalog;

        [Header("2. Tương Tác")]
        public KeyCode interactKey = KeyCode.E;

        [Tooltip("Khoảng cách (m) tối đa để tương tác. Với scale nhân vật 0.038 ở Map 1-5, khoảng 0.45 - 0.85m là đẹp.")]
        public float interactDistance = 0.65f;

        [Tooltip("Tự động xoay NPC nhìn về phía người chơi khi đứng gần")]
        public bool facePlayerWhenNear = true;
        public float turnSpeed = 5f;

        [Header("3. Animation NPC (Tự Gắn Từ AnimatorController)")]
        public Animator npcAnimator;
        public string isTalkingBoolName = "IsTalking";
        public string talkTriggerName = "Talk";
        public string thankTriggerName = "Thank";

        [Header("4. Hội Thoại Với NPC")]
        [Tooltip("Bật để trò chuyện với NPC trước khi mở Cửa Hàng. Tắt để bấm [E] mở thẳng Cửa Hàng.")]
        public bool enableDialogueBeforeShop = true;

        [Min(10f)]
        public float typewriterCharsPerSecond = 52f;

        [TextArea(2, 4)]
        public string greetingLine = "Chào người sống sót! Rất mừng thấy cậu vẫn an toàn sau sự cố thu nhỏ. Cậu cần tiếp tế vật phẩm hay muốn hỏi thông tin gì không?";

        [TextArea(2, 4)]
        public string farewellLine = "Bảo trọng nhé! Lúc nào cần ống tiêm hồi máu, huyết thanh giải độc hay vũ khí thì cứ quay lại gặp tôi.";

        [TextArea(2, 4)]
        public string[] survivalTipLines = new string[]
        {
            "Mẹo sinh tồn: Giữ sẵn [Huyết Thanh Giải Độc] (phím V) và [Ống Tiêm Sinh Lực] (phím H). Độc tố tích tụ quá 100% sẽ khiến cậu gục ngay lập tức!",
            "Mẹo trang bị: [Balo 24 Ô] mở rộng gấp đôi sức chứa túi đồ, còn [Giáo Gai Độc] giúp đánh tầm xa an toàn hơn nhiều trước nhện và bọ khổng lồ.",
            "Mẹo kiếm Xu: Tiêu diệt quái vật dọc đường hoặc mang nguyên liệu dư trong túi tới gặp tôi bán ở tab [Bán Đồ] để đổi lấy Xu Nano.",
            "Mẹo khám phá: Trong đường hầm tối hoặc lối có mạng nhện, hãy trang bị [Đuốc Phát Sáng] và tận dụng [Thang Leo] để lên các vị trí cao."
        };

        [TextArea(2, 4)]
        [Tooltip("Lời gợi ý riêng cho Map hiện tại (để trống sẽ tự nhận diện theo tên Scene).")]
        public string customMapHintLine = "";

        private bool isPlayerInRange = false;
        private Transform cachedPlayer;
        private bool hasIsTalkingParam;
        private bool hasTalkParam;
        private bool hasThankParam;

        // Trạng thái hội thoại hiện tại
        private bool isDialogueOpen;
        private bool isShowingFarewell;
        private string currentDialogueFullText = "";
        private float typewriterProgress;
        private float farewellCloseTimer;
        private int nextTipIndex;

        private static GUIStyle s_npcNameStyle;
        private static GUIStyle s_npcRoleStyle;
        private static GUIStyle s_dialogueBodyStyle;
        private static GUIStyle s_choiceBtnStyle;
        private static GUIStyle s_hintFooterStyle;

        public bool IsPlayerInRange => isPlayerInRange;
        public bool IsDialogueOpen => isDialogueOpen;
        public bool IsVipShopNpc => isVipMerchant || (shopCatalog != null && shopCatalog.IsGoldShop);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            ActiveDialogueNpc = null;
        }

        public bool IsPlayerWithinDistance(float extraBuffer = 0f)
        {
            Transform player = ResolvePlayerTransform();
            if (player == null) return false;

            Vector3 delta = player.position - transform.position;
            float threshold = Mathf.Max(0.15f, interactDistance) + Mathf.Max(0f, extraBuffer);
            float verticalLimit = Mathf.Max(0.8f, threshold * 2f);
            if (Mathf.Abs(delta.y) > verticalLimit) return false;

            delta.y = 0f;
            return delta.sqrMagnitude <= (threshold * threshold);
        }

        private Transform ResolvePlayerTransform()
        {
            if (PlayerController.Instance != null)
            {
                cachedPlayer = PlayerController.Instance.transform;
            }
            else if (cachedPlayer == null)
            {
                PlayerController pc = FindAnyObjectByType<PlayerController>();
                if (pc != null) cachedPlayer = pc.transform;
            }
            return cachedPlayer;
        }

        private void Awake()
        {
            // Sửa tự động nếu npcAnimator bị kéo nhầm sang file asset (.fbx) ngoài Scene
            if (npcAnimator == null || !npcAnimator.gameObject.scene.IsValid() || !npcAnimator.transform.IsChildOf(transform))
            {
                npcAnimator = GetComponentInChildren<Animator>();
            }

            if (npcAnimator != null)
            {
                npcAnimator.applyRootMotion = false;
                npcAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                npcAnimator.updateMode = AnimatorUpdateMode.UnscaledTime;
                TryAssignDefaultAnimatorController();
            }

            TryApplyDefaultColoredMaterial();
            CacheAnimatorParameters();
        }

        private bool IsFemaleNpcModel()
        {
            return name.IndexOf("female", StringComparison.OrdinalIgnoreCase) >= 0
                || npcDisplayName.IndexOf("nữ", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void TryApplyDefaultColoredMaterial()
        {
            string matPath = IsFemaleNpcModel() ? "Npc/Mat_ShopNPC_Female" : "Npc/Mat_ShopNPC_Male";
            Material coloredMat = Resources.Load<Material>(matPath);
            if (coloredMat == null) return;

            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;
                Material cur = r.sharedMaterial;
                bool missingTexture = cur == null
                    || (cur.HasProperty("_BaseMap") && cur.GetTexture("_BaseMap") == null)
                    || (!cur.HasProperty("_BaseMap") && cur.HasProperty("_MainTex") && cur.GetTexture("_MainTex") == null);
                if (missingTexture)
                {
                    Material[] mats = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
                    for (int m = 0; m < mats.Length; m++) mats[m] = coloredMat;
                    r.sharedMaterials = mats;
                }
            }
        }

        private void OnDisable()
        {
            if (isDialogueOpen)
            {
                CloseDialogue(playSound: false, unlockInput: true);
            }
        }

        private void OnDestroy()
        {
            if (ActiveDialogueNpc == this)
            {
                ActiveDialogueNpc = null;
            }
        }

        private void TryAssignDefaultAnimatorController()
        {
            if (npcAnimator == null || npcAnimator.runtimeAnimatorController != null) return;

            string resPath = IsFemaleNpcModel() ? "Npc/ShopNPC_Female" : "Npc/ShopNPC_Male";
            RuntimeAnimatorController loaded = Resources.Load<RuntimeAnimatorController>(resPath);
            if (loaded != null)
            {
                npcAnimator.runtimeAnimatorController = loaded;
            }
        }

        private void CacheAnimatorParameters()
        {
            hasIsTalkingParam = false;
            hasTalkParam = false;
            hasThankParam = false;
            if (npcAnimator == null || npcAnimator.runtimeAnimatorController == null) return;

            AnimatorControllerParameter[] parameters = npcAnimator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].type == AnimatorControllerParameterType.Bool && parameters[i].name == isTalkingBoolName)
                {
                    hasIsTalkingParam = true;
                }
                else if (parameters[i].type == AnimatorControllerParameterType.Trigger)
                {
                    if (parameters[i].name == talkTriggerName) hasTalkParam = true;
                    if (parameters[i].name == thankTriggerName) hasThankParam = true;
                }
            }
        }

        private bool CanInteractNow()
        {
            if (PlayerHealth.IsPoisonGameOver) return false;
            if (EndingManager.Instance != null && EndingManager.Instance.IsEndingActive) return false;
            if (Map1QuestManager.ActiveTutorialStepLock >= 0) return false;
            if (PlayerController.IsInputLockedByUI) return false;
            if (InventoryManager.Instance != null && InventoryManager.Instance.isInventoryOpen) return false;
            if (ShopManager.Instance != null && ShopManager.Instance.IsShopOpen) return false;
            if (WalletHistoryAndExchangeUI.IsWalletOpen) return false;
            if (IsAnyDialogueOpen) return false;
            return true;
        }

        private void Update()
        {
            Transform player = ResolvePlayerTransform();
            if (player == null)
            {
                isPlayerInRange = false;
                if (isDialogueOpen) CloseDialogue(playSound: false, unlockInput: true);
                return;
            }

            isPlayerInRange = IsPlayerWithinDistance(0f);

            bool isEngagedWithThisNpc = isDialogueOpen
                || (ShopManager.Instance != null && ShopManager.Instance.IsShopOpen && ShopManager.Instance.ActiveNpc == this);

            Vector3 delta = player.position - transform.position;
            delta.y = 0f;
            if ((isPlayerInRange || isEngagedWithThisNpc) && facePlayerWhenNear && delta.sqrMagnitude > 0.0001f)
            {
                Quaternion targetRot = Quaternion.LookRotation(delta.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.unscaledDeltaTime * turnSpeed);
            }

            if (isDialogueOpen)
            {
                UpdateActiveDialogue();
                return;
            }

            if (isPlayerInRange && CanInteractNow() && InputCompat.GetKeyDown(interactKey))
            {
                BeginInteraction();
            }
        }

        private void BeginInteraction()
        {
            if (enableDialogueBeforeShop)
            {
                OpenDialogue();
            }
            else if (ShopManager.Instance != null)
            {
                ShopManager.Instance.OpenShop(shopCatalog, this);
            }
        }

        public void OpenDialogue()
        {
            if (!CanInteractNow()) return;
            if (!IsPlayerWithinDistance(0f)) return;

            isDialogueOpen = true;
            isShowingFarewell = false;
            farewellCloseTimer = 0f;
            ActiveDialogueNpc = this;

            PlayerController.IsInputLockedByUI = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            string defaultGreeting = IsVipShopNpc
                ? "Chào khách VIP! Tôi chuyên cung cấp trang bị cao cấp giao dịch bằng Đồng Vàng. Cậu muốn ghé Shop VIP hay nạp thêm Đồng Vàng không?"
                : "Chào người sống sót! Cậu muốn mua bán gì không?";
            SetDialogueLine(string.IsNullOrWhiteSpace(greetingLine) ? defaultGreeting : greetingLine);

            SetTalking(true);
            PlayTalkAnimation();
            GameAudioManager.PlayUiOpen();
        }

        public void CloseDialogue(bool playSound = true, bool unlockInput = true)
        {
            if (!isDialogueOpen) return;

            isDialogueOpen = false;
            isShowingFarewell = false;
            farewellCloseTimer = 0f;

            if (ActiveDialogueNpc == this)
            {
                ActiveDialogueNpc = null;
            }

            bool shopOpenWithMe = ShopManager.Instance != null && ShopManager.Instance.IsShopOpen && ShopManager.Instance.ActiveNpc == this;
            if (!shopOpenWithMe)
            {
                SetTalking(false);
            }

            if (unlockInput)
            {
                bool endingActive = EndingManager.Instance != null && EndingManager.Instance.IsEndingActive;
                bool shopStillOpen = ShopManager.Instance != null && ShopManager.Instance.IsShopOpen;
                bool invStillOpen = InventoryManager.Instance != null && InventoryManager.Instance.isInventoryOpen;
                if (!endingActive && !PlayerHealth.IsPoisonGameOver && !shopStillOpen && !invStillOpen)
                {
                    PlayerController.IsInputLockedByUI = false;
                }
            }

            if (playSound)
            {
                GameAudioManager.PlayUiClose();
            }
        }

        private void UpdateActiveDialogue()
        {
            bool abortState = PlayerHealth.IsPoisonGameOver
                || (EndingManager.Instance != null && EndingManager.Instance.IsEndingActive)
                || !IsPlayerWithinDistance(0.35f);

            if (abortState)
            {
                CloseDialogue(playSound: false, unlockInput: true);
                return;
            }

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (!string.IsNullOrEmpty(currentDialogueFullText) && typewriterProgress < currentDialogueFullText.Length)
            {
                typewriterProgress = Mathf.Min(currentDialogueFullText.Length, typewriterProgress + typewriterCharsPerSecond * dt);
            }

            if (InputCompat.GetKeyDown(KeyCode.Escape))
            {
                CloseDialogue(playSound: true, unlockInput: true);
                return;
            }

            if (isShowingFarewell)
            {
                farewellCloseTimer -= dt;
                if (farewellCloseTimer <= 0f || InputCompat.GetKeyDown(KeyCode.Space) || InputCompat.GetKeyDown(interactKey))
                {
                    CloseDialogue(playSound: true, unlockInput: true);
                }
                return;
            }

            if (InputCompat.GetKeyDown(KeyCode.Space) && typewriterProgress < currentDialogueFullText.Length)
            {
                typewriterProgress = currentDialogueFullText.Length;
                return;
            }

            if (InputCompat.GetKeyDown(KeyCode.Alpha1))
            {
                SelectOpenShopChoice();
            }
            else if (InputCompat.GetKeyDown(KeyCode.Alpha2))
            {
                SelectSurvivalTipChoice();
            }
            else if (InputCompat.GetKeyDown(KeyCode.Alpha3))
            {
                SelectAreaHintChoice();
            }
            else if (InputCompat.GetKeyDown(KeyCode.Alpha4))
            {
                SelectFarewellChoice();
            }
        }

        private void SetDialogueLine(string text)
        {
            currentDialogueFullText = text ?? "";
            typewriterProgress = 0f;
        }

        private void SelectOpenShopChoice()
        {
            GameAudioManager.PlayClick();

            if (ShopManager.Instance != null)
            {
                ShopManager.Instance.OpenShop(shopCatalog, this);
                if (!ShopManager.Instance.IsShopOpen && isDialogueOpen)
                {
                    CloseDialogue(playSound: false, unlockInput: true);
                }
            }
            else
            {
                CloseDialogue(playSound: false, unlockInput: true);
            }
        }

        private void SelectSurvivalTipChoice()
        {
            GameAudioManager.PlayClick();
            if (survivalTipLines != null && survivalTipLines.Length > 0)
            {
                string tip = survivalTipLines[nextTipIndex % survivalTipLines.Length];
                nextTipIndex = (nextTipIndex + 1) % survivalTipLines.Length;
                SetDialogueLine(tip);
            }
            else
            {
                SetDialogueLine("Hãy luôn dự trữ thuốc hồi máu và để ý thanh độc tố trước khi tiến sâu hơn!");
            }

            PlayTalkAnimation();
        }

        private void SelectAreaHintChoice()
        {
            GameAudioManager.PlayClick();
            SetDialogueLine(ResolveMapHintLine());
            PlayTalkAnimation();
        }

        private void SelectFarewellChoice()
        {
            GameAudioManager.PlayClick();
            if (string.IsNullOrWhiteSpace(farewellLine))
            {
                CloseDialogue(playSound: true, unlockInput: true);
                return;
            }

            isShowingFarewell = true;
            farewellCloseTimer = 1.65f;
            SetDialogueLine(farewellLine);
            PlayThankAnimation();
        }

        private string ResolveMapHintLine()
        {
            if (!string.IsNullOrWhiteSpace(customMapHintLine))
            {
                return customMapHintLine;
            }

            string scene = SceneManager.GetActiveScene().name;
            if (scene.Equals("SampleScene", StringComparison.OrdinalIgnoreCase))
            {
                return "Khu vực Phòng Thí Nghiệm (Map 1): Hãy thu thập manh mối, chế tạo trang bị cơ bản và giải mật mã cửa thoát để sang khu tiếp theo.";
            }
            if (scene.IndexOf("room2", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Khu vực Phòng 2: Đường đi nhiều chướng ngại và kẻ thù ẩn nấp. Nhớ kiểm tra kỹ các góc tối và chuẩn bị ống tiêm hồi phục.";
            }
            if (scene.IndexOf("rom3", StringComparison.OrdinalIgnoreCase) >= 0 || scene.IndexOf("room3", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Khu vực Phòng 3: Coi chừng bẫy laser và cơ chế khóa điện. Quan sát nhịp bẫy trước khi di chuyển qua hành lang.";
            }
            if (scene.IndexOf("room4", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Khu vực Phòng 4 (Nhện Khổng Lồ): Mạng nhện chắn lối có thể xử lý bằng Đuốc. Đừng quên mang theo Huyết Thanh Giải Độc trước khi đụng độ Boss Nhện!";
            }
            if (scene.IndexOf("map5", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Khu vực An Ninh (Map 5): Camera, máy quét và drone tuần tra liên tục. Hãy canh góc khuất và giải bảng mạch để tắt hệ thống bảo vệ.";
            }
            if (scene.IndexOf("map6", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Khu vực Phòng 6: Đường tiến tới lõi trung tâm đầy cạm bẫy. Hãy nâng cấp vũ khí và dự trữ đủ máu trước khi tiến vào phòng cuối.";
            }
            if (scene.IndexOf("room7", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Khu vực Phòng 7 (Trận Chiến Cuối): Đây là chặng cuối cùng! Trang bị vũ khí mạnh nhất, đủ Ống Tiêm Sinh Lực và Huyết Thanh Giải Độc trước khi khai chiến.";
            }

            return "Hãy quan sát kỹ bảng nhiệm vụ ở góc phải màn hình, tận dụng bàn chế tạo [C] và ghé Cửa Hàng khi cần bổ sung trang bị nhé!";
        }

        public void SetTalking(bool talking)
        {
            if (npcAnimator != null && hasIsTalkingParam)
            {
                npcAnimator.SetBool(isTalkingBoolName, talking);
            }
        }

        public void PlayTalkAnimation()
        {
            if (npcAnimator == null) return;
            if (hasIsTalkingParam) npcAnimator.SetBool(isTalkingBoolName, true);
            if (hasTalkParam) npcAnimator.SetTrigger(talkTriggerName);
        }

        public void PlayThankAnimation()
        {
            if (npcAnimator != null && hasThankParam)
            {
                npcAnimator.SetTrigger(thankTriggerName);
            }
        }

        private static void EnsureDialogueStyles()
        {
            if (s_npcNameStyle != null) return;

            s_npcNameStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            s_npcNameStyle.normal.textColor = GameHudTheme.AccentAmber;

            s_npcRoleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 9,
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleLeft
            };
            s_npcRoleStyle.normal.textColor = GameHudTheme.AccentCyan;

            s_dialogueBodyStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Normal,
                wordWrap = true,
                alignment = TextAnchor.UpperLeft
            };
            s_dialogueBodyStyle.normal.textColor = GameHudTheme.TextPrimary;

            s_choiceBtnStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 10,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            s_choiceBtnStyle.normal.textColor = Color.white;
            s_choiceBtnStyle.hover.textColor = GameHudTheme.TextActive;

            s_hintFooterStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 8,
                alignment = TextAnchor.MiddleRight
            };
            s_hintFooterStyle.normal.textColor = GameHudTheme.TextMuted;
        }

        private void OnGUI()
        {
            if (isDialogueOpen)
            {
                DrawDialogueGui();
                return;
            }

            if (!isPlayerInRange) return;
            if (!CanInteractNow()) return;

            Matrix4x4 prevMatrix = GameHudTheme.BeginScaledGui(out float vW, out float vH);

            float cardW = 244f;
            float cardH = 48f;
            float cardX = (vW - cardW) * 0.5f;
            float cardY = vH - cardH - 36f;

            GameHudTheme.DrawCard(new Rect(cardX, cardY, cardW, cardH), GameHudTheme.AccentAmber, 0.94f);
            string titleIcon = IsVipShopNpc ? "👑" : (enableDialogueBeforeShop ? "💬" : "🛒");
            string vipSuffix = IsVipShopNpc ? " (VIP)" : "";
            string promptTitle = $"{titleIcon} {npcDisplayName.ToUpper()}{vipSuffix}";
            string promptBtn = enableDialogueBeforeShop
                ? $"⚡ [Phím {interactKey}] hoặc Click để Trò Chuyện"
                : (IsVipShopNpc ? $"⚡ [Phím {interactKey}] hoặc Click để Mở Shop VIP" : $"⚡ [Phím {interactKey}] hoặc Click để Mở Shop");

            GUI.Label(new Rect(cardX + 10f, cardY + 5f, cardW - 18f, 18f), promptTitle, GameHudTheme.HeaderStyle);

            if (GUI.Button(new Rect(cardX + 12f, cardY + 24f, cardW - 24f, 19f), promptBtn, GameHudTheme.PillBtnStyle))
            {
                GUI.FocusControl(null);
                BeginInteraction();
            }

            GameHudTheme.EndScaledGui(prevMatrix);
        }

        private void DrawDialogueGui()
        {
            EnsureDialogueStyles();
            Matrix4x4 prevMatrix = GameHudTheme.BeginScaledGui(out float vW, out float vH);

            float boxW = Mathf.Min(590f, vW - 36f);
            float boxH = 154f;
            float boxX = (vW - boxW) * 0.5f;
            float boxY = vH - boxH - 22f;

            GameHudTheme.DrawCard(new Rect(boxX, boxY, boxW, boxH), GameHudTheme.AccentCyan, 0.95f);

            // Thanh tiêu đề NPC
            GUI.color = new Color(0.08f, 0.13f, 0.20f, 0.96f);
            GUI.DrawTexture(new Rect(boxX + 3f, boxY + 2f, boxW - 5f, 30f), Texture2D.whiteTexture);
            GUI.color = Color.white;

            GUI.Label(new Rect(boxX + 14f, boxY + 4f, boxW * 0.52f, 18f), $"💬 {npcDisplayName.ToUpper()}", s_npcNameStyle);
            if (!string.IsNullOrWhiteSpace(npcRoleTitle))
            {
                GUI.Label(new Rect(boxX + 14f, boxY + 19f, boxW * 0.65f, 14f), npcRoleTitle, s_npcRoleStyle);
            }

            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.76f, 0.54f, 0.12f, 1f);
            if (GUI.Button(new Rect(boxX + boxW - 196f, boxY + 6f, 126f, 20f), "💼 Đổi Vàng & Lịch Sử", GameHudTheme.PillBtnStyle))
            {
                GUI.FocusControl(null);
                GameAudioManager.PlayClick();
                WalletHistoryAndExchangeUI.OpenWallet(WalletUiTab.Exchange);
                GUI.backgroundColor = prevBg;
                GameHudTheme.EndScaledGui(prevMatrix);
                return;
            }

            GUI.backgroundColor = GameHudTheme.AccentCrimson;
            if (GUI.Button(new Rect(boxX + boxW - 64f, boxY + 6f, 54f, 20f), "✕ Đóng", GameHudTheme.PillBtnStyle))
            {
                GUI.FocusControl(null);
                CloseDialogue(playSound: true, unlockInput: true);
                GUI.backgroundColor = prevBg;
                GameHudTheme.EndScaledGui(prevMatrix);
                return;
            }
            GUI.backgroundColor = prevBg;

            // Nội dung hội thoại (hiệu ứng chữ chạy + click để hiện nhanh)
            int visibleChars = Mathf.Clamp(Mathf.FloorToInt(typewriterProgress), 0, currentDialogueFullText.Length);
            string shownText = currentDialogueFullText.Substring(0, visibleChars);
            Rect bodyRect = new Rect(boxX + 14f, boxY + 40f, boxW - 28f, 64f);
            if (GUI.Button(bodyRect, GUIContent.none, GUIStyle.none))
            {
                if (typewriterProgress < currentDialogueFullText.Length)
                {
                    typewriterProgress = currentDialogueFullText.Length;
                }
                else if (isShowingFarewell)
                {
                    CloseDialogue(playSound: true, unlockInput: true);
                    GameHudTheme.EndScaledGui(prevMatrix);
                    return;
                }
            }
            GUI.Label(bodyRect, shownText, s_dialogueBodyStyle);

            // Đường kẻ phân cách
            GUI.color = new Color(0.24f, 0.86f, 0.98f, 0.28f);
            GUI.DrawTexture(new Rect(boxX + 12f, boxY + 108f, boxW - 24f, 1f), Texture2D.whiteTexture);
            GUI.color = Color.white;

            // Hàng nút lựa chọn
            if (!isShowingFarewell)
            {
                float btnY = boxY + 116f;
                float btnH = 28f;
                float gap = 8f;
                float usableW = boxW - 24f - gap * 3f;
                float wShop = usableW * 0.30f;
                float wTip = usableW * 0.25f;
                float wMap = usableW * 0.25f;
                float wBye = usableW * 0.20f;
                float curX = boxX + 12f;

                GUI.backgroundColor = IsVipShopNpc ? GameHudTheme.AccentAmber : GameHudTheme.AccentEmerald;
                string shopBtnLabel = IsVipShopNpc ? "[1] 👑 Mở Shop VIP" : "[1] 🛒 Mở Cửa Hàng";
                if (GUI.Button(new Rect(curX, btnY, wShop, btnH), shopBtnLabel, s_choiceBtnStyle))
                {
                    GUI.FocusControl(null);
                    SelectOpenShopChoice();
                    GUI.backgroundColor = prevBg;
                    GameHudTheme.EndScaledGui(prevMatrix);
                    return;
                }
                curX += wShop + gap;

                GUI.backgroundColor = new Color(0.16f, 0.56f, 0.78f, 1f);
                if (GUI.Button(new Rect(curX, btnY, wTip, btnH), "[2] 💬 Mẹo Sinh Tồn", s_choiceBtnStyle))
                {
                    GUI.FocusControl(null);
                    SelectSurvivalTipChoice();
                }
                curX += wTip + gap;

                GUI.backgroundColor = new Color(0.22f, 0.44f, 0.76f, 1f);
                if (GUI.Button(new Rect(curX, btnY, wMap, btnH), "[3] 🧭 Hỏi Khu Vực", s_choiceBtnStyle))
                {
                    GUI.FocusControl(null);
                    SelectAreaHintChoice();
                }
                curX += wMap + gap;

                GUI.backgroundColor = new Color(0.32f, 0.36f, 0.44f, 1f);
                if (GUI.Button(new Rect(curX, btnY, wBye, btnH), "[4] 👋 Tạm Biệt", s_choiceBtnStyle))
                {
                    GUI.FocusControl(null);
                    SelectFarewellChoice();
                }
                GUI.backgroundColor = prevBg;
            }
            else
            {
                GUI.Label(new Rect(boxX + 14f, boxY + 118f, boxW - 28f, 22f), "Nhấn [Space] / [ESC] hoặc đợi giây lát để kết thúc...", s_hintFooterStyle);
            }

            GameHudTheme.EndScaledGui(prevMatrix);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.82f, 0.28f, 0.55f);
            Gizmos.DrawWireSphere(transform.position, interactDistance);
        }
    }
}
