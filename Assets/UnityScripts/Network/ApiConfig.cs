/// <summary>
/// Cấu hình địa chỉ server Backend cho Game Client Unity.
/// </summary>
public static class ApiConfig
{
    // ---- Đổi sang IP thực của server khi deploy/build ----
    public const string BASE_URL = "http://localhost:3000";

    // ---- Auth Endpoints ----
    public const string LOGIN              = BASE_URL + "/api/auth/login";
    public const string LOGOUT             = BASE_URL + "/api/auth/logout";
    public const string HEARTBEAT          = BASE_URL + "/api/auth/heartbeat";
    public const string SESSION_STATUS     = BASE_URL + "/api/v1/auth/session-status";
    public const string REGISTER           = BASE_URL + "/api/auth/register";
    public const string SEND_OTP           = BASE_URL + "/api/auth/send-otp";
    public const string RESET_PASSWORD_OTP = BASE_URL + "/api/auth/reset-password-otp";
    public const string VERIFY_OTP         = BASE_URL + "/api/auth/verify-otp";

    // ---- Game Data Endpoints ----
    public const string GAME_ATTRS   = BASE_URL + "/api/v1/game/attributes";
    public const string GAME_ITEMS   = BASE_URL + "/api/v1/game/items";
    public const string GAME_RECIPES = BASE_URL + "/api/v1/game/recipes";
    public const string QUESTS       = BASE_URL + "/api/v1/quests";
    public const string CRAFTING     = BASE_URL + "/api/v1/crafting/weapons";

    // ---- Cloud Save/Load & Run Timer Sync Endpoints ----
    public const string GAME_SAVE    = BASE_URL + "/api/v1/game/save";
    public const string GAME_LOAD    = BASE_URL + "/api/v1/game/load";
    public const string GAME_RUNS    = BASE_URL + "/api/v1/game/runs";
    public const string GAME_COINS   = BASE_URL + "/api/v1/game/coins";

    // ---- Inventory & Shop Endpoints ----
    public const string INVENTORY        = BASE_URL + "/api/inventory";
    public const string INVENTORY_ADD    = BASE_URL + "/api/inventory/add";
    public const string INVENTORY_REMOVE = BASE_URL + "/api/inventory/remove";
    public const string INVENTORY_USE    = BASE_URL + "/api/inventory/use";
    public const string SHOPS            = BASE_URL + "/api/shops";
    public const string SHOPS_BUY        = BASE_URL + "/api/shops/buy";

    // ---- Wallet, Exchange & Transaction History Endpoints (Player & Admin) ----
    public const string WALLET_GET                = BASE_URL + "/api/v1/wallet";
    public const string WALLET_EXCHANGE           = BASE_URL + "/api/v1/wallet/exchange";
    public const string WALLET_TRANSACTIONS       = BASE_URL + "/api/v1/wallet/transactions";
    public const string WALLET_ADMIN_TRANSACTIONS = BASE_URL + "/api/v1/admin/wallet/transactions";
    public const string WEB_TOPUP_URL             = BASE_URL + "/topup.html";

    // ---- Server Monitoring, Heartbeat, Active Rooms, Broadcast & 10s Maintenance ----
    public const string SYSTEM_STATUS             = BASE_URL + "/api/v1/system/status";
    public const string SYSTEM_HEARTBEAT          = BASE_URL + "/api/v1/system/heartbeat";
}
