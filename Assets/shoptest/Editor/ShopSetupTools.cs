using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif
using ProjectShrink.Shop;

/// <summary>
/// Công cụ hỗ trợ Unity 6 tạo nhanh Dữ Liệu Shop (ScriptableObject), NPC Bán Hàng
/// và giao diện UGUI Sci-Fi Nano-Lab Dark Glass hoàn chỉnh (9-Slice + Vector Icons + Animation Juice).
/// Menu: Tools > Project Shrink (Shop)
/// </summary>
public static class ShopSetupTools
{
    private const string ItemsFolder = "Assets/shoptest/Items";
    private const string VipItemsFolder = "Assets/shoptest/Items/VIP";
    private const string PrefabsFolder = "Assets/shoptest/Prefabs";
    private const string ResourcesShopFolder = "Assets/shoptest/Resources/Shop";
    private const string SpritesFolder = "Assets/shoptest/UI/Sprites";
    private const string DefaultCatalogPath = "Assets/shoptest/Resources/Shop/DefaultShopCatalog.asset";
    private const string VipCatalogPath = "Assets/shoptest/Resources/Shop/VipShopCatalog.asset";
    private const string SlotPrefabPath = "Assets/shoptest/Prefabs/ShopItemSlot.prefab";
    private const string CanvasPrefabPath = "Assets/shoptest/Resources/Shop/ShopCanvas.prefab";
    private const string NpcResourcesFolder = "Assets/Npc/Resources/Npc";
    private const string FemaleControllerPath = "Assets/Npc/Resources/Npc/ShopNPC_Female.controller";
    private const string MaleControllerPath = "Assets/Npc/Resources/Npc/ShopNPC_Male.controller";
    private const string FemaleMaterialPath = "Assets/Npc/Resources/Npc/Mat_ShopNPC_Female.mat";
    private const string MaleMaterialPath = "Assets/Npc/Resources/Npc/Mat_ShopNPC_Male.mat";

    private struct UiSpritePack
    {
        public Sprite windowBg;
        public Sprite windowBorder;
        public Sprite panelBg;
        public Sprite panelBorder;
        public Sprite buttonBg;
        public Sprite slotBg;
        public Sprite slotSelectedBorder;
        public Sprite badgeBg;
        public Sprite badgeBorder;
        public Sprite radialGlow;
        public Sprite topSheen;
        public Sprite scanlineGrid;
        public Sprite iconCoin;
        public Sprite iconShopBag;
        public Sprite iconSellTag;
        public Sprite iconClose;
        public Sprite iconLock;
        public Sprite iconPlus;
        public Sprite iconQrDemo;
    }

    [MenuItem("Tools/Project Shrink (Shop)/1. Tao Du Lieu Shop Mac Dinh (10 Item + Catalog)")]
    public static void CreateDefaultShopAssets()
    {
        EnsureFolder(ItemsFolder);
        EnsureFolder(ResourcesShopFolder);

        List<ShopItemData> createdItems = new List<ShopItemData>
        {
            CreateOrLoadItem("Item_HealthSyringe", "health_syringe", "Ống Tiêm Sinh Lực",
                "Hồi phục ngay +30 HP cho nhân vật (Phím tắt nhanh: H).",
                ShopItemCategory.Consumable, 25, 10, 1, -1, 30f, "Consumable"),

            CreateOrLoadItem("Item_AntidoteSerum", "antidote_serum", "Huyết Thanh Giải Độc",
                "Giảm ngay 25% Thanh Độc Tố (Phím tắt nhanh: V).",
                ShopItemCategory.Consumable, 35, 15, 1, -1, 0f, "Consumable"),

            CreateOrLoadItem("Item_Torch", "torch", "Đuốc Phát Sáng",
                "Tỏa ánh sáng ấm áp trong đường hầm tối và đốt mạng nhện chắn lối.",
                ShopItemCategory.WeaponTool, 40, 15, 1, 3, 0f, "Tool"),

            CreateOrLoadItem("Item_Ladder", "ladder", "Thang Leo",
                "Đặt xuống đất để leo lên các khu vực trên cao trong phòng.",
                ShopItemCategory.WeaponTool, 35, 12, 1, 5, 0f, "Tool"),

            CreateOrLoadItem("Item_Backpack", "backpack", "Balo 24 Ô",
                "Trang bị giúp tăng dung lượng Túi Đồ từ 12 ô lên 24 ô.",
                ShopItemCategory.WeaponTool, 90, 40, 1, 1, 0f, "Tool"),

            CreateOrLoadItem("Item_StoneHammer", "stone_hammer", "Búa Đá Chiến",
                "Vũ khí cận chiến mạnh mẽ (+18 Sát thương mỗi đòn đánh).",
                ShopItemCategory.WeaponTool, 85, 35, 1, 1, 0f, "Weapon"),

            CreateOrLoadItem("Item_PoisonThornSpear", "poison_thorn_spear", "Giáo Gai Độc",
                "Vũ khí cao cấp (+25 Sát thương và mở rộng tầm đánh).",
                ShopItemCategory.WeaponTool, 120, 45, 1, 1, 0f, "Weapon"),

            CreateOrLoadItem("Item_WoodBundle", "wood", "Gói Khúc Gỗ",
                "Nhận 3 Khúc Gỗ để chế tạo Balo 24 Ô và dụng cụ sinh tồn.",
                ShopItemCategory.Material, 18, 5, 3, -1, 0f, "Material"),

            CreateOrLoadItem("Item_StickBundle", "stick", "Gói Cây Gậy",
                "Nhận 3 Cây Gậy dùng chế tạo Đuốc, Thang Leo, Búa Đá.",
                ShopItemCategory.Material, 15, 5, 3, -1, 0f, "Material"),

            CreateOrLoadItem("Item_CoalBundle", "coal", "Gói Than Đen",
                "Nhận 2 Than Đen dùng chế tạo Đuốc Phát Sáng.",
                ShopItemCategory.Material, 16, 5, 2, -1, 0f, "Material")
        };

        ShopCatalog catalog = AssetDatabase.LoadAssetAtPath<ShopCatalog>(DefaultCatalogPath);
        if (catalog == null)
        {
            catalog = ScriptableObject.CreateInstance<ShopCatalog>();
            catalog.shopTitle = "CỬA HÀNG NANO";
            catalog.greetingMessage = "Chào người sống sót! Dùng Xu kiếm được từ quái để mua trang bị sinh tồn.";
            catalog.allowSelling = true;
            AssetDatabase.CreateAsset(catalog, DefaultCatalogPath);
        }

        catalog.items = createdItems;
        EditorUtility.SetDirty(catalog);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Selection.activeObject = catalog;
        EditorGUIUtility.PingObject(catalog);

        EditorUtility.DisplayDialog(
            "Đã Tạo Dữ Liệu Shop Thành Công!",
            $"Đã tạo {createdItems.Count} file Item tại:\n{ItemsFolder}\n\nVà Catalog mặc định tại:\n{DefaultCatalogPath}\n\nBạn có thể bấm vào từng file để đổi Giá, Mô tả hoặc kéo Icon Sprite vào!",
            "OK"
        );
    }

    [MenuItem("Tools/Project Shrink (Shop)/1b. Tao Du Lieu Shop VIP (Dong Vang + VipShopCatalog)")]
    public static void CreateVipShopAssets()
    {
        ShopCatalog vipCatalog = EnsureVipShopCatalogAsset();
        Selection.activeObject = vipCatalog;
        EditorGUIUtility.PingObject(vipCatalog);

        EditorUtility.DisplayDialog(
            "Đã Tạo Dữ Liệu Shop VIP Thành Công!",
            $"Đã tạo danh mục Shop VIP dùng Đồng Vàng tại:\n{VipCatalogPath}\n\n• NPC Nữ giữ nguyên Shop Bình Thường (dùng Xu).\n• NPC Nam dùng Shop VIP (dùng Đồng Vàng từ Nạp Tiền).",
            "OK"
        );
    }

    private static ShopCatalog EnsureVipShopCatalogAsset()
    {
        EnsureFolder(VipItemsFolder);
        EnsureFolder(ResourcesShopFolder);

        List<ShopItemData> vipItems = new List<ShopItemData>
        {
            CreateOrLoadItemInFolder(VipItemsFolder, "Vip_MegaSyringePack", "health_syringe", "Gói VIP Ống Tiêm Sinh Lực",
                "Nhận ngay 5 Ống Tiêm Sinh Lực (+30 HP mỗi ống, Phím nhanh: H) — dự trữ thoải mái đánh Boss.",
                ShopItemCategory.Consumable, 30, 0, 5, -1, 30f, "Consumable"),

            CreateOrLoadItemInFolder(VipItemsFolder, "Vip_PureAntidotePack", "antidote_serum", "Gói VIP Huyết Thanh Giải Độc",
                "Nhận ngay 5 Huyết Thanh Giải Độc (-25% Độc mỗi ống, Phím nhanh: V) — an toàn vượt mọi phòng độc.",
                ShopItemCategory.Consumable, 40, 0, 5, -1, 0f, "Consumable"),

            CreateOrLoadItemInFolder(VipItemsFolder, "Vip_PoisonThornSpear", "poison_thorn_spear", "Giáo Gai Độc (VIP)",
                "Vũ khí cao cấp (+25 Sát thương & tầm đánh xa) — mở khóa ngay bằng Đồng Vàng không cần chế tạo.",
                ShopItemCategory.WeaponTool, 80, 0, 1, 1, 0f, "Weapon"),

            CreateOrLoadItemInFolder(VipItemsFolder, "Vip_StoneHammer", "stone_hammer", "Búa Đá Chiến (VIP)",
                "Vũ khí cận chiến mạnh mẽ (+18 Sát thương mỗi đòn) — trang bị tức thì từ Shop VIP.",
                ShopItemCategory.WeaponTool, 55, 0, 1, 1, 0f, "Weapon"),

            CreateOrLoadItemInFolder(VipItemsFolder, "Vip_Backpack24", "backpack", "Balo 24 Ô (VIP)",
                "Nâng gấp đôi dung lượng Túi Đồ từ 12 ô lên 24 ô ngay lập tức.",
                ShopItemCategory.WeaponTool, 60, 0, 1, 1, 0f, "Tool"),

            CreateOrLoadItemInFolder(VipItemsFolder, "Vip_TorchPack", "torch", "Bộ Đuốc VIP",
                "Nhận ngay 3 Đuốc Phát Sáng để soi đường hầm tối và đốt sạch mạng nhện chắn lối.",
                ShopItemCategory.WeaponTool, 35, 0, 3, 5, 0f, "Tool"),

            CreateOrLoadItemInFolder(VipItemsFolder, "Vip_LadderPack", "ladder", "Bộ Thang Leo VIP",
                "Nhận ngay 3 Thang Leo để chinh phục các khu vực trên cao trong 7 Map.",
                ShopItemCategory.WeaponTool, 30, 0, 3, 5, 0f, "Tool")
        };

        ShopCatalog catalog = AssetDatabase.LoadAssetAtPath<ShopCatalog>(VipCatalogPath);
        if (catalog == null)
        {
            catalog = ScriptableObject.CreateInstance<ShopCatalog>();
            AssetDatabase.CreateAsset(catalog, VipCatalogPath);
        }

        catalog.shopTitle = "CỬA HÀNG VIP HOÀNG KIM";
        catalog.greetingMessage = "Chào khách VIP! Sử dụng Đồng Vàng (từ Nạp Tiền) để mua gói trang bị cao cấp.";
        catalog.currencyType = ShopCurrencyType.Gold;
        catalog.allowSelling = false;
        catalog.items = vipItems;

        EditorUtility.SetDirty(catalog);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return catalog;
    }

    private const string FemaleRiggedModelPath = "Assets/Npc/Npc_female/idle_femalle_npc.fbx";
    private const string MaleRiggedModelPath = "Assets/Npc/Npc_male/Idle (1).fbx";

    private static string GetRiggedNpcModelPath(bool isFemale) => isFemale ? FemaleRiggedModelPath : MaleRiggedModelPath;

    [MenuItem("Tools/Project Shrink (Shop)/2. Dat NPC Ban Hang (Nam - Shop VIP) Vao Scene Hien Tai")]
    public static void SpawnMaleShopNpc()
    {
        SpawnShopNpcInActiveScene(
            searchFolder: "Assets/Npc/Npc_male",
            preferredModelHint: "Idle (1)",
            npcObjectName: "ShopNPC_Male",
            displayName: "Thương Nhân VIP (Nam)",
            isVip: true
        );
    }

    [MenuItem("Tools/Project Shrink (Shop)/3. Dat NPC Ban Hang (Nu - Shop Thuong) Vao Scene Hien Tai")]
    public static void SpawnFemaleShopNpc()
    {
        SpawnShopNpcInActiveScene(
            searchFolder: "Assets/Npc/Npc_female",
            preferredModelHint: "idle_femalle_npc",
            npcObjectName: "ShopNPC_Female",
            displayName: "Thương Nhân Nano (Nữ)",
            isVip: false
        );
    }

    private static void SpawnShopNpcInActiveScene(string searchFolder, string preferredModelHint, string npcObjectName, string displayName, bool isVip)
    {
        bool isFemale = searchFolder.IndexOf("female", System.StringComparison.OrdinalIgnoreCase) >= 0;

        // Đảm bảo màu sắc (Material URP) & Animator Humanoid (có xương Mixamo) đã được cấu hình trước khi sinh NPC
        Material coloredMat = EnsureNpcColoredMaterial(isFemale);
        AnimatorController ctrl = EnsureNpcAnimatorController(isFemale, out Avatar npcAvatar);

        ShopCatalog catalog;
        if (isVip)
        {
            catalog = EnsureVipShopCatalogAsset();
        }
        else
        {
            catalog = AssetDatabase.LoadAssetAtPath<ShopCatalog>(DefaultCatalogPath);
            if (catalog == null)
            {
                CreateDefaultShopAssets();
                catalog = AssetDatabase.LoadAssetAtPath<ShopCatalog>(DefaultCatalogPath);
            }
        }

        // Luôn ưu tiên model FBX đã gắn xương Mixamo (idle_femalle_npc / Idle (1)), KHÔNG dùng file tripo_convert tĩnh (T-pose không có xương)
        GameObject modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GetRiggedNpcModelPath(isFemale))
            ?? FindNpcModelPrefab(searchFolder, preferredModelHint);
        GameObject npcGo;
        if (modelPrefab != null)
        {
            npcGo = (GameObject)PrefabUtility.InstantiatePrefab(modelPrefab);
            npcGo.name = npcObjectName;
        }
        else
        {
            npcGo = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            npcGo.name = npcObjectName;
        }

        PlayerController pc = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
        if (pc != null)
        {
            Vector3 offset = pc.transform.right * (isVip ? -0.45f : 0.45f);
            npcGo.transform.position = pc.transform.position + offset;
            npcGo.transform.rotation = Quaternion.LookRotation(-offset.normalized, Vector3.up);
            npcGo.transform.localScale = pc.transform.localScale;
        }
        else
        {
            npcGo.transform.position = Vector3.zero;
            npcGo.transform.localScale = new Vector3(0.038f, 0.038f, 0.038f);
        }

        ShopNpcInteractable interactable = npcGo.GetComponent<ShopNpcInteractable>();
        if (interactable == null) interactable = npcGo.AddComponent<ShopNpcInteractable>();
        interactable.npcDisplayName = displayName;
        interactable.npcRoleTitle = isVip ? "Shop VIP • Giao Dịch Đồng Vàng" : "Shop Bình Thường • Giao Dịch Xu";
        interactable.isVipMerchant = isVip;
        interactable.shopCatalog = catalog;
        interactable.interactDistance = 0.10f;
        interactable.interactKey = KeyCode.E;
        if (isVip)
        {
            interactable.greetingLine = "Chào khách VIP! Tôi chuyên cung cấp trang bị cao cấp giao dịch bằng Đồng Vàng. Cậu muốn xem Shop VIP hay nạp thêm Đồng Vàng không?";
            interactable.farewellLine = "Hẹn gặp lại khách VIP! Khi nào cần trang bị cao cấp hay nạp Đồng Vàng cứ ghé tôi nhé.";
        }

        ApplyNpcAnimatorToObject(npcGo, interactable, ctrl, npcAvatar);
        ApplyNpcMaterialToObject(npcGo, coloredMat);

        Undo.RegisterCreatedObjectUndo(npcGo, "Spawn Shop NPC");
        Selection.activeGameObject = npcGo;
        SceneView.FrameLastActiveSceneView();

        Debug.Log($"[ShopSetupTools] Đã đặt '{npcObjectName}' ({(isVip ? "Shop VIP - Đồng Vàng" : "Shop Thường - Xu")}, kèm Màu + Animator + Hội thoại) vào Scene! Nhấn Ctrl+S để lưu.");
    }

    // =========================================================================
    // 5. CẤU HÌNH MÀU SẮC (URP) + HUMANOID + ANIMATOR + SHOP VIP CHO NPC NAM & NỮ
    // =========================================================================
    [MenuItem("Tools/Project Shrink (Shop)/5. Cau Hinh Mau + Animation + Shop VIP Cho NPC (Nam & Nu)")]
    public static void SetupNpcAnimationsAndControllers()
    {
        ShopCatalog vipCatalog = EnsureVipShopCatalogAsset();
        ShopCatalog normalCatalog = AssetDatabase.LoadAssetAtPath<ShopCatalog>(DefaultCatalogPath);

        Material femaleMat = EnsureNpcColoredMaterial(isFemale: true);
        Material maleMat = EnsureNpcColoredMaterial(isFemale: false);

        AnimatorController femaleCtrl = EnsureNpcAnimatorController(isFemale: true, out Avatar femaleAvatar);
        AnimatorController maleCtrl = EnsureNpcAnimatorController(isFemale: false, out Avatar maleAvatar);

        int updatedInScene = 0;
        int replacedStaticTpose = 0;
        ShopNpcInteractable[] npcsInScene = UnityEngine.Object.FindObjectsByType<ShopNpcInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < npcsInScene.Length; i++)
        {
            ShopNpcInteractable npc = npcsInScene[i];
            if (npc == null) continue;

            bool isFemale = npc.gameObject.name.IndexOf("female", System.StringComparison.OrdinalIgnoreCase) >= 0
                || npc.npcDisplayName.IndexOf("nữ", System.StringComparison.OrdinalIgnoreCase) >= 0;

            // Nếu NPC đang dùng mesh tĩnh tripo_convert (không có SkinnedMeshRenderer / không có xương nên bị đứng T-pose),
            // tự động thay tại chỗ bằng bản Mixamo đã gắn xương (giữ nguyên vị trí, góc xoay, scale và mọi thiết lập).
            if (npc.GetComponentInChildren<SkinnedMeshRenderer>(true) == null)
            {
                GameObject riggedPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GetRiggedNpcModelPath(isFemale));
                if (riggedPrefab != null)
                {
                    GameObject oldGo = npc.gameObject;
                    GameObject newGo = (GameObject)PrefabUtility.InstantiatePrefab(riggedPrefab, oldGo.transform.parent);
                    newGo.name = oldGo.name;
                    newGo.transform.SetSiblingIndex(oldGo.transform.GetSiblingIndex());
                    newGo.transform.localPosition = oldGo.transform.localPosition;
                    newGo.transform.localRotation = oldGo.transform.localRotation;
                    newGo.transform.localScale = oldGo.transform.localScale;

                    ShopNpcInteractable newNpc = newGo.GetComponent<ShopNpcInteractable>();
                    if (newNpc == null) newNpc = newGo.AddComponent<ShopNpcInteractable>();
                    newNpc.npcDisplayName = npc.npcDisplayName;
                    newNpc.npcRoleTitle = npc.npcRoleTitle;
                    newNpc.isVipMerchant = npc.isVipMerchant;
                    newNpc.shopCatalog = npc.shopCatalog;
                    newNpc.interactKey = npc.interactKey;
                    newNpc.interactDistance = npc.interactDistance;
                    newNpc.facePlayerWhenNear = npc.facePlayerWhenNear;
                    newNpc.turnSpeed = npc.turnSpeed;
                    newNpc.enableDialogueBeforeShop = npc.enableDialogueBeforeShop;
                    newNpc.typewriterCharsPerSecond = npc.typewriterCharsPerSecond;
                    newNpc.greetingLine = npc.greetingLine;
                    newNpc.farewellLine = npc.farewellLine;
                    newNpc.survivalTipLines = npc.survivalTipLines;
                    newNpc.customMapHintLine = npc.customMapHintLine;

                    Undo.RegisterCreatedObjectUndo(newGo, "Replace Unrigged NPC With Rigged Mixamo NPC");
                    Undo.DestroyObjectImmediate(oldGo);
                    npc = newNpc;
                    replacedStaticTpose++;
                }
            }

            ApplyNpcAnimatorToObject(npc.gameObject, npc, isFemale ? femaleCtrl : maleCtrl, isFemale ? femaleAvatar : maleAvatar);
            ApplyNpcMaterialToObject(npc.gameObject, isFemale ? femaleMat : maleMat);

            // Tự động phân vai: NPC Nữ = Shop Bình Thường (Xu), NPC Nam = Shop VIP (Đồng Vàng)
            if (isFemale)
            {
                npc.isVipMerchant = false;
                if (npc.shopCatalog == null && normalCatalog != null) npc.shopCatalog = normalCatalog;
                npc.npcRoleTitle = "Shop Bình Thường • Giao Dịch Xu";
            }
            else
            {
                npc.isVipMerchant = true;
                npc.shopCatalog = vipCatalog;
                npc.npcRoleTitle = "Shop VIP • Giao Dịch Đồng Vàng";
                if (npc.npcDisplayName == "Thương Nhân Nano (Nam)" || npc.npcDisplayName == "Thương Nhân Nano")
                {
                    npc.npcDisplayName = "Thương Nhân VIP (Nam)";
                }
            }

            if (npc.interactDistance > 0.14f)
            {
                npc.interactDistance = 0.10f;
            }

            EditorUtility.SetDirty(npc);
            EditorUtility.SetDirty(npc.gameObject);
            updatedInScene++;
        }

        if (updatedInScene > 0)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        string replaceNote = replacedStaticTpose > 0
            ? $"• Đã tự động thay {replacedStaticTpose} NPC bị T-pose (mesh tĩnh không xương) bằng model Mixamo có xương tại đúng vị trí cũ!\n"
            : "";

        EditorUtility.DisplayDialog(
            "Đã Cấu Hình Màu + Animation + Shop VIP Thành Công!",
            replaceNote +
            $"• Đã gắn texture màu URP Lit cho cả NPC Nữ & NPC Nam (Mat_ShopNPC_Female / Mat_ShopNPC_Male).\n" +
            $"• Đã thiết lập Humanoid Avatar + Loop + AnimatorController (Idle / Talk / Thankful) từ FBX có xương.\n" +
            $"• Đã tạo Shop VIP (Đồng Vàng) tại:\n  {VipCatalogPath}\n" +
            $"• Đã cập nhật {updatedInScene} NPC trong Scene hiện tại.\n\n" +
            $"Tiếp theo: Nhấn Ctrl+S để lưu Scene rồi bấm Play — NPC sẽ đứng tư thế Idle tự nhiên và có animation khi trò chuyện!",
            "OK"
        );
    }

    private static Material EnsureNpcColoredMaterial(bool isFemale)
    {
        EnsureFolder(NpcResourcesFolder);

        string modelPath = GetRiggedNpcModelPath(isFemale);
        string fbmFolder = isFemale
            ? "Assets/Npc/Npc_female/npc-female/tripo_convert_2627810e-607a-40e7-b9f8-ff79dc10b658.fbm"
            : "Assets/Npc/Npc_male/npc-male/tripo_convert_3d5576ea-9a7b-4022-b9f8-6ad0c39e0e83.fbm";
        string matPath = isFemale ? FemaleMaterialPath : MaleMaterialPath;

        Texture2D baseColorTex = FindTextureByKeyword(fbmFolder, "BaseColor");
        Texture2D normalTex = FindTextureByKeyword(fbmFolder, "Normal");
        if (normalTex != null)
        {
            string normalPath = AssetDatabase.GetAssetPath(normalTex);
            TextureImporter normImporter = AssetImporter.GetAtPath(normalPath) as TextureImporter;
            if (normImporter != null && normImporter.textureType != TextureImporterType.NormalMap)
            {
                normImporter.textureType = TextureImporterType.NormalMap;
                normImporter.SaveAndReimport();
                normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
            }
        }

        bool isSrp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
        Shader litShader = isSrp
            ? (Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Simple Lit") ?? Shader.Find("Standard"))
            : (Shader.Find("Standard") ?? Shader.Find("Legacy Shaders/Diffuse"));

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(litShader);
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else if (litShader != null && mat.shader != litShader)
        {
            mat.shader = litShader;
        }

        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
        if (baseColorTex != null)
        {
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", baseColorTex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", baseColorTex);
        }
        if (normalTex != null && mat.HasProperty("_BumpMap"))
        {
            mat.SetTexture("_BumpMap", normalTex);
            mat.SetFloat("_BumpScale", 1.0f);
            mat.EnableKeyword("_NORMALMAP");
        }
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.05f);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.25f);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.28f);

        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();

        // Remap trực tiếp các Material nhúng bên trong FBX sang Material URP có màu này
        ModelImporter importer = AssetImporter.GetAtPath(modelPath) as ModelImporter;
        if (importer != null)
        {
            UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(modelPath);
            bool remapped = false;
            if (subAssets != null)
            {
                for (int i = 0; i < subAssets.Length; i++)
                {
                    if (subAssets[i] is Material embeddedMat)
                    {
                        importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), embeddedMat.name), mat);
                        remapped = true;
                    }
                }
            }
            if (remapped)
            {
                importer.SaveAndReimport();
            }
        }

        return mat;
    }

    private static Texture2D FindTextureByKeyword(string folder, string keyword)
    {
        if (!AssetDatabase.IsValidFolder(folder)) return null;
        string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { folder });
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            if (path.IndexOf(keyword, System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }
        }
        return null;
    }

    private static void ApplyNpcMaterialToObject(GameObject npcGo, Material mat)
    {
        if (npcGo == null || mat == null) return;
        Renderer[] renderers = npcGo.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null) continue;
            int count = Mathf.Max(1, r.sharedMaterials.Length);
            Material[] mats = new Material[count];
            for (int m = 0; m < count; m++) mats[m] = mat;
            r.sharedMaterials = mats;
            EditorUtility.SetDirty(r);
        }
    }

    private static AnimatorController EnsureNpcAnimatorController(bool isFemale, out Avatar modelAvatar)
    {
        EnsureFolder(NpcResourcesFolder);

        string idlePath = isFemale
            ? "Assets/Npc/Npc_female/idle_femalle_npc.fbx"
            : "Assets/Npc/Npc_male/Idle (1).fbx";
        string talkPath = isFemale
            ? "Assets/Npc/Npc_female/Thinking_female_npc.fbx"
            : "Assets/Npc/Npc_male/Talking.fbx";
        string thankPath = isFemale
            ? "Assets/Npc/Npc_female/Thankful_female_npc.fbx"
            : "Assets/Npc/Npc_male/Thankful.fbx";
        string controllerPath = isFemale ? FemaleControllerPath : MaleControllerPath;

        ConfigureNpcFbxAsHumanoid(idlePath, configureClip: true, loopClip: true);
        ConfigureNpcFbxAsHumanoid(talkPath, configureClip: true, loopClip: true);
        ConfigureNpcFbxAsHumanoid(thankPath, configureClip: true, loopClip: false);

        // Lấy Humanoid Avatar chuẩn từ FBX Mixamo đã gắn xương (idlePath), không lấy từ tripo_convert không xương
        modelAvatar = LoadFirstAssetOfType<Avatar>(idlePath);
        AnimationClip idleClip = LoadFirstAnimationClip(idlePath);
        AnimationClip talkClip = LoadFirstAnimationClip(talkPath);
        AnimationClip thankClip = LoadFirstAnimationClip(thankPath);

        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath) != null)
        {
            AssetDatabase.DeleteAsset(controllerPath);
        }

        AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
        controller.AddParameter("IsTalking", AnimatorControllerParameterType.Bool);
        controller.AddParameter("Talk", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("Thank", AnimatorControllerParameterType.Trigger);

        AnimatorStateMachine sm = controller.layers[0].stateMachine;
        AnimatorState idleState = sm.AddState("Idle", new Vector3(260f, 110f, 0f));
        idleState.motion = idleClip;
        sm.defaultState = idleState;

        AnimatorState talkState = sm.AddState("Talk", new Vector3(540f, 110f, 0f));
        talkState.motion = talkClip != null ? talkClip : idleClip;

        AnimatorState thankState = sm.AddState("Thank", new Vector3(400f, -30f, 0f));
        thankState.motion = thankClip != null ? thankClip : talkState.motion;

        // Idle -> Talk (khi mở hội thoại hoặc mở Shop)
        AnimatorStateTransition idleToTalkBool = idleState.AddTransition(talkState);
        idleToTalkBool.hasExitTime = false;
        idleToTalkBool.duration = 0.18f;
        idleToTalkBool.AddCondition(AnimatorConditionMode.If, 0f, "IsTalking");

        AnimatorStateTransition idleToTalkTrigger = idleState.AddTransition(talkState);
        idleToTalkTrigger.hasExitTime = false;
        idleToTalkTrigger.duration = 0.15f;
        idleToTalkTrigger.AddCondition(AnimatorConditionMode.If, 0f, "Talk");

        // Talk -> Idle (khi kết thúc hội thoại & đóng Shop)
        AnimatorStateTransition talkToIdle = talkState.AddTransition(idleState);
        talkToIdle.hasExitTime = false;
        talkToIdle.duration = 0.22f;
        talkToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsTalking");

        // AnyState -> Thank (khi mua / bán đồ hoặc tạm biệt)
        AnimatorStateTransition anyToThank = sm.AddAnyStateTransition(thankState);
        anyToThank.hasExitTime = false;
        anyToThank.duration = 0.12f;
        anyToThank.canTransitionToSelf = true;
        anyToThank.AddCondition(AnimatorConditionMode.If, 0f, "Thank");

        // Thank -> Talk (nếu vẫn đang trong Shop/Hội thoại)
        AnimatorStateTransition thankToTalk = thankState.AddTransition(talkState);
        thankToTalk.hasExitTime = true;
        thankToTalk.exitTime = 0.88f;
        thankToTalk.duration = 0.18f;
        thankToTalk.AddCondition(AnimatorConditionMode.If, 0f, "IsTalking");

        // Thank -> Idle (nếu đã rời hội thoại)
        AnimatorStateTransition thankToIdle = thankState.AddTransition(idleState);
        thankToIdle.hasExitTime = true;
        thankToIdle.exitTime = 0.88f;
        thankToIdle.duration = 0.20f;
        thankToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsTalking");

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        return controller;
    }

    private static void ConfigureNpcFbxAsHumanoid(string fbxPath, bool configureClip, bool loopClip)
    {
        ModelImporter importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
        if (importer == null)
        {
            Debug.LogWarning($"[ShopSetupTools] Không tìm thấy FBX tại: {fbxPath}");
            return;
        }

        bool rigChanged = false;
        if (importer.animationType != ModelImporterAnimationType.Human)
        {
            importer.animationType = ModelImporterAnimationType.Human;
            rigChanged = true;
        }

        if (importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
        {
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            rigChanged = true;
        }

        if (rigChanged)
        {
            importer.SaveAndReimport();
        }

        if (configureClip)
        {
            ModelImporterClipAnimation[] clips = importer.clipAnimations;
            if (clips == null || clips.Length == 0)
            {
                clips = importer.defaultClipAnimations;
            }

            if (clips != null && clips.Length > 0)
            {
                for (int i = 0; i < clips.Length; i++)
                {
                    clips[i].loopTime = loopClip;
                    clips[i].lockRootRotation = true;
                    clips[i].lockRootHeightY = true;
                    clips[i].lockRootPositionXZ = true;
                    clips[i].keepOriginalOrientation = true;
                    clips[i].keepOriginalPositionY = true;
                    clips[i].keepOriginalPositionXZ = true;
                }
                importer.clipAnimations = clips;
                importer.SaveAndReimport();
            }
        }
    }

    private static AnimationClip LoadFirstAnimationClip(string fbxPath)
    {
        UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
        if (assets == null) return null;
        for (int i = 0; i < assets.Length; i++)
        {
            if (assets[i] is AnimationClip clip && !clip.name.StartsWith("__preview__", System.StringComparison.OrdinalIgnoreCase))
            {
                return clip;
            }
        }
        return null;
    }

    private static T LoadFirstAssetOfType<T>(string assetPath) where T : UnityEngine.Object
    {
        UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
        if (assets == null) return null;
        for (int i = 0; i < assets.Length; i++)
        {
            if (assets[i] is T typed) return typed;
        }
        return null;
    }

    private static void ApplyNpcAnimatorToObject(GameObject npcGo, ShopNpcInteractable interactable, AnimatorController controller, Avatar avatar)
    {
        if (npcGo == null) return;
        Animator anim = npcGo.GetComponentInChildren<Animator>();
        if (anim == null) anim = npcGo.AddComponent<Animator>();

        anim.runtimeAnimatorController = controller;
        if (avatar != null) anim.avatar = avatar;
        anim.applyRootMotion = false;
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        anim.updateMode = AnimatorUpdateMode.UnscaledTime;

        if (interactable != null)
        {
            interactable.npcAnimator = anim;
            EditorUtility.SetDirty(interactable);
        }
        EditorUtility.SetDirty(anim);
    }

    // =========================================================================
    // 4. TẠO & NÂNG CẤP UI SHOP CANVAS SCI-FI NANO-LAB (9-SLICE + ICONS + JUICE)
    // =========================================================================
    [MenuItem("Tools/Project Shrink (Shop)/4. Tao UI Shop Canvas (Sci-Fi Nano Dep + Prefab)")]
    public static void CreateShopCanvasAndPrefabs()
    {
        EnsureFolder(PrefabsFolder);
        EnsureFolder(ResourcesShopFolder);
        EnsureFolder(SpritesFolder);

        if (AssetDatabase.LoadAssetAtPath<ShopCatalog>(DefaultCatalogPath) == null)
        {
            CreateDefaultShopAssets();
        }

        // 0. Tự động cấu hình 9-Slice & Sprite Import cho toàn bộ bộ đồ họa UI Sci-Fi Nano
        AssetDatabase.Refresh();
        UiSpritePack sp = ConfigureAndLoadUiSprites();

        Font uiFont = GetDefaultUiFont();

        // 1. Tạo hoặc cập nhật Prefab thẻ sản phẩm (ShopItemSlot.prefab)
        ShopItemSlotUI slotPrefabAsset = BuildAndSaveItemSlotPrefab(uiFont, sp);

        // 2. Xóa ShopCanvas cũ trong Scene hiện tại nếu đang có để tránh trùng
        ShopCanvasUI existingInScene = UnityEngine.Object.FindAnyObjectByType<ShopCanvasUI>();
        if (existingInScene != null)
        {
            Undo.DestroyObjectImmediate(existingInScene.gameObject);
        }

        // 3. Dựng đầy đủ ShopCanvas Sci-Fi Nano-Lab Dark Glass + Animations + Toast
        GameObject canvasGo = BuildShopCanvasHierarchy(uiFont, slotPrefabAsset, sp);

        // 4. Lưu thành Prefab tại Assets/shoptest/Resources/Shop/ShopCanvas.prefab để tự hoạt động trên cả 7 Map
        PrefabUtility.SaveAsPrefabAssetAndConnect(canvasGo, CanvasPrefabPath, InteractionMode.UserAction);

        // 5. Đảm bảo EventSystem chuẩn Unity 6 New Input System (InputSystemUIInputModule)
        EnsureEventSystemForNewInputSystem();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Undo.RegisterCreatedObjectUndo(canvasGo, "Create Sci-Fi Nano Shop UI Canvas");
        Selection.activeGameObject = canvasGo;

        EditorUtility.DisplayDialog(
            "Đã Nâng Cấp UI Shop Sci-Fi Nano Thành Công!",
            "Giao diện Shop đã được nâng cấp toàn diện:\n\n" +
            "• Khung vát góc Sci-Fi 9-Slice + lưới công nghệ + ánh sáng đỉnh + đổ bóng mềm.\n" +
            "• Bộ icon vector sắc nét (Xu vàng, Giỏ hàng, Trao đổi, Khóa, Đóng) thay thế emoji cũ.\n" +
            "• Hào quang thở nhẹ đổi màu theo danh mục + 3 thẻ thông tin (Loại / Đang có / Kho).\n" +
            "• Animation mở/đóng mượt, Hover/Click nút bấm, nảy Xu, rung nút khi thiếu tiền & Toast thông báo.\n\n" +
            "Mẹo tùy biến nhanh:\n" +
            "• Muốn đổi font đẹp hơn? Kéo file .ttf (VD: Be Vietnam Pro, Chakra Petch) vào mục [8. Override Font] trên ShopCanvas!\n" +
            "• Nhấn Ctrl+S để lưu Scene hiện tại.",
            "Tuyệt vời!"
        );
    }

    private static UiSpritePack ConfigureAndLoadUiSprites()
    {
        UiSpritePack pack = new UiSpritePack
        {
            windowBg = ImportAndLoadSprite("UI_SciFi_Window.png", new Vector4(60f, 60f, 60f, 60f)),
            windowBorder = ImportAndLoadSprite("UI_SciFi_WindowBorder.png", new Vector4(60f, 60f, 60f, 60f)),
            panelBg = ImportAndLoadSprite("UI_SciFi_Panel.png", new Vector4(22f, 22f, 22f, 22f)),
            panelBorder = ImportAndLoadSprite("UI_SciFi_PanelBorder.png", new Vector4(22f, 22f, 22f, 22f)),
            buttonBg = ImportAndLoadSprite("UI_SciFi_Button.png", new Vector4(22f, 22f, 22f, 22f)),
            slotBg = ImportAndLoadSprite("UI_SciFi_Slot.png", new Vector4(20f, 20f, 20f, 20f)),
            slotSelectedBorder = ImportAndLoadSprite("UI_SciFi_SlotSelectedBorder.png", new Vector4(22f, 22f, 22f, 22f)),
            badgeBg = ImportAndLoadSprite("UI_SciFi_Badge.png", new Vector4(30f, 18f, 30f, 18f)),
            badgeBorder = ImportAndLoadSprite("UI_SciFi_BadgeBorder.png", new Vector4(30f, 18f, 30f, 18f)),
            radialGlow = ImportAndLoadSprite("UI_RadialGlow.png", Vector4.zero),
            topSheen = ImportAndLoadSprite("UI_TopSheen.png", Vector4.zero),
            scanlineGrid = ImportAndLoadSprite("UI_ScanlineGrid.png", Vector4.zero, repeatWrap: true),
            iconCoin = ImportAndLoadSprite("Icon_Coin.png", Vector4.zero),
            iconShopBag = ImportAndLoadSprite("Icon_ShopBag.png", Vector4.zero),
            iconSellTag = ImportAndLoadSprite("Icon_SellTag.png", Vector4.zero),
            iconClose = ImportAndLoadSprite("Icon_Close.png", Vector4.zero),
            iconLock = ImportAndLoadSprite("Icon_Lock.png", Vector4.zero),
            iconPlus = ImportAndLoadSprite("Icon_Plus.png", Vector4.zero),
            iconQrDemo = ImportAndLoadSprite("Icon_QrDemo.png", Vector4.zero)
        };
        return pack;
    }

    private static Sprite ImportAndLoadSprite(string fileName, Vector4 border, bool repeatWrap = false)
    {
        string path = $"{SpritesFolder}/{fileName}";
        TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null) return null;

        bool changed = false;
        if (importer.textureType != TextureImporterType.Sprite)
        {
            importer.textureType = TextureImporterType.Sprite;
            changed = true;
        }
        if (importer.spriteImportMode != SpriteImportMode.Single)
        {
            importer.spriteImportMode = SpriteImportMode.Single;
            changed = true;
        }
        if (importer.spriteBorder != border)
        {
            importer.spriteBorder = border;
            changed = true;
        }
        if (importer.mipmapEnabled)
        {
            importer.mipmapEnabled = false;
            changed = true;
        }
        if (!importer.alphaIsTransparency)
        {
            importer.alphaIsTransparency = true;
            changed = true;
        }
        TextureWrapMode targetWrap = repeatWrap ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
        if (importer.wrapMode != targetWrap)
        {
            importer.wrapMode = targetWrap;
            changed = true;
        }
        if (importer.textureCompression != TextureImporterCompression.Uncompressed)
        {
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            changed = true;
        }

        if (changed)
        {
            importer.SaveAndReimport();
        }

        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    private static Font GetDefaultUiFont()
    {
        Font f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (f == null) f = Resources.GetBuiltinResource<Font>("Arial.ttf");
        return f;
    }

    // =========================================================================
    // PREFAB THẺ SẢN PHẨM (ShopItemSlot.prefab)
    // =========================================================================
    private static ShopItemSlotUI BuildAndSaveItemSlotPrefab(Font uiFont, UiSpritePack sp)
    {
        GameObject root = new GameObject("ShopItemSlot", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement), typeof(ShopItemSlotUI), typeof(ShopButtonJuice));
        RectTransform rt = root.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(690f, 96f);

        LayoutElement le = root.GetComponent<LayoutElement>();
        le.minHeight = 92f;
        le.preferredHeight = 96f;
        le.flexibleWidth = 1f;

        Image bg = root.GetComponent<Image>();
        ApplySlicedSprite(bg, sp.slotBg, new Color(0.085f, 0.125f, 0.195f, 0.94f), 1.1f);
        AddSoftShadow(root, new Vector2(0f, -3f), 0.35f);

        // Lớp ánh sáng hover mờ phủ trên thẻ
        GameObject hoverOverlayGo = CreateUiChild("HoverOverlay", root.transform);
        StretchFull(hoverOverlayGo.GetComponent<RectTransform>());
        Image hoverImg = hoverOverlayGo.AddComponent<Image>();
        ApplySlicedSprite(hoverImg, sp.slotBg, new Color(0.24f, 0.86f, 0.98f, 0f), 1.1f);
        hoverImg.raycastTarget = false;

        Button btn = root.GetComponent<Button>();
        btn.targetGraphic = bg;
        btn.transition = Selectable.Transition.ColorTint;
        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.08f, 1.10f, 1.14f, 1f);
        cb.pressedColor = new Color(0.90f, 0.93f, 0.97f, 1f);
        cb.fadeDuration = 0.08f;
        btn.colors = cb;

        ShopButtonJuice juice = root.GetComponent<ShopButtonJuice>();
        juice.hoverScale = 1.014f;
        juice.pressScale = 0.985f;
        juice.hoverGlowGraphic = hoverImg;
        juice.idleGlowAlpha = 0f;
        juice.hoverGlowAlpha = 0.10f;

        // Viền chọn bo tròn toàn khung + thanh nhấn dày bên trái
        GameObject borderGo = CreateUiChild("SelectionBorder", root.transform);
        StretchFull(borderGo.GetComponent<RectTransform>());
        Image borderImg = borderGo.AddComponent<Image>();
        ApplySlicedSprite(borderImg, sp.slotSelectedBorder, new Color(0.18f, 0.85f, 0.96f, 1f), 1.1f);
        borderImg.raycastTarget = false;

        // Khung Icon trái bo tròn + viền màu theo danh mục
        GameObject iconBox = CreateUiChild("IconBox", root.transform);
        RectTransform iconBoxRt = iconBox.GetComponent<RectTransform>();
        iconBoxRt.anchorMin = new Vector2(0f, 0.5f);
        iconBoxRt.anchorMax = new Vector2(0f, 0.5f);
        iconBoxRt.pivot = new Vector2(0f, 0.5f);
        iconBoxRt.anchoredPosition = new Vector2(20f, 0f);
        iconBoxRt.sizeDelta = new Vector2(70f, 70f);
        Image iconBoxBg = iconBox.AddComponent<Image>();
        ApplySlicedSprite(iconBoxBg, sp.panelBg, new Color(0.045f, 0.072f, 0.118f, 0.96f), 1.4f);
        iconBoxBg.raycastTarget = false;

        GameObject iconBoxSheen = CreateUiChild("Sheen", iconBox.transform);
        RectTransform iconSheenRt = iconBoxSheen.GetComponent<RectTransform>();
        iconSheenRt.anchorMin = new Vector2(0f, 0.45f);
        iconSheenRt.anchorMax = new Vector2(1f, 1f);
        iconSheenRt.offsetMin = new Vector2(2f, 0f);
        iconSheenRt.offsetMax = new Vector2(-2f, -2f);
        Image iconSheenImg = iconBoxSheen.AddComponent<Image>();
        iconSheenImg.sprite = sp.topSheen;
        iconSheenImg.color = new Color(1f, 1f, 1f, 0.07f);
        iconSheenImg.raycastTarget = false;

        GameObject iconBoxBorderGo = CreateUiChild("IconBoxBorder", iconBox.transform);
        StretchFull(iconBoxBorderGo.GetComponent<RectTransform>());
        Image iconBoxBorderImg = iconBoxBorderGo.AddComponent<Image>();
        ApplySlicedSprite(iconBoxBorderImg, sp.panelBorder, new Color(0.18f, 0.84f, 0.56f, 0.72f), 1.4f);
        iconBoxBorderImg.raycastTarget = false;

        GameObject iconGo = CreateUiChild("IconImage", iconBox.transform);
        StretchFull(iconGo.GetComponent<RectTransform>(), 8f, 8f, 8f, 8f);
        Image iconImg = iconGo.AddComponent<Image>();
        iconImg.preserveAspect = true;
        iconImg.raycastTarget = false;

        // Tên vật phẩm
        Text nameTxt = CreateText("NameText", root.transform, uiFont, "Tên Vật Phẩm", 21, FontStyle.Bold, TextAnchor.MiddleLeft, Color.white);
        RectTransform nameRt = nameTxt.rectTransform;
        nameRt.anchorMin = new Vector2(0f, 0.48f);
        nameRt.anchorMax = new Vector2(1f, 1f);
        nameRt.offsetMin = new Vector2(106f, 0f);
        nameRt.offsetMax = new Vector2(-176f, -10f);
        AddTextShadow(nameTxt.gameObject);

        // Phụ đề (Danh mục / Tồn kho)
        Text subTxt = CreateText("SubtitleText", root.transform, uiFont, "Hồi Phục", 15, FontStyle.Normal, TextAnchor.MiddleLeft, new Color(0.60f, 0.69f, 0.80f, 1f));
        RectTransform subRt = subTxt.rectTransform;
        subRt.anchorMin = new Vector2(0f, 0f);
        subRt.anchorMax = new Vector2(1f, 0.48f);
        subRt.offsetMin = new Vector2(106f, 10f);
        subRt.offsetMax = new Vector2(-176f, 2f);

        // Pill hiển thị giá Xu / VNĐ bên phải (kèm icon đồng xu vàng / khóa)
        GameObject priceBadge = CreateUiChild("PriceBadge", root.transform);
        RectTransform pbRt = priceBadge.GetComponent<RectTransform>();
        pbRt.anchorMin = new Vector2(1f, 0.5f);
        pbRt.anchorMax = new Vector2(1f, 0.5f);
        pbRt.pivot = new Vector2(1f, 0.5f);
        pbRt.anchoredPosition = new Vector2(-16f, 0f);
        pbRt.sizeDelta = new Vector2(148f, 44f);
        Image pbBg = priceBadge.AddComponent<Image>();
        ApplySlicedSprite(pbBg, sp.badgeBg, new Color(0.05f, 0.08f, 0.13f, 0.92f), 1.4f);
        pbBg.raycastTarget = false;

        GameObject pbBorderGo = CreateUiChild("PriceBadgeBorder", priceBadge.transform);
        StretchFull(pbBorderGo.GetComponent<RectTransform>());
        Image pbBorder = pbBorderGo.AddComponent<Image>();
        ApplySlicedSprite(pbBorder, sp.badgeBorder, new Color(0.28f, 0.38f, 0.52f, 0.45f), 1.4f);
        pbBorder.raycastTarget = false;

        HorizontalLayoutGroup pbHlg = priceBadge.AddComponent<HorizontalLayoutGroup>();
        pbHlg.childAlignment = TextAnchor.MiddleCenter;
        pbHlg.spacing = 7f;
        pbHlg.padding = new RectOffset(10, 12, 4, 4);
        pbHlg.childControlWidth = true;
        pbHlg.childControlHeight = true;
        pbHlg.childForceExpandWidth = false;
        pbHlg.childForceExpandHeight = false;

        Image coinImg = CreateFixedIcon("CoinIcon", priceBadge.transform, sp.iconCoin, 22f, Color.white);
        Image lockImg = CreateFixedIcon("LockIcon", priceBadge.transform, sp.iconLock, 19f, new Color(0.62f, 0.70f, 0.80f, 0.95f));
        lockImg.gameObject.SetActive(false);

        Text priceTxt = CreateText("PriceText", priceBadge.transform, uiFont, "25", 19, FontStyle.Bold, TextAnchor.MiddleCenter, new Color(1f, 0.84f, 0.30f, 1f));
        priceTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
        priceTxt.resizeTextForBestFit = true;
        priceTxt.resizeTextMinSize = 14;
        priceTxt.resizeTextMaxSize = 19;
        LayoutElement priceLe = priceTxt.gameObject.AddComponent<LayoutElement>();
        priceLe.minWidth = 28f;
        priceLe.preferredHeight = 30f;

        ShopItemSlotUI slotComp = root.GetComponent<ShopItemSlotUI>();
        slotComp.slotButton = btn;
        slotComp.backgroundImage = bg;
        slotComp.selectionBorder = borderImg;
        slotComp.iconBoxBorder = iconBoxBorderImg;
        slotComp.iconImage = iconImg;
        slotComp.nameText = nameTxt;
        slotComp.subtitleText = subTxt;
        slotComp.priceBadgeBg = pbBg;
        slotComp.coinIconImage = coinImg;
        slotComp.lockIconImage = lockImg;
        slotComp.priceText = priceTxt;

        GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, SlotPrefabPath);
        UnityEngine.Object.DestroyImmediate(root);

        return savedPrefab != null ? savedPrefab.GetComponent<ShopItemSlotUI>() : null;
    }

    // =========================================================================
    // CANVAS CỬA HÀNG CHÍNH (ShopCanvas.prefab)
    // =========================================================================
    private static GameObject BuildShopCanvasHierarchy(Font uiFont, ShopItemSlotUI slotPrefab, UiSpritePack sp)
    {
        GameObject canvasGo = new GameObject("ShopCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(ShopCanvasUI), typeof(ShopUiMotion), typeof(ShopPayOsClient));
        Canvas canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 60;

        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        ShopCanvasUI ui = canvasGo.GetComponent<ShopCanvasUI>();
        ShopUiMotion motion = canvasGo.GetComponent<ShopUiMotion>();
        ShopPayOsClient payOs = canvasGo.GetComponent<ShopPayOsClient>();
        ui.uiMotion = motion;
        ui.payOsClient = payOs;
        ui.itemSlotPrefab = slotPrefab;
        ui.topUpCoinSprite = sp.iconCoin;
        ui.defaultQrSprite = sp.iconQrDemo;
        ui.topUpPackages = TopUpPackage.CreateDefaultPackages();

        // ---------------------------------------------------------------------
        // A. NÚT MỞ SHOP NHANH GÓC DƯỚI TRÁI (Pill Nano phát sáng kèm icon giỏ hàng)
        // ---------------------------------------------------------------------
        GameObject cornerBtnGo = CreateUiChild("CornerShopButton", canvasGo.transform);
        RectTransform cornerRt = cornerBtnGo.GetComponent<RectTransform>();
        cornerRt.anchorMin = new Vector2(0f, 0f);
        cornerRt.anchorMax = new Vector2(0f, 0f);
        cornerRt.pivot = new Vector2(0f, 0f);
        cornerRt.anchoredPosition = new Vector2(390f, 18f);
        cornerRt.sizeDelta = new Vector2(196f, 44f);

        Image cornerBg = cornerBtnGo.AddComponent<Image>();
        ApplySlicedSprite(cornerBg, sp.badgeBg, new Color(0.065f, 0.105f, 0.165f, 0.94f), 1.4f);
        AddSoftShadow(cornerBtnGo, new Vector2(0f, -4f), 0.45f);

        GameObject cornerBorderGo = CreateUiChild("Border", cornerBtnGo.transform);
        StretchFull(cornerBorderGo.GetComponent<RectTransform>());
        Image cornerBorder = cornerBorderGo.AddComponent<Image>();
        ApplySlicedSprite(cornerBorder, sp.badgeBorder, new Color(1f, 0.82f, 0.28f, 0.88f), 1.4f);
        cornerBorder.raycastTarget = false;

        Button cornerBtn = cornerBtnGo.AddComponent<Button>();
        cornerBtn.targetGraphic = cornerBg;
        AttachButtonJuice(cornerBtnGo, 1.045f, 0.96f);

        GameObject cornerContent = CreateUiChild("Content", cornerBtnGo.transform);
        StretchFull(cornerContent.GetComponent<RectTransform>(), 12f, 14f, 4f, 4f);
        HorizontalLayoutGroup cornerHlg = cornerContent.AddComponent<HorizontalLayoutGroup>();
        cornerHlg.childAlignment = TextAnchor.MiddleCenter;
        cornerHlg.spacing = 8f;
        cornerHlg.childControlWidth = true;
        cornerHlg.childControlHeight = true;
        cornerHlg.childForceExpandWidth = false;
        cornerHlg.childForceExpandHeight = false;

        CreateFixedIcon("ShopIcon", cornerContent.transform, sp.iconShopBag, 20f, new Color(1f, 0.86f, 0.34f, 1f));
        Text cornerTxt = CreateText("Label", cornerContent.transform, uiFont, "[Y] CỬA HÀNG", 17, FontStyle.Bold, TextAnchor.MiddleCenter, new Color(1f, 0.91f, 0.52f, 1f));
        cornerTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
        LayoutElement cornerTxtLe = cornerTxt.gameObject.AddComponent<LayoutElement>();
        cornerTxtLe.preferredHeight = 28f;
        AddTextShadow(cornerTxt.gameObject);

        ui.cornerOpenButtonRoot = cornerBtnGo;
        ui.cornerOpenButton = cornerBtn;
        ui.cornerOpenButtonText = cornerTxt;
        cornerBtnGo.SetActive(false);

        // ---------------------------------------------------------------------
        // B. KHUNG CHÍNH CỬA HÀNG (ShopPanelRoot)
        // ---------------------------------------------------------------------
        GameObject panelRoot = CreateUiChild("ShopPanelRoot", canvasGo.transform);
        StretchFull(panelRoot.GetComponent<RectTransform>());
        CanvasGroup panelCg = panelRoot.AddComponent<CanvasGroup>();
        ui.shopPanelRoot = panelRoot;
        motion.rootCanvasGroup = panelCg;

        // Lớp nền tối mờ che phía sau (bấm ra ngoài để đóng)
        GameObject backdrop = CreateUiChild("BackdropOverlay", panelRoot.transform);
        StretchFull(backdrop.GetComponent<RectTransform>());
        Image backdropImg = backdrop.AddComponent<Image>();
        backdropImg.color = new Color(0.015f, 0.030f, 0.055f, 0.78f);
        Button backdropBtn = backdrop.AddComponent<Button>();
        backdropBtn.transition = Selectable.Transition.None;
        ui.backdropCloseButton = backdropBtn;

        // Cửa sổ chính Sci-Fi vát góc ở giữa màn hình
        GameObject window = CreateUiChild("ShopWindow", panelRoot.transform);
        RectTransform winRt = window.GetComponent<RectTransform>();
        winRt.anchorMin = new Vector2(0.5f, 0.5f);
        winRt.anchorMax = new Vector2(0.5f, 0.5f);
        winRt.pivot = new Vector2(0.5f, 0.5f);
        winRt.sizeDelta = new Vector2(1320f, 800f);
        motion.windowRect = winRt;

        Image winBg = window.AddComponent<Image>();
        ApplySlicedSprite(winBg, sp.windowBg, new Color(0.048f, 0.078f, 0.128f, 0.97f), 1.0f);
        AddSoftShadow(window, new Vector2(0f, -12f), 0.65f);

        // Lưới công nghệ Nano mờ phủ bên trong nền cửa sổ
        GameObject gridGo = CreateUiChild("TechGridOverlay", window.transform);
        StretchFull(gridGo.GetComponent<RectTransform>(), 8f, 8f, 8f, 8f);
        Image gridImg = gridGo.AddComponent<Image>();
        gridImg.sprite = sp.scanlineGrid;
        gridImg.type = Image.Type.Tiled;
        gridImg.color = new Color(0.18f, 0.85f, 0.96f, 0.055f);
        gridImg.raycastTarget = false;

        // Lớp ánh sáng dịu phía trên đỉnh cửa sổ
        GameObject winSheenGo = CreateUiChild("TopAmbientGlow", window.transform);
        RectTransform winSheenRt = winSheenGo.GetComponent<RectTransform>();
        winSheenRt.anchorMin = new Vector2(0f, 0.72f);
        winSheenRt.anchorMax = new Vector2(1f, 1f);
        winSheenRt.offsetMin = new Vector2(12f, 0f);
        winSheenRt.offsetMax = new Vector2(-12f, -6f);
        Image winSheenImg = winSheenGo.AddComponent<Image>();
        winSheenImg.sprite = sp.topSheen;
        winSheenImg.color = new Color(0.20f, 0.84f, 0.98f, 0.07f);
        winSheenImg.raycastTarget = false;

        // Khung viền Cyan Sci-Fi có góc khóa kỹ thuật (brackets)
        GameObject winBorderGo = CreateUiChild("WindowBorder", window.transform);
        StretchFull(winBorderGo.GetComponent<RectTransform>());
        Image winBorderImg = winBorderGo.AddComponent<Image>();
        ApplySlicedSprite(winBorderImg, sp.windowBorder, new Color(0.18f, 0.84f, 0.96f, 0.76f), 1.0f);
        winBorderImg.raycastTarget = false;

        // --- HEADER BAR ---
        GameObject header = CreateUiChild("HeaderBar", window.transform);
        RectTransform headerRt = header.GetComponent<RectTransform>();
        headerRt.anchorMin = new Vector2(0f, 1f);
        headerRt.anchorMax = new Vector2(1f, 1f);
        headerRt.pivot = new Vector2(0.5f, 1f);
        headerRt.anchoredPosition = new Vector2(0f, -10f);
        headerRt.sizeDelta = new Vector2(-20f, 96f);

        // Đường kẻ chia phát sáng dưới Header
        GameObject headerDivider = CreateUiChild("HeaderDivider", header.transform);
        RectTransform hdRt = headerDivider.GetComponent<RectTransform>();
        hdRt.anchorMin = new Vector2(0f, 0f);
        hdRt.anchorMax = new Vector2(1f, 0f);
        hdRt.pivot = new Vector2(0.5f, 0f);
        hdRt.anchoredPosition = Vector2.zero;
        hdRt.sizeDelta = new Vector2(-36f, 2f);
        Image hdImg = headerDivider.AddComponent<Image>();
        hdImg.color = new Color(0.18f, 0.84f, 0.96f, 0.28f);
        hdImg.raycastTarget = false;

        // Huy hiệu Icon Cửa Hàng bên trái tiêu đề
        GameObject titleBadge = CreateUiChild("TitleIconBadge", header.transform);
        RectTransform tbRt = titleBadge.GetComponent<RectTransform>();
        tbRt.anchorMin = new Vector2(0f, 0.5f);
        tbRt.anchorMax = new Vector2(0f, 0.5f);
        tbRt.pivot = new Vector2(0f, 0.5f);
        tbRt.anchoredPosition = new Vector2(24f, 2f);
        tbRt.sizeDelta = new Vector2(58f, 58f);
        Image tbBg = titleBadge.AddComponent<Image>();
        ApplySlicedSprite(tbBg, sp.panelBg, new Color(0.08f, 0.16f, 0.26f, 0.96f), 1.4f);
        tbBg.raycastTarget = false;

        GameObject tbBorderGo = CreateUiChild("Border", titleBadge.transform);
        StretchFull(tbBorderGo.GetComponent<RectTransform>());
        Image tbBorder = tbBorderGo.AddComponent<Image>();
        ApplySlicedSprite(tbBorder, sp.panelBorder, new Color(0.18f, 0.86f, 0.98f, 0.85f), 1.4f);
        tbBorder.raycastTarget = false;

        GameObject tbIconGo = CreateUiChild("Icon", titleBadge.transform);
        StretchFull(tbIconGo.GetComponent<RectTransform>(), 12f, 12f, 12f, 12f);
        Image tbIcon = tbIconGo.AddComponent<Image>();
        tbIcon.sprite = sp.iconShopBag;
        tbIcon.preserveAspect = true;
        tbIcon.color = new Color(0.24f, 0.90f, 1f, 1f);
        tbIcon.raycastTarget = false;

        Text titleTxt = CreateText("ShopTitleText", header.transform, uiFont, "CỬA HÀNG NANO", 30, FontStyle.Bold, TextAnchor.MiddleLeft, Color.white);
        RectTransform titleRt = titleTxt.rectTransform;
        titleRt.anchorMin = new Vector2(0f, 0.5f);
        titleRt.anchorMax = new Vector2(0.62f, 1f);
        titleRt.offsetMin = new Vector2(96f, 0f);
        titleRt.offsetMax = new Vector2(0f, -10f);
        AddTextShadow(titleTxt.gameObject);
        ui.shopTitleText = titleTxt;

        Text greetTxt = CreateText("GreetingText", header.transform, uiFont, "Chào người sống sót! Dùng Xu kiếm được từ quái để mua trang bị sinh tồn.", 16, FontStyle.Normal, TextAnchor.MiddleLeft, new Color(0.64f, 0.75f, 0.86f, 1f));
        RectTransform greetRt = greetTxt.rectTransform;
        greetRt.anchorMin = new Vector2(0f, 0f);
        greetRt.anchorMax = new Vector2(0.62f, 0.5f);
        greetRt.offsetMin = new Vector2(96f, 12f);
        greetRt.offsetMax = new Vector2(0f, 2f);
        ui.greetingText = greetTxt;

        // Khung hiển thị Xu dạng Pill Gold nổi bật + Nút (+) Nạp Nhanh
        GameObject coinBadge = CreateUiChild("CoinBadge", header.transform);
        RectTransform coinRt = coinBadge.GetComponent<RectTransform>();
        coinRt.anchorMin = new Vector2(1f, 0.5f);
        coinRt.anchorMax = new Vector2(1f, 0.5f);
        coinRt.pivot = new Vector2(1f, 0.5f);
        coinRt.anchoredPosition = new Vector2(-102f, 2f);
        coinRt.sizeDelta = new Vector2(276f, 52f);
        ui.coinBadgeRect = coinRt;

        Image coinBg = coinBadge.AddComponent<Image>();
        ApplySlicedSprite(coinBg, sp.badgeBg, new Color(0.075f, 0.112f, 0.175f, 0.98f), 1.35f);
        AddSoftShadow(coinBadge, new Vector2(0f, -3f), 0.40f);

        GameObject coinBorderGo = CreateUiChild("Border", coinBadge.transform);
        StretchFull(coinBorderGo.GetComponent<RectTransform>());
        Image coinBorder = coinBorderGo.AddComponent<Image>();
        ApplySlicedSprite(coinBorder, sp.badgeBorder, new Color(1f, 0.82f, 0.28f, 0.88f), 1.35f);
        coinBorder.raycastTarget = false;

        GameObject coinInner = CreateUiChild("Inner", coinBadge.transform);
        StretchFull(coinInner.GetComponent<RectTransform>(), 16f, 54f, 4f, 4f);
        HorizontalLayoutGroup coinHlg = coinInner.AddComponent<HorizontalLayoutGroup>();
        coinHlg.childAlignment = TextAnchor.MiddleCenter;
        coinHlg.spacing = 10f;
        coinHlg.childControlWidth = true;
        coinHlg.childControlHeight = true;
        coinHlg.childForceExpandWidth = false;
        coinHlg.childForceExpandHeight = false;

        CreateFixedIcon("CoinIcon", coinInner.transform, sp.iconCoin, 28f, Color.white);
        Text coinTxt = CreateText("CoinsBalanceText", coinInner.transform, uiFont, "0 XU", 22, FontStyle.Bold, TextAnchor.MiddleCenter, new Color(1f, 0.87f, 0.34f, 1f));
        coinTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
        LayoutElement coinTxtLe = coinTxt.gameObject.AddComponent<LayoutElement>();
        coinTxtLe.preferredHeight = 32f;
        AddTextShadow(coinTxt.gameObject);
        ui.coinsBalanceText = coinTxt;

        // Nút tròn (+) vàng ở góc phải khung Xu để nhảy nhanh sang tab Nạp Xu
        GameObject plusBtnGo = CreateUiChild("QuickTopUpButton", coinBadge.transform);
        RectTransform plusRt = plusBtnGo.GetComponent<RectTransform>();
        plusRt.anchorMin = new Vector2(1f, 0.5f);
        plusRt.anchorMax = new Vector2(1f, 0.5f);
        plusRt.pivot = new Vector2(1f, 0.5f);
        plusRt.anchoredPosition = new Vector2(-8f, 0f);
        plusRt.sizeDelta = new Vector2(36f, 36f);
        Image plusBg = plusBtnGo.AddComponent<Image>();
        ApplySlicedSprite(plusBg, sp.badgeBg, new Color(0.95f, 0.72f, 0.16f, 1f), 1.6f);
        Button plusBtn = plusBtnGo.AddComponent<Button>();
        plusBtn.targetGraphic = plusBg;
        AttachButtonJuice(plusBtnGo, 1.10f, 0.92f);

        GameObject plusIconGo = CreateUiChild("PlusIcon", plusBtnGo.transform);
        StretchFull(plusIconGo.GetComponent<RectTransform>(), 8f, 8f, 8f, 8f);
        Image plusIcon = plusIconGo.AddComponent<Image>();
        plusIcon.sprite = sp.iconPlus;
        plusIcon.preserveAspect = true;
        plusIcon.color = new Color(0.05f, 0.08f, 0.12f, 1f);
        plusIcon.raycastTarget = false;
        ui.quickTopUpButton = plusBtn;

        // Nút Đóng tròn/vát góc chỉ hiện icon X sắc nét
        GameObject closeBtnGo = CreateUiChild("CloseButton", header.transform);
        RectTransform closeRt = closeBtnGo.GetComponent<RectTransform>();
        closeRt.anchorMin = new Vector2(1f, 0.5f);
        closeRt.anchorMax = new Vector2(1f, 0.5f);
        closeRt.pivot = new Vector2(1f, 0.5f);
        closeRt.anchoredPosition = new Vector2(-24f, 2f);
        closeRt.sizeDelta = new Vector2(54f, 52f);
        Image closeBg = closeBtnGo.AddComponent<Image>();
        ApplySlicedSprite(closeBg, sp.buttonBg, new Color(0.84f, 0.22f, 0.28f, 0.96f), 1.25f);
        AddSoftShadow(closeBtnGo, new Vector2(0f, -3f), 0.42f);
        Button closeBtn = closeBtnGo.AddComponent<Button>();
        closeBtn.targetGraphic = closeBg;
        AttachButtonJuice(closeBtnGo, 1.06f, 0.93f);

        GameObject closeIconGo = CreateUiChild("CloseIcon", closeBtnGo.transform);
        StretchFull(closeIconGo.GetComponent<RectTransform>(), 14f, 14f, 14f, 14f);
        Image closeIcon = closeIconGo.AddComponent<Image>();
        closeIcon.sprite = sp.iconClose;
        closeIcon.preserveAspect = true;
        closeIcon.color = Color.white;
        closeIcon.raycastTarget = false;
        ui.closeButton = closeBtn;

        // --- TAB BAR (MUA HÀNG / BÁN ĐỒ) ---
        GameObject tabBar = CreateUiChild("TabBar", window.transform);
        RectTransform tabBarRt = tabBar.GetComponent<RectTransform>();
        tabBarRt.anchorMin = new Vector2(0f, 1f);
        tabBarRt.anchorMax = new Vector2(1f, 1f);
        tabBarRt.pivot = new Vector2(0.5f, 1f);
        tabBarRt.anchoredPosition = new Vector2(0f, -120f);
        tabBarRt.sizeDelta = new Vector2(-60f, 50f);

        Button buyTabBtn = CreateIconTabButton(
            "BuyTabButton", tabBar.transform, uiFont, sp.buttonBg, sp.iconShopBag,
            "MUA HÀNG", 19, ui.activeBuyTabColor, out Image buyTabBg, out Text buyTabTxt);
        RectTransform buyTabRt = buyTabBtn.GetComponent<RectTransform>();
        buyTabRt.anchorMin = new Vector2(0f, 0f);
        buyTabRt.anchorMax = new Vector2(0f, 1f);
        buyTabRt.pivot = new Vector2(0f, 0.5f);
        buyTabRt.anchoredPosition = Vector2.zero;
        buyTabRt.sizeDelta = new Vector2(226f, 0f);
        ui.buyTabButton = buyTabBtn;
        ui.buyTabBg = buyTabBg;
        ui.buyTabText = buyTabTxt;

        Button sellTabBtn = CreateIconTabButton(
            "SellTabButton", tabBar.transform, uiFont, sp.buttonBg, sp.iconSellTag,
            "BÁN ĐỒ", 19, ui.inactiveTabColor, out Image sellTabBg, out Text sellTabTxt);
        RectTransform sellTabRt = sellTabBtn.GetComponent<RectTransform>();
        sellTabRt.anchorMin = new Vector2(0f, 0f);
        sellTabRt.anchorMax = new Vector2(0f, 1f);
        sellTabRt.pivot = new Vector2(0f, 0.5f);
        sellTabRt.anchoredPosition = new Vector2(238f, 0f);
        sellTabRt.sizeDelta = new Vector2(210f, 0f);
        ui.sellTabButton = sellTabBtn;
        ui.sellTabBg = sellTabBg;
        ui.sellTabText = sellTabTxt;

        Button topUpTabBtn = CreateIconTabButton(
            "TopUpTabButton", tabBar.transform, uiFont, sp.buttonBg, sp.iconPlus,
            "NẠP XU", 19, ui.inactiveTabColor, out Image topUpTabBg, out Text topUpTabTxt);
        RectTransform topUpTabRt = topUpTabBtn.GetComponent<RectTransform>();
        topUpTabRt.anchorMin = new Vector2(0f, 0f);
        topUpTabRt.anchorMax = new Vector2(0f, 1f);
        topUpTabRt.pivot = new Vector2(0f, 0.5f);
        topUpTabRt.anchoredPosition = new Vector2(460f, 0f);
        topUpTabRt.sizeDelta = new Vector2(210f, 0f);
        ui.topUpTabButton = topUpTabBtn;
        ui.topUpTabBg = topUpTabBg;
        ui.topUpTabText = topUpTabTxt;

        // Gợi ý phím tắt nhỏ góc phải thanh Tab
        Text hintTxt = CreateText("HotkeyHint", tabBar.transform, uiFont, "Hỗ trợ VietQR (CasID / payOS)  •  [ESC] Đóng", 15, FontStyle.Normal, TextAnchor.MiddleRight, new Color(0.52f, 0.62f, 0.74f, 0.85f));
        RectTransform hintRt = hintTxt.rectTransform;
        hintRt.anchorMin = new Vector2(0.58f, 0f);
        hintRt.anchorMax = new Vector2(1f, 1f);
        hintRt.offsetMin = Vector2.zero;
        hintRt.offsetMax = Vector2.zero;

        // --- BODY AREA ---
        GameObject body = CreateUiChild("BodyArea", window.transform);
        RectTransform bodyRt = body.GetComponent<RectTransform>();
        bodyRt.anchorMin = new Vector2(0f, 0f);
        bodyRt.anchorMax = new Vector2(1f, 1f);
        bodyRt.offsetMin = new Vector2(30f, 26f);
        bodyRt.offsetMax = new Vector2(-30f, -184f);

        // Cột Trái (Danh mục + ScrollView)
        GameObject leftCol = CreateUiChild("LeftColumn", body.transform);
        RectTransform leftRt = leftCol.GetComponent<RectTransform>();
        leftRt.anchorMin = new Vector2(0f, 0f);
        leftRt.anchorMax = new Vector2(0.60f, 1f);
        leftRt.offsetMin = Vector2.zero;
        leftRt.offsetMax = new Vector2(-14f, 0f);

        // Thanh lọc danh mục dạng Pill
        GameObject catBar = CreateUiChild("CategoryBar", leftCol.transform);
        RectTransform catBarRt = catBar.GetComponent<RectTransform>();
        catBarRt.anchorMin = new Vector2(0f, 1f);
        catBarRt.anchorMax = new Vector2(1f, 1f);
        catBarRt.pivot = new Vector2(0.5f, 1f);
        catBarRt.sizeDelta = new Vector2(0f, 40f);
        HorizontalLayoutGroup catHlg = catBar.AddComponent<HorizontalLayoutGroup>();
        catHlg.spacing = 10f;
        catHlg.childControlWidth = true;
        catHlg.childControlHeight = true;
        catHlg.childForceExpandWidth = true;
        catHlg.childForceExpandHeight = true;

        string[] filterNames = { "Tất Cả", "Hồi Phục", "Vũ Khí / C.Cụ", "Nguyên Liệu" };
        ui.categoryBarRoot = catBar;
        ui.categoryButtons = new Button[filterNames.Length];
        ui.categoryButtonBgs = new Image[filterNames.Length];
        ui.categoryButtonTexts = new Text[filterNames.Length];
        for (int i = 0; i < filterNames.Length; i++)
        {
            bool active = i == 0;
            Color bgCol = active ? ui.activeFilterColor : ui.inactiveFilterColor;
            Color txtCol = active ? ui.activeFilterTextColor : ui.inactiveFilterTextColor;
            Button fBtn = CreatePillFilterButton("Filter_" + i, catBar.transform, uiFont, sp.badgeBg, filterNames[i], 16, bgCol, txtCol, out Image fBg, out Text fTxt);
            ui.categoryButtons[i] = fBtn;
            ui.categoryButtonBgs[i] = fBg;
            ui.categoryButtonTexts[i] = fTxt;
        }

        // ScrollView danh sách vật phẩm
        GameObject scrollGo = CreateUiChild("ItemScrollView", leftCol.transform);
        RectTransform scrollRt = scrollGo.GetComponent<RectTransform>();
        scrollRt.anchorMin = new Vector2(0f, 0f);
        scrollRt.anchorMax = new Vector2(1f, 1f);
        scrollRt.offsetMin = Vector2.zero;
        scrollRt.offsetMax = new Vector2(0f, -52f);
        Image scrollBg = scrollGo.AddComponent<Image>();
        ApplySlicedSprite(scrollBg, sp.panelBg, new Color(0.032f, 0.052f, 0.088f, 0.92f), 1.1f);

        GameObject scrollBorderGo = CreateUiChild("Border", scrollGo.transform);
        StretchFull(scrollBorderGo.GetComponent<RectTransform>());
        Image scrollBorder = scrollBorderGo.AddComponent<Image>();
        ApplySlicedSprite(scrollBorder, sp.panelBorder, new Color(0.20f, 0.34f, 0.48f, 0.48f), 1.1f);
        scrollBorder.raycastTarget = false;

        ScrollRect scrollRect = scrollGo.AddComponent<ScrollRect>();
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.scrollSensitivity = 36f;
        scrollRect.movementType = ScrollRect.MovementType.Clamped;

        GameObject viewport = CreateUiChild("Viewport", scrollGo.transform);
        RectTransform vpRt = viewport.GetComponent<RectTransform>();
        StretchFull(vpRt, 10f, 26f, 10f, 10f);
        viewport.AddComponent<RectMask2D>();
        Image vpImg = viewport.AddComponent<Image>();
        vpImg.color = new Color(0f, 0f, 0f, 0f);
        scrollRect.viewport = vpRt;

        GameObject content = CreateUiChild("Content", viewport.transform);
        RectTransform contentRt = content.GetComponent<RectTransform>();
        contentRt.anchorMin = new Vector2(0f, 1f);
        contentRt.anchorMax = new Vector2(1f, 1f);
        contentRt.pivot = new Vector2(0.5f, 1f);
        contentRt.anchoredPosition = Vector2.zero;
        contentRt.sizeDelta = new Vector2(0f, 0f);
        VerticalLayoutGroup vlg = content.AddComponent<VerticalLayoutGroup>();
        vlg.spacing = 10f;
        vlg.padding = new RectOffset(4, 4, 4, 8);
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;
        ContentSizeFitter csf = content.AddComponent<ContentSizeFitter>();
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scrollRect.content = contentRt;
        ui.slotsContainer = content.transform;

        // Thanh cuộn dọc bo tròn thanh mảnh
        GameObject sbGo = CreateUiChild("ScrollbarVertical", scrollGo.transform);
        RectTransform sbRt = sbGo.GetComponent<RectTransform>();
        sbRt.anchorMin = new Vector2(1f, 0f);
        sbRt.anchorMax = new Vector2(1f, 1f);
        sbRt.pivot = new Vector2(1f, 0.5f);
        sbRt.offsetMin = new Vector2(-18f, 12f);
        sbRt.offsetMax = new Vector2(-8f, -12f);
        Image sbTrack = sbGo.AddComponent<Image>();
        ApplySlicedSprite(sbTrack, sp.badgeBg, new Color(0.08f, 0.12f, 0.18f, 0.85f), 2.5f);
        Scrollbar sb = sbGo.AddComponent<Scrollbar>();
        sb.direction = Scrollbar.Direction.BottomToTop;

        GameObject slideArea = CreateUiChild("SlidingArea", sbGo.transform);
        StretchFull(slideArea.GetComponent<RectTransform>());
        GameObject handle = CreateUiChild("Handle", slideArea.transform);
        StretchFull(handle.GetComponent<RectTransform>());
        Image handleImg = handle.AddComponent<Image>();
        ApplySlicedSprite(handleImg, sp.badgeBg, new Color(0.24f, 0.64f, 0.82f, 0.88f), 2.5f);
        sb.handleRect = handle.GetComponent<RectTransform>();
        sb.targetGraphic = handleImg;
        scrollRect.verticalScrollbar = sb;
        scrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport;

        // Thông báo danh sách trống
        GameObject emptyNotice = CreateUiChild("EmptyListNotice", scrollGo.transform);
        StretchFull(emptyNotice.GetComponent<RectTransform>(), 28f, 28f, 28f, 28f);
        Text emptyTxt = CreateText("EmptyListText", emptyNotice.transform, uiFont, "Chưa có vật phẩm nào.", 20, FontStyle.Normal, TextAnchor.MiddleCenter, new Color(0.64f, 0.73f, 0.82f, 1f));
        StretchFull(emptyTxt.rectTransform);
        emptyNotice.SetActive(false);
        ui.emptyListNotice = emptyNotice;
        ui.emptyListText = emptyTxt;

        // ---------------------------------------------------------------------
        // Cột Phải (Detail Panel Sci-Fi có hào quang + 3 pill tags + Description Card)
        // ---------------------------------------------------------------------
        GameObject rightCol = CreateUiChild("DetailPanel", body.transform);
        RectTransform rightRt = rightCol.GetComponent<RectTransform>();
        rightRt.anchorMin = new Vector2(0.60f, 0f);
        rightRt.anchorMax = new Vector2(1f, 1f);
        rightRt.offsetMin = new Vector2(14f, 0f);
        rightRt.offsetMax = Vector2.zero;
        Image rightBg = rightCol.AddComponent<Image>();
        ApplySlicedSprite(rightBg, sp.panelBg, new Color(0.068f, 0.105f, 0.168f, 0.96f), 1.0f);
        AddSoftShadow(rightCol, new Vector2(0f, -6f), 0.42f);

        GameObject rightSheenGo = CreateUiChild("TopSheen", rightCol.transform);
        RectTransform rightSheenRt = rightSheenGo.GetComponent<RectTransform>();
        rightSheenRt.anchorMin = new Vector2(0f, 0.60f);
        rightSheenRt.anchorMax = new Vector2(1f, 1f);
        rightSheenRt.offsetMin = new Vector2(4f, 0f);
        rightSheenRt.offsetMax = new Vector2(-4f, -4f);
        Image rightSheen = rightSheenGo.AddComponent<Image>();
        rightSheen.sprite = sp.topSheen;
        rightSheen.color = new Color(0.24f, 0.86f, 0.98f, 0.08f);
        rightSheen.raycastTarget = false;

        GameObject rightBorderGo = CreateUiChild("Border", rightCol.transform);
        StretchFull(rightBorderGo.GetComponent<RectTransform>());
        Image rightBorder = rightBorderGo.AddComponent<Image>();
        ApplySlicedSprite(rightBorder, sp.panelBorder, new Color(0.18f, 0.84f, 0.96f, 0.58f), 1.0f);
        rightBorder.raycastTarget = false;

        GameObject detailContent = CreateUiChild("DetailContent", rightCol.transform);
        StretchFull(detailContent.GetComponent<RectTransform>(), 24f, 24f, 24f, 24f);
        ui.detailContentRoot = detailContent;

        // Hào quang thở nhẹ sau bệ Icon
        GameObject dGlowGo = CreateUiChild("DetailIconGlow", detailContent.transform);
        RectTransform dGlowRt = dGlowGo.GetComponent<RectTransform>();
        dGlowRt.anchorMin = new Vector2(0.5f, 1f);
        dGlowRt.anchorMax = new Vector2(0.5f, 1f);
        dGlowRt.pivot = new Vector2(0.5f, 0.5f);
        dGlowRt.anchoredPosition = new Vector2(0f, -92f);
        dGlowRt.sizeDelta = new Vector2(240f, 240f);
        Image dGlowImg = dGlowGo.AddComponent<Image>();
        dGlowImg.sprite = sp.radialGlow;
        dGlowImg.color = new Color(0.18f, 0.88f, 0.56f, 0.24f);
        dGlowImg.raycastTarget = false;
        ui.detailIconGlow = dGlowImg;
        motion.detailGlowImage = dGlowImg;

        // Khung bệ Icon trung tâm
        GameObject dIconBox = CreateUiChild("DetailIconBox", detailContent.transform);
        RectTransform dIconBoxRt = dIconBox.GetComponent<RectTransform>();
        dIconBoxRt.anchorMin = new Vector2(0.5f, 1f);
        dIconBoxRt.anchorMax = new Vector2(0.5f, 1f);
        dIconBoxRt.pivot = new Vector2(0.5f, 0.5f);
        dIconBoxRt.anchoredPosition = new Vector2(0f, -92f);
        dIconBoxRt.sizeDelta = new Vector2(164f, 164f);
        ui.detailIconBoxRect = dIconBoxRt;

        Image dIconBoxBg = dIconBox.AddComponent<Image>();
        ApplySlicedSprite(dIconBoxBg, sp.panelBg, new Color(0.042f, 0.068f, 0.112f, 0.98f), 1.0f);
        AddSoftShadow(dIconBox, new Vector2(0f, -6f), 0.45f);

        GameObject dIconSheen = CreateUiChild("Sheen", dIconBox.transform);
        RectTransform dIconSheenRt = dIconSheen.GetComponent<RectTransform>();
        dIconSheenRt.anchorMin = new Vector2(0f, 0.45f);
        dIconSheenRt.anchorMax = new Vector2(1f, 1f);
        dIconSheenRt.offsetMin = new Vector2(3f, 0f);
        dIconSheenRt.offsetMax = new Vector2(-3f, -3f);
        Image dIconSheenImg = dIconSheen.AddComponent<Image>();
        dIconSheenImg.sprite = sp.topSheen;
        dIconSheenImg.color = new Color(1f, 1f, 1f, 0.09f);
        dIconSheenImg.raycastTarget = false;

        GameObject dIconBorderGo = CreateUiChild("Border", dIconBox.transform);
        StretchFull(dIconBorderGo.GetComponent<RectTransform>());
        Image dIconBorder = dIconBorderGo.AddComponent<Image>();
        ApplySlicedSprite(dIconBorder, sp.panelBorder, new Color(0.18f, 0.88f, 0.56f, 0.85f), 1.0f);
        dIconBorder.raycastTarget = false;
        ui.detailIconBoxBorder = dIconBorder;

        GameObject dIconGo = CreateUiChild("DetailIconImage", dIconBox.transform);
        StretchFull(dIconGo.GetComponent<RectTransform>(), 16f, 16f, 16f, 16f);
        Image dIconImg = dIconGo.AddComponent<Image>();
        dIconImg.preserveAspect = true;
        dIconImg.raycastTarget = false;
        ui.detailIconImage = dIconImg;

        // Tên vật phẩm
        Text dName = CreateText("DetailNameText", detailContent.transform, uiFont, "Ống Tiêm Sinh Lực", 25, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
        RectTransform dNameRt = dName.rectTransform;
        dNameRt.anchorMin = new Vector2(0f, 1f);
        dNameRt.anchorMax = new Vector2(1f, 1f);
        dNameRt.pivot = new Vector2(0.5f, 1f);
        dNameRt.anchoredPosition = new Vector2(0f, -186f);
        dNameRt.sizeDelta = new Vector2(0f, 36f);
        AddTextShadow(dName.gameObject);
        ui.detailNameText = dName;

        // 3 Pill Tags thông số (Danh mục / Đang có / Tồn kho)
        GameObject tagsRow = CreateUiChild("DetailTagsRow", detailContent.transform);
        RectTransform tagsRt = tagsRow.GetComponent<RectTransform>();
        tagsRt.anchorMin = new Vector2(0f, 1f);
        tagsRt.anchorMax = new Vector2(1f, 1f);
        tagsRt.pivot = new Vector2(0.5f, 1f);
        tagsRt.anchoredPosition = new Vector2(0f, -228f);
        tagsRt.sizeDelta = new Vector2(0f, 32f);
        HorizontalLayoutGroup tagsHlg = tagsRow.AddComponent<HorizontalLayoutGroup>();
        tagsHlg.spacing = 8f;
        tagsHlg.childAlignment = TextAnchor.MiddleCenter;
        tagsHlg.childControlWidth = true;
        tagsHlg.childControlHeight = true;
        tagsHlg.childForceExpandWidth = true;
        tagsHlg.childForceExpandHeight = true;

        ui.detailCategoryTagText = CreateInfoPill("TagCategory", tagsRow.transform, uiFont, sp.badgeBg, "Hồi Phục", new Color(0.10f, 0.18f, 0.28f, 0.95f), new Color(0.45f, 0.92f, 1f, 1f));
        ui.detailOwnedTagText = CreateInfoPill("TagOwned", tagsRow.transform, uiFont, sp.badgeBg, "Đang có: 0", new Color(0.10f, 0.15f, 0.24f, 0.95f), new Color(0.84f, 0.90f, 0.97f, 1f));
        ui.detailStockTagText = CreateInfoPill("TagStock", tagsRow.transform, uiFont, sp.badgeBg, "Kho: Vô hạn", new Color(0.10f, 0.15f, 0.24f, 0.95f), new Color(1f, 0.87f, 0.42f, 1f));

        // Khung mô tả chi tiết (Recessed card)
        GameObject descBox = CreateUiChild("DescriptionBox", detailContent.transform);
        RectTransform descBoxRt = descBox.GetComponent<RectTransform>();
        descBoxRt.anchorMin = new Vector2(0f, 0f);
        descBoxRt.anchorMax = new Vector2(1f, 1f);
        descBoxRt.offsetMin = new Vector2(0f, 84f);
        descBoxRt.offsetMax = new Vector2(0f, -274f);
        Image descBoxBg = descBox.AddComponent<Image>();
        ApplySlicedSprite(descBoxBg, sp.panelBg, new Color(0.038f, 0.062f, 0.104f, 0.90f), 1.25f);
        descBoxBg.raycastTarget = false;

        GameObject descBorderGo = CreateUiChild("Border", descBox.transform);
        StretchFull(descBorderGo.GetComponent<RectTransform>());
        Image descBorder = descBorderGo.AddComponent<Image>();
        ApplySlicedSprite(descBorder, sp.panelBorder, new Color(0.24f, 0.36f, 0.50f, 0.40f), 1.25f);
        descBorder.raycastTarget = false;

        Text dDesc = CreateText("DetailDescText", descBox.transform, uiFont, "Hồi phục ngay +30 HP cho nhân vật khi sử dụng (Phím tắt nhanh: H).", 19, FontStyle.Normal, TextAnchor.UpperLeft, new Color(0.88f, 0.93f, 0.98f, 1f));
        dDesc.lineSpacing = 1.22f;
        StretchFull(dDesc.rectTransform, 16f, 16f, 14f, 14f);
        ui.detailDescText = dDesc;

        // Nút Hành Động Chính (MUA NGAY / BÁN 1 CÁI) có icon đồng xu & hiệu ứng nhún/rung
        GameObject actionBtnGo = CreateUiChild("DetailActionButton", detailContent.transform);
        RectTransform actionRt = actionBtnGo.GetComponent<RectTransform>();
        actionRt.anchorMin = new Vector2(0f, 0f);
        actionRt.anchorMax = new Vector2(1f, 0f);
        actionRt.pivot = new Vector2(0.5f, 0f);
        actionRt.anchoredPosition = Vector2.zero;
        actionRt.sizeDelta = new Vector2(0f, 66f);

        Image actionBg = actionBtnGo.AddComponent<Image>();
        ApplySlicedSprite(actionBg, sp.buttonBg, ui.buyActionEnabledColor, 1.15f);
        AddSoftShadow(actionBtnGo, new Vector2(0f, -5f), 0.50f);

        GameObject actionSheenGo = CreateUiChild("Sheen", actionBtnGo.transform);
        RectTransform actionSheenRt = actionSheenGo.GetComponent<RectTransform>();
        actionSheenRt.anchorMin = new Vector2(0f, 0.45f);
        actionSheenRt.anchorMax = new Vector2(1f, 1f);
        actionSheenRt.offsetMin = new Vector2(4f, 0f);
        actionSheenRt.offsetMax = new Vector2(-4f, -2f);
        Image actionSheen = actionSheenGo.AddComponent<Image>();
        actionSheen.sprite = sp.topSheen;
        actionSheen.color = new Color(1f, 1f, 1f, 0.16f);
        actionSheen.raycastTarget = false;

        Button actionBtn = actionBtnGo.AddComponent<Button>();
        actionBtn.targetGraphic = actionBg;
        AttachButtonJuice(actionBtnGo, 1.03f, 0.96f);

        GameObject actionRow = CreateUiChild("ContentRow", actionBtnGo.transform);
        StretchFull(actionRow.GetComponent<RectTransform>(), 16f, 16f, 6f, 6f);
        HorizontalLayoutGroup actionHlg = actionRow.AddComponent<HorizontalLayoutGroup>();
        actionHlg.childAlignment = TextAnchor.MiddleCenter;
        actionHlg.spacing = 10f;
        actionHlg.childControlWidth = true;
        actionHlg.childControlHeight = true;
        actionHlg.childForceExpandWidth = false;
        actionHlg.childForceExpandHeight = false;

        Image actionCoinIcon = CreateFixedIcon("ActionCoinIcon", actionRow.transform, sp.iconCoin, 26f, Color.white);
        Image actionLockIcon = CreateFixedIcon("ActionLockIcon", actionRow.transform, sp.iconLock, 22f, new Color(0.85f, 0.90f, 0.95f, 1f));
        actionLockIcon.gameObject.SetActive(false);

        Text actionTxt = CreateText("ActionLabel", actionRow.transform, uiFont, "MUA NGAY  •  25 XU", 21, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
        actionTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
        LayoutElement actionTxtLe = actionTxt.gameObject.AddComponent<LayoutElement>();
        actionTxtLe.preferredHeight = 32f;
        AddTextShadow(actionTxt.gameObject);

        ui.detailActionButton = actionBtn;
        ui.detailActionBg = actionBg;
        ui.detailActionCoinIcon = actionCoinIcon;
        ui.detailActionLockIcon = actionLockIcon;
        ui.detailActionText = actionTxt;

        // ---------------------------------------------------------------------
        // C. POPUP THANH TOÁN NẠP XU QUA CASID / PAYOS (VIETQR + AUTO POLLING)
        // ---------------------------------------------------------------------
        BuildTopUpCheckoutModal(window.transform, uiFont, sp, ui);

        // ---------------------------------------------------------------------
        // D. TOAST THÔNG BÁO NỔI NGAY TRONG CỬA SỔ SHOP (Mua/Bán/Nạp thành công hoặc Lỗi)
        // ---------------------------------------------------------------------
        GameObject toastGo = CreateUiChild("ShopToastBanner", window.transform);
        RectTransform toastRt = toastGo.GetComponent<RectTransform>();
        toastRt.anchorMin = new Vector2(0.5f, 0f);
        toastRt.anchorMax = new Vector2(0.5f, 0f);
        toastRt.pivot = new Vector2(0.5f, 0f);
        toastRt.anchoredPosition = new Vector2(0f, 16f);
        toastRt.sizeDelta = new Vector2(560f, 44f);
        CanvasGroup toastCg = toastGo.AddComponent<CanvasGroup>();
        toastCg.alpha = 0f;
        toastCg.blocksRaycasts = false;

        Image toastBg = toastGo.AddComponent<Image>();
        ApplySlicedSprite(toastBg, sp.badgeBg, new Color(0.08f, 0.56f, 0.36f, 0.96f), 1.4f);
        toastBg.raycastTarget = false;
        AddSoftShadow(toastGo, new Vector2(0f, -4f), 0.50f);

        GameObject toastBorderGo = CreateUiChild("Border", toastGo.transform);
        StretchFull(toastBorderGo.GetComponent<RectTransform>());
        Image toastBorder = toastBorderGo.AddComponent<Image>();
        ApplySlicedSprite(toastBorder, sp.badgeBorder, new Color(1f, 1f, 1f, 0.35f), 1.4f);
        toastBorder.raycastTarget = false;

        Text toastTxt = CreateText("ToastText", toastGo.transform, uiFont, "ĐÃ MUA THÀNH CÔNG!", 17, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
        StretchFull(toastTxt.rectTransform, 18f, 18f, 4f, 4f);
        AddTextShadow(toastTxt.gameObject);

        toastGo.SetActive(false);
        motion.toastCanvasGroup = toastCg;
        motion.toastBackground = toastBg;
        motion.toastLabel = toastTxt;

        return canvasGo;
    }

    private static void BuildTopUpCheckoutModal(Transform windowParent, Font uiFont, UiSpritePack sp, ShopCanvasUI ui)
    {
        GameObject modalRoot = CreateUiChild("TopUpCheckoutModal", windowParent);
        StretchFull(modalRoot.GetComponent<RectTransform>());
        ui.topUpModalRoot = modalRoot;

        // Lớp che mờ phía sau popup
        GameObject modalBackdrop = CreateUiChild("ModalBackdrop", modalRoot.transform);
        StretchFull(modalBackdrop.GetComponent<RectTransform>());
        Image mbImg = modalBackdrop.AddComponent<Image>();
        mbImg.color = new Color(0.01f, 0.02f, 0.045f, 0.82f);
        Button mbBtn = modalBackdrop.AddComponent<Button>();
        mbBtn.transition = Selectable.Transition.None;
        ui.topUpModalBackdropButton = mbBtn;

        // Hộp thoại thanh toán chính ở giữa
        GameObject card = CreateUiChild("CheckoutCard", modalRoot.transform);
        RectTransform cardRt = card.GetComponent<RectTransform>();
        cardRt.anchorMin = new Vector2(0.5f, 0.5f);
        cardRt.anchorMax = new Vector2(0.5f, 0.5f);
        cardRt.pivot = new Vector2(0.5f, 0.5f);
        cardRt.sizeDelta = new Vector2(760f, 520f);
        Image cardBg = card.AddComponent<Image>();
        ApplySlicedSprite(cardBg, sp.windowBg, new Color(0.055f, 0.090f, 0.148f, 0.99f), 1.0f);
        AddSoftShadow(card, new Vector2(0f, -12f), 0.70f);

        GameObject cardBorderGo = CreateUiChild("Border", card.transform);
        StretchFull(cardBorderGo.GetComponent<RectTransform>());
        Image cardBorder = cardBorderGo.AddComponent<Image>();
        ApplySlicedSprite(cardBorder, sp.windowBorder, new Color(1f, 0.82f, 0.28f, 0.88f), 1.0f);
        cardBorder.raycastTarget = false;

        // Tiêu đề Popup
        Text mTitle = CreateText("ModalTitle", card.transform, uiFont, "THANH TOÁN NẠP XU  •  CASID / PAYOS", 24, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(1f, 0.88f, 0.36f, 1f));
        RectTransform mTitleRt = mTitle.rectTransform;
        mTitleRt.anchorMin = new Vector2(0f, 1f);
        mTitleRt.anchorMax = new Vector2(1f, 1f);
        mTitleRt.pivot = new Vector2(0.5f, 1f);
        mTitleRt.anchoredPosition = new Vector2(0f, -18f);
        mTitleRt.sizeDelta = new Vector2(-60f, 38f);
        AddTextShadow(mTitle.gameObject);

        // Thanh chọn phương thức thanh toán
        GameObject methodBar = CreateUiChild("PaymentMethodsBar", card.transform);
        RectTransform mbRt = methodBar.GetComponent<RectTransform>();
        mbRt.anchorMin = new Vector2(0f, 1f);
        mbRt.anchorMax = new Vector2(1f, 1f);
        mbRt.pivot = new Vector2(0.5f, 1f);
        mbRt.anchoredPosition = new Vector2(0f, -66f);
        mbRt.sizeDelta = new Vector2(-60f, 38f);
        HorizontalLayoutGroup mHlg = methodBar.AddComponent<HorizontalLayoutGroup>();
        mHlg.spacing = 10f;
        mHlg.childControlWidth = true;
        mHlg.childControlHeight = true;
        mHlg.childForceExpandWidth = true;
        mHlg.childForceExpandHeight = true;

        string[] methodLabels = { "Thanh toán VietQR • payOS" };
        ui.topUpMethodButtons = new Button[methodLabels.Length];
        ui.topUpMethodBgs = new Image[methodLabels.Length];
        ui.topUpMethodTexts = new Text[methodLabels.Length];
        for (int i = 0; i < methodLabels.Length; i++)
        {
            bool active = i == 0;
            Button mBtn = CreatePillFilterButton(
                "Method_" + i, methodBar.transform, uiFont, sp.badgeBg, methodLabels[i], 15,
                active ? ui.activeFilterColor : ui.inactiveFilterColor,
                active ? ui.activeFilterTextColor : ui.inactiveFilterTextColor,
                out Image mBg, out Text mTxt);
            ui.topUpMethodButtons[i] = mBtn;
            ui.topUpMethodBgs[i] = mBg;
            ui.topUpMethodTexts[i] = mTxt;
        }

        // Khung mã VietQR bên trái
        GameObject qrFrame = CreateUiChild("QrFrame", card.transform);
        RectTransform qrFrameRt = qrFrame.GetComponent<RectTransform>();
        qrFrameRt.anchorMin = new Vector2(0f, 0.5f);
        qrFrameRt.anchorMax = new Vector2(0f, 0.5f);
        qrFrameRt.pivot = new Vector2(0f, 0.5f);
        qrFrameRt.anchoredPosition = new Vector2(32f, -12f);
        qrFrameRt.sizeDelta = new Vector2(236f, 236f);
        Image qrFrameBg = qrFrame.AddComponent<Image>();
        ApplySlicedSprite(qrFrameBg, sp.panelBg, new Color(0.96f, 0.98f, 1f, 1f), 1.1f);
        AddSoftShadow(qrFrame, new Vector2(0f, -6f), 0.45f);

        GameObject qrImgGo = CreateUiChild("QrImage", qrFrame.transform);
        StretchFull(qrImgGo.GetComponent<RectTransform>(), 8f, 8f, 8f, 8f);
        Image qrImg = qrImgGo.AddComponent<Image>();
        qrImg.sprite = sp.iconQrDemo;
        qrImg.preserveAspect = true;
        qrImg.raycastTarget = false;
        ui.topUpQrImage = qrImg;

        // Cột thông tin đơn hàng bên phải QR
        GameObject infoBox = CreateUiChild("OrderInfoBox", card.transform);
        RectTransform infoRt = infoBox.GetComponent<RectTransform>();
        infoRt.anchorMin = new Vector2(0f, 0.5f);
        infoRt.anchorMax = new Vector2(1f, 0.5f);
        infoRt.pivot = new Vector2(0.5f, 0.5f);
        infoRt.offsetMin = new Vector2(290f, -130f);
        infoRt.offsetMax = new Vector2(-32f, 106f);
        Image infoBg = infoBox.AddComponent<Image>();
        ApplySlicedSprite(infoBg, sp.panelBg, new Color(0.036f, 0.060f, 0.102f, 0.94f), 1.2f);
        infoBg.raycastTarget = false;

        GameObject infoBorderGo = CreateUiChild("Border", infoBox.transform);
        StretchFull(infoBorderGo.GetComponent<RectTransform>());
        Image infoBorder = infoBorderGo.AddComponent<Image>();
        ApplySlicedSprite(infoBorder, sp.panelBorder, new Color(0.22f, 0.36f, 0.52f, 0.55f), 1.2f);
        infoBorder.raycastTarget = false;

        Text pkgTxt = CreateText("PackageText", infoBox.transform, uiFont, "Gói Chiến Binh (+600 XU)", 22, FontStyle.Bold, TextAnchor.MiddleLeft, Color.white);
        RectTransform pkgRt = pkgTxt.rectTransform;
        pkgRt.anchorMin = new Vector2(0f, 1f);
        pkgRt.anchorMax = new Vector2(1f, 1f);
        pkgRt.pivot = new Vector2(0.5f, 1f);
        pkgRt.anchoredPosition = new Vector2(0f, -16f);
        pkgRt.sizeDelta = new Vector2(-32f, 34f);
        ui.topUpModalPackageText = pkgTxt;

        Text amtTxt = CreateText("AmountText", infoBox.transform, uiFont, "Số tiền: 50.000 đ", 20, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(1f, 0.86f, 0.32f, 1f));
        RectTransform amtRt = amtTxt.rectTransform;
        amtRt.anchorMin = new Vector2(0f, 1f);
        amtRt.anchorMax = new Vector2(1f, 1f);
        amtRt.pivot = new Vector2(0.5f, 1f);
        amtRt.anchoredPosition = new Vector2(0f, -54f);
        amtRt.sizeDelta = new Vector2(-32f, 30f);
        ui.topUpModalAmountText = amtTxt;

        Text txTxt = CreateText("TxCodeText", infoBox.transform, uiFont, "Mã GD: PAYOS-123456", 16, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(0.32f, 0.88f, 1f, 1f));
        RectTransform txRt = txTxt.rectTransform;
        txRt.anchorMin = new Vector2(0f, 1f);
        txRt.anchorMax = new Vector2(1f, 1f);
        txRt.pivot = new Vector2(0.5f, 1f);
        txRt.anchoredPosition = new Vector2(0f, -88f);
        txRt.sizeDelta = new Vector2(-32f, 26f);
        ui.topUpModalTxCodeText = txTxt;

        Text hintTxt = CreateText("HintText", infoBox.transform, uiFont, "Quét mã VietQR để hoàn tất thanh toán...", 15, FontStyle.Normal, TextAnchor.UpperLeft, new Color(0.76f, 0.84f, 0.92f, 1f));
        hintTxt.lineSpacing = 1.22f;
        StretchFull(hintTxt.rectTransform, 16f, 16f, 14f, 122f);
        ui.topUpModalHintText = hintTxt;

        // Hàng nút hành động dưới đáy Popup
        GameObject btnRow = CreateUiChild("ModalButtonsRow", card.transform);
        RectTransform btnRowRt = btnRow.GetComponent<RectTransform>();
        btnRowRt.anchorMin = new Vector2(0f, 0f);
        btnRowRt.anchorMax = new Vector2(1f, 0f);
        btnRowRt.pivot = new Vector2(0.5f, 0f);
        btnRowRt.anchoredPosition = new Vector2(0f, 24f);
        btnRowRt.sizeDelta = new Vector2(-64f, 54f);
        HorizontalLayoutGroup btnHlg = btnRow.AddComponent<HorizontalLayoutGroup>();
        btnHlg.spacing = 12f;
        btnHlg.childControlWidth = true;
        btnHlg.childControlHeight = true;
        btnHlg.childForceExpandWidth = true;
        btnHlg.childForceExpandHeight = true;

        Button cancelBtn = CreateSimpleModalButton("CancelButton", btnRow.transform, uiFont, sp.buttonBg, "HỦY", 17, new Color(0.20f, 0.25f, 0.34f, 1f), out _, out _);
        LayoutElement cancelLe = cancelBtn.gameObject.AddComponent<LayoutElement>();
        cancelLe.flexibleWidth = 0.65f;
        ui.topUpModalCancelButton = cancelBtn;

        Button openWebBtn = CreateSimpleModalButton("OpenPayOsWebButton", btnRow.transform, uiFont, sp.buttonBg, "MỞ TRANG PAYOS", 17, new Color(0.10f, 0.62f, 0.84f, 1f), out _, out _);
        LayoutElement webLe = openWebBtn.gameObject.AddComponent<LayoutElement>();
        webLe.flexibleWidth = 1.0f;
        openWebBtn.gameObject.SetActive(false);
        ui.topUpOpenCheckoutUrlButton = openWebBtn;

        Button confirmBtn = CreateSimpleModalButton("ConfirmPaymentButton", btnRow.transform, uiFont, sp.buttonBg, "XÁC NHẬN THANH TOÁN", 18, ui.buyActionEnabledColor, out Image confirmBg, out Text confirmTxt);
        LayoutElement confirmLe = confirmBtn.gameObject.AddComponent<LayoutElement>();
        confirmLe.flexibleWidth = 1.55f;
        ui.topUpModalConfirmButton = confirmBtn;
        ui.topUpModalConfirmBg = confirmBg;
        ui.topUpModalConfirmText = confirmTxt;

        modalRoot.SetActive(false);
    }

    private static Button CreateSimpleModalButton(
        string name, Transform parent, Font font, Sprite bgSprite, string label,
        int fontSize, Color bgColor, out Image bgImg, out Text labelTxt)
    {
        GameObject go = CreateUiChild(name, parent);
        bgImg = go.AddComponent<Image>();
        ApplySlicedSprite(bgImg, bgSprite, bgColor, 1.2f);
        AddSoftShadow(go, new Vector2(0f, -3f), 0.40f);
        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = bgImg;
        AttachButtonJuice(go, 1.03f, 0.96f);

        labelTxt = CreateText("Label", go.transform, font, label, fontSize, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
        StretchFull(labelTxt.rectTransform, 10f, 10f, 4f, 4f);
        AddTextShadow(labelTxt.gameObject);
        return btn;
    }

    // =========================================================================
    // HELPER DỰNG UI SẠCH & ĐỒNG BỘ
    // =========================================================================
    private static void ApplySlicedSprite(Image img, Sprite sprite, Color color, float ppuMultiplier = 1f)
    {
        if (img == null) return;
        img.sprite = sprite;
        img.type = sprite != null ? Image.Type.Sliced : Image.Type.Simple;
        img.pixelsPerUnitMultiplier = ppuMultiplier;
        img.color = color;
    }

    private static void AddSoftShadow(GameObject go, Vector2 distance, float alpha)
    {
        Shadow shadow = go.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, alpha);
        shadow.effectDistance = distance;
    }

    private static void AddTextShadow(GameObject go)
    {
        Shadow shadow = go.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.65f);
        shadow.effectDistance = new Vector2(0f, -2f);
    }

    private static void AttachButtonJuice(GameObject go, float hoverScale, float pressScale)
    {
        ShopButtonJuice juice = go.AddComponent<ShopButtonJuice>();
        juice.hoverScale = hoverScale;
        juice.pressScale = pressScale;
    }

    private static Image CreateFixedIcon(string name, Transform parent, Sprite sprite, float size, Color color)
    {
        GameObject go = CreateUiChild(name, parent);
        Image img = go.AddComponent<Image>();
        img.sprite = sprite;
        img.preserveAspect = true;
        img.color = color;
        img.raycastTarget = false;
        LayoutElement le = go.AddComponent<LayoutElement>();
        le.minWidth = size;
        le.preferredWidth = size;
        le.minHeight = size;
        le.preferredHeight = size;
        return img;
    }

    private static Text CreateInfoPill(string name, Transform parent, Font font, Sprite badgeSprite, string label, Color bgColor, Color textColor)
    {
        GameObject go = CreateUiChild(name, parent);
        Image bg = go.AddComponent<Image>();
        ApplySlicedSprite(bg, badgeSprite, bgColor, 1.8f);
        bg.raycastTarget = false;

        Text txt = CreateText("Text", go.transform, font, label, 14, FontStyle.Bold, TextAnchor.MiddleCenter, textColor);
        StretchFull(txt.rectTransform, 8f, 8f, 2f, 2f);
        return txt;
    }

    private static Button CreateIconTabButton(
        string name, Transform parent, Font font, Sprite bgSprite, Sprite iconSprite,
        string label, int fontSize, Color bgColor, out Image bgImage, out Text labelText)
    {
        GameObject go = CreateUiChild(name, parent);
        bgImage = go.AddComponent<Image>();
        ApplySlicedSprite(bgImage, bgSprite, bgColor, 1.2f);
        AddSoftShadow(go, new Vector2(0f, -3f), 0.38f);

        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = bgImage;
        AttachButtonJuice(go, 1.035f, 0.96f);

        GameObject row = CreateUiChild("Row", go.transform);
        StretchFull(row.GetComponent<RectTransform>(), 14f, 14f, 4f, 4f);
        HorizontalLayoutGroup hlg = row.AddComponent<HorizontalLayoutGroup>();
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.spacing = 10f;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        CreateFixedIcon("Icon", row.transform, iconSprite, 22f, Color.white);
        labelText = CreateText("Text", row.transform, font, label, fontSize, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
        labelText.horizontalOverflow = HorizontalWrapMode.Overflow;
        LayoutElement le = labelText.gameObject.AddComponent<LayoutElement>();
        le.preferredHeight = 28f;
        AddTextShadow(labelText.gameObject);
        return btn;
    }

    private static Button CreatePillFilterButton(
        string name, Transform parent, Font font, Sprite badgeSprite, string label,
        int fontSize, Color bgColor, Color textColor, out Image bgImage, out Text labelText)
    {
        GameObject go = CreateUiChild(name, parent);
        bgImage = go.AddComponent<Image>();
        ApplySlicedSprite(bgImage, badgeSprite, bgColor, 1.55f);

        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = bgImage;
        AttachButtonJuice(go, 1.035f, 0.96f);

        labelText = CreateText("Text", go.transform, font, label, fontSize, FontStyle.Bold, TextAnchor.MiddleCenter, textColor);
        StretchFull(labelText.rectTransform, 8f, 8f, 2f, 2f);
        return btn;
    }

    private static void EnsureEventSystemForNewInputSystem()
    {
        EventSystem es = UnityEngine.Object.FindAnyObjectByType<EventSystem>();
        if (es == null)
        {
            GameObject esGo = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM
            esGo.AddComponent<InputSystemUIInputModule>();
#else
            esGo.AddComponent<StandaloneInputModule>();
#endif
            Undo.RegisterCreatedObjectUndo(esGo, "Create EventSystem");
            return;
        }

#if ENABLE_INPUT_SYSTEM
        StandaloneInputModule legacy = es.GetComponent<StandaloneInputModule>();
        if (legacy != null)
        {
            Undo.DestroyObjectImmediate(legacy);
        }
        if (es.GetComponent<InputSystemUIInputModule>() == null)
        {
            Undo.AddComponent<InputSystemUIInputModule>(es.gameObject);
        }
#endif
    }

    private static GameObject CreateUiChild(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go;
    }

    private static void StretchFull(RectTransform rt, float left = 0f, float right = 0f, float bottom = 0f, float top = 0f)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, -top);
    }

    private static Text CreateText(string name, Transform parent, Font font, string content, int fontSize, FontStyle style, TextAnchor align, Color color)
    {
        GameObject go = CreateUiChild(name, parent);
        Text txt = go.AddComponent<Text>();
        txt.font = font;
        txt.text = content;
        txt.fontSize = fontSize;
        txt.fontStyle = style;
        txt.alignment = align;
        txt.color = color;
        txt.horizontalOverflow = HorizontalWrapMode.Wrap;
        txt.verticalOverflow = VerticalWrapMode.Truncate;
        txt.raycastTarget = false;
        return txt;
    }

    private static GameObject FindNpcModelPrefab(string folder, string preferredHint)
    {
        if (!AssetDatabase.IsValidFolder(folder)) return null;
        string[] guids = AssetDatabase.FindAssets("t:Model", new[] { folder });
        GameObject fallback = null;
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null) continue;
            if (fallback == null) fallback = go;
            if (!string.IsNullOrEmpty(preferredHint) && path.IndexOf(preferredHint, System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return go;
            }
        }
        return fallback;
    }

    private static ShopItemData CreateOrLoadItem(
        string assetName, string itemId, string displayName, string desc,
        ShopItemCategory category, int buyPrice, int sellPrice, int bundleQty,
        int maxStock, float healAmount, string invType)
    {
        return CreateOrLoadItemInFolder(ItemsFolder, assetName, itemId, displayName, desc, category, buyPrice, sellPrice, bundleQty, maxStock, healAmount, invType);
    }

    private static ShopItemData CreateOrLoadItemInFolder(
        string folder, string assetName, string itemId, string displayName, string desc,
        ShopItemCategory category, int buyPrice, int sellPrice, int bundleQty,
        int maxStock, float healAmount, string invType)
    {
        EnsureFolder(folder);
        string path = $"{folder}/{assetName}.asset";
        ShopItemData item = AssetDatabase.LoadAssetAtPath<ShopItemData>(path);
        if (item == null)
        {
            item = ScriptableObject.CreateInstance<ShopItemData>();
            item.itemId = itemId;
            item.displayName = displayName;
            item.description = desc;
            item.category = category;
            item.buyPrice = buyPrice;
            item.sellPrice = sellPrice;
            item.bundleQuantity = bundleQty;
            item.maxStock = maxStock;
            item.healAmount = healAmount;
            item.inventoryItemType = invType;
            AssetDatabase.CreateAsset(item, path);
        }
        return item;
    }

    private static void EnsureFolder(string assetFolderPath)
    {
        if (AssetDatabase.IsValidFolder(assetFolderPath)) return;
        string[] parts = assetFolderPath.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
            {
                AssetDatabase.CreateFolder(current, parts[i]);
            }
            current = next;
        }
    }
}
