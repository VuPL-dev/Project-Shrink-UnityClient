using System;
using System.Collections.Generic;

/// <summary>
/// Models ánh xạ JSON response chuẩn từ Backend.
/// Tương thích format: { success, message, data }
/// </summary>

// ---- Generic Wrapper (dùng cho mọi API) ----
[Serializable]
public class ApiResponse<T>
{
    public bool   success;
    public string message;
    public T      data;
}

// ---- Auth Models ----
[Serializable]
public class LoginRequest
{
    public string username;
    public string password;
}

[Serializable]
public class RegisterRequest
{
    public string username;
    public string email;
    public string otp;
    public string password;
    public string confirmPassword;
}

[Serializable]
public class SendOtpRequest
{
    public string email;
    public string username;
    public string purpose;
}

[Serializable]
public class ResetPasswordOtpRequest
{
    public string email;
    public string otp;
    public string newPassword;
    public string confirmPassword;
}

[Serializable]
public class VerifyOtpRequest
{
    public string email;
    public string otp;
}

[Serializable]
public class AuthResponse
{
    public bool       success;
    public string     message;
    public string     token;    // JWT Token
    public UserInfo   user;
    public string     otpDev;   // Chỉ dùng khi server ở DevMode
    public bool       devMode;
}

[Serializable]
public class UserInfo
{
    public string id;           // UUID
    public string username;
    public string email;
    public string role;         // "Player" | "Moderator" | "ShopManager" | "Admin"
    public int    coins;        // Số Xu Nano hiện có trên server
    public int    gold;         // Số Đồng Vàng VIP hiện có trên server
}

// ---- Inventory Models ----
[Serializable]
public class InventoryItemDto
{
    public string itemId;
    public int    quantity;
    public int    slotIndex;
}

[Serializable]
public class InventoryData
{
    public string userId;
    public int    capacity = 20;
    public float  maxWeight = 50f;
    public float  currentWeight = 0f;
    public List<InventoryItemDto> items = new List<InventoryItemDto>();
}

[Serializable]
public class InventoryActionRequest
{
    public string itemId;
    public int    quantity = 1;
}

[Serializable]
public class MoveItemRequest
{
    public int fromSlot;
    public int toSlot;
}

// ---- Game Attribute Models ----
[Serializable]
public class CharacterAttributesDto
{
    public float walkSpeed;
    public float runSpeed;
    public float maxHP;
    public float attackDamage;
    public float jumpForce;
}

[Serializable]
public class EnemyAttributeDto
{
    public string enemyId;
    public float  hp;
    public float  damage;
    public float  speed;
    public float  attackRange;
    public float  detectionRange;
    public string dropItemId;
    public float  dropRate;
}

[Serializable]
public class EnemiesContainerDto
{
    public List<EnemyAttributeDto> enemies;
}

[Serializable]
public class GameAttributesData
{
    public CharacterAttributesDto character;
    public EnemiesContainerDto    enemies;
}

// ---- Item Models ----
[Serializable]
public class ItemAttributesDto
{
    public float hpRestore;
    public float staminaRestore;
    public float damage;
    public float defense;
    public float durability;
    public float attackSpeed;
}

[Serializable]
public class ItemDefinitionDto
{
    public string itemId;
    public string name;
    public string description;
    public string type;
    public string rarity;
    public int    maxStack;
    public float  weight;
    public bool   usable;
    public ItemAttributesDto attributes;
}

[Serializable]
public class ItemListContainer
{
    public List<ItemDefinitionDto> items;
}

// ---- Crafting Recipe Models ----
[Serializable]
public class IngredientDto
{
    public string itemId;
    public int    quantity;
}

[Serializable]
public class CraftingRecipeDto
{
    public string recipeId;
    public string name;
    public string description;
    public string outputItemId;
    public int    outputQuantity;
    public string requiredStation;
    public bool   isActive;
    public List<IngredientDto> ingredients;
}
