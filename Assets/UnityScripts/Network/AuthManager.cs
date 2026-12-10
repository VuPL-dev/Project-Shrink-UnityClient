using System;
using System.Collections;
using System.Net;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

/// <summary>
/// Quản lý gọi API xác thực (Login, Register, OTP, Logout, Heartbeat) và lưu trữ JWT Session.
/// Singleton Pattern tồn tại xuyên suốt các Scene (DontDestroyOnLoad).
/// </summary>
public class AuthManager : MonoBehaviour
{
    public static AuthManager Instance { get; private set; }

    [Header("Online Session & Heartbeat")]
    [SerializeField] private float heartbeatIntervalSeconds = 10f;
    [SerializeField] private int quitLogoutTimeoutMs = 1500;

    // Thông tin phiên đăng nhập hiện tại
    public string   CurrentToken { get; private set; }
    public UserInfo CurrentUser  { get; private set; }
    public bool     IsLoggedIn   => !string.IsNullOrEmpty(CurrentToken);

    // Trạng thái phiên online thực tế với Server (chống gửi logout trùng hoặc gửi khi chưa vào game)
    private bool hasActiveServerSession = false;
    private bool logoutSentForCurrentSession = false;
    private Coroutine heartbeatCoroutine;

    // Key lưu trữ token vào bộ nhớ máy người chơi
    private const string PREF_KEY_TOKEN = "USER_JWT_TOKEN";
    private const float SESSION_CHECK_INTERVAL = 5f;

    public static string PendingBanNotice { get; private set; }

    private Coroutine sessionWatchCoroutine;
    private bool isHandlingBanKick = false;
    private string activeBanAlertMessage = null;
    private Texture2D banBackdropTex;
    private Texture2D banPanelTex;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
            LoadSavedToken();
            StartSessionWatcher();
        }
        else
        {
            Destroy(gameObject);
        }
    }

    private void Start()
    {
        // Nếu mở trực tiếp scene gameplay trong Editor với token đã lưu từ trước, vẫn bật heartbeat để server theo dõi
        string activeScene = SceneManager.GetActiveScene().name;
        if (!string.IsNullOrEmpty(CurrentToken) &&
            !string.Equals(activeScene, "login", StringComparison.OrdinalIgnoreCase) &&
            !hasActiveServerSession)
        {
            hasActiveServerSession = true;
            logoutSentForCurrentSession = false;
            StartHeartbeat();
        }
    }

    private void OnApplicationQuit()
    {
        NotifyServerLogoutOnQuit();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            NotifyServerLogoutOnQuit();
            StopHeartbeat();
            if (sessionWatchCoroutine != null)
            {
                StopCoroutine(sessionWatchCoroutine);
                sessionWatchCoroutine = null;
            }
        }
    }

    /// <summary>
    /// Đăng nhập tài khoản truyền thống (Username + Password).
    /// </summary>
    public void Login(string username, string password, Action<AuthResponse> onSuccess, Action<string> onError)
    {
        LoginRequest reqData = new LoginRequest { username = username, password = password };
        StartCoroutine(PostRequest<AuthResponse>(ApiConfig.LOGIN, reqData, (res) =>
        {
            if (res.success && !string.IsNullOrEmpty(res.token))
            {
                SaveSession(res.token, res.user);
                onSuccess?.Invoke(res);
            }
            else
            {
                onError?.Invoke(string.IsNullOrEmpty(res.message) ? "Đăng nhập thất bại!" : res.message);
            }
        }, onError));
    }

    /// <summary>
    /// Đăng ký tài khoản mới chuẩn: Username + Email + Mã OTP + Password + ConfirmPassword.
    /// Không tự động đăng nhập mà trả về màn hình Đăng nhập để người chơi đăng nhập chính thức.
    /// </summary>
    public void Register(string username, string email, string otp, string password, string confirmPassword, Action<ApiResponse<UserInfo>> onSuccess, Action<string> onError)
    {
        RegisterRequest reqData = new RegisterRequest
        {
            username = username,
            email = email,
            otp = otp,
            password = password,
            confirmPassword = confirmPassword
        };
        StartCoroutine(PostRequest<ApiResponse<UserInfo>>(ApiConfig.REGISTER, reqData, (res) =>
        {
            if (res.success)
            {
                onSuccess?.Invoke(res);
            }
            else
            {
                onError?.Invoke(string.IsNullOrEmpty(res.message) ? "Đăng ký thất bại!" : res.message);
            }
        }, onError));
    }

    /// <summary>
    /// Gửi mã xác nhận OTP qua Email cho mục đích Đăng ký ('register') hoặc Quên mật khẩu ('reset').
    /// </summary>
    public void SendOtp(string email, Action<AuthResponse> onSuccess, Action<string> onError)
    {
        SendOtp(email, "register", "", onSuccess, onError);
    }

    public void SendOtp(string email, string purpose, string username, Action<AuthResponse> onSuccess, Action<string> onError)
    {
        SendOtpRequest reqData = new SendOtpRequest
        {
            email = email,
            purpose = string.IsNullOrEmpty(purpose) ? "register" : purpose,
            username = username ?? ""
        };
        StartCoroutine(PostRequest<AuthResponse>(ApiConfig.SEND_OTP, reqData, (res) =>
        {
            if (res.success)
            {
                onSuccess?.Invoke(res);
            }
            else
            {
                onError?.Invoke(string.IsNullOrEmpty(res.message) ? "Gửi OTP thất bại!" : res.message);
            }
        }, onError));
    }

    /// <summary>
    /// Đặt lại mật khẩu mới bằng Email + Mã OTP (Quên mật khẩu), sau đó quay về màn Đăng nhập.
    /// </summary>
    public void ResetPasswordWithOtp(string email, string otp, string newPassword, string confirmPassword, Action<AuthResponse> onSuccess, Action<string> onError)
    {
        ResetPasswordOtpRequest reqData = new ResetPasswordOtpRequest
        {
            email = email,
            otp = otp,
            newPassword = newPassword,
            confirmPassword = confirmPassword
        };
        StartCoroutine(PostRequest<AuthResponse>(ApiConfig.RESET_PASSWORD_OTP, reqData, (res) =>
        {
            if (res.success)
            {
                onSuccess?.Invoke(res);
            }
            else
            {
                onError?.Invoke(string.IsNullOrEmpty(res.message) ? "Đặt lại mật khẩu thất bại!" : res.message);
            }
        }, onError));
    }

    /// <summary>
    /// Xác thực OTP đăng nhập nhanh hoặc tạo tài khoản mới qua Gmail.
    /// </summary>
    public void VerifyOtp(string email, string otp, Action<AuthResponse> onSuccess, Action<string> onError)
    {
        VerifyOtpRequest reqData = new VerifyOtpRequest { email = email, otp = otp };
        StartCoroutine(PostRequest<AuthResponse>(ApiConfig.VERIFY_OTP, reqData, (res) =>
        {
            if (res.success && !string.IsNullOrEmpty(res.token))
            {
                SaveSession(res.token, res.user);
                onSuccess?.Invoke(res);
            }
            else
            {
                onError?.Invoke(string.IsNullOrEmpty(res.message) ? "Mã OTP sai hoặc hết hạn!" : res.message);
            }
        }, onError));
    }

    /// <summary>
    /// Đăng xuất - Báo lên Server (/api/auth/logout), dừng Heartbeat và xóa toàn bộ Token đã lưu.
    /// </summary>
    public void Logout()
    {
        string tokenToLogout = CurrentToken;
        bool shouldNotifyServer = !string.IsNullOrEmpty(tokenToLogout) && !logoutSentForCurrentSession;

        hasActiveServerSession = false;
        logoutSentForCurrentSession = true;
        StopHeartbeat();

        CurrentToken = null;
        CurrentUser = null;
        PlayerPrefs.DeleteKey(PREF_KEY_TOKEN);
        PlayerPrefs.Save();

        if (shouldNotifyServer && isActiveAndEnabled)
        {
            StartCoroutine(SendLogoutCoroutine(tokenToLogout));
        }

        Debug.Log("[AuthManager] Đã đăng xuất.");
    }

    // ==========================================
    // CÁC HÀM TIỆN ÍCH LƯU TRỮ, HEARTBEAT VÀ GỬI REQUEST
    // ==========================================

    private void SaveSession(string token, UserInfo user)
    {
        CurrentToken = token;
        CurrentUser = user;
        PendingBanNotice = null;
        activeBanAlertMessage = null;
        isHandlingBanKick = false;
        hasActiveServerSession = true;
        logoutSentForCurrentSession = false;
        PlayerPrefs.SetString(PREF_KEY_TOKEN, token);
        PlayerPrefs.Save();
        StartHeartbeat();
        StartSessionWatcher();
        Debug.Log($"[AuthManager] Đăng nhập thành công! User: {user?.username} ({user?.role})");
    }

    private void StartSessionWatcher()
    {
        if (sessionWatchCoroutine == null && isActiveAndEnabled)
        {
            sessionWatchCoroutine = StartCoroutine(WatchSessionStatusCoroutine());
        }
    }

    private IEnumerator WatchSessionStatusCoroutine()
    {
        while (true)
        {
            yield return new WaitForSecondsRealtime(SESSION_CHECK_INTERVAL);

            if (!IsLoggedIn || isHandlingBanKick) continue;

            string activeScene = SceneManager.GetActiveScene().name;
            if (string.Equals(activeScene, "login", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            using (UnityWebRequest req = UnityWebRequest.Get(ApiConfig.SESSION_STATUS))
            {
                req.SetRequestHeader("Authorization", "Bearer " + CurrentToken);
                req.timeout = 8;
                yield return req.SendWebRequest();

                if (req.responseCode == 403 || req.responseCode == 401)
                {
                    string body = req.downloadHandler != null ? req.downloadHandler.text : string.Empty;
                    bool isBanned = req.responseCode == 403 &&
                                    (string.IsNullOrEmpty(body) || body.Contains("ACCOUNT_BANNED"));

                    if (isBanned || req.responseCode == 401)
                    {
                        string msg = isBanned
                            ? "Tài khoản của bạn đã bị khóa bởi quản trị viên!"
                            : "Phiên đăng nhập không còn hợp lệ hoặc tài khoản đã bị xóa.";
                        try
                        {
                            if (!string.IsNullOrEmpty(body))
                            {
                                AuthResponse errResp = JsonUtility.FromJson<AuthResponse>(body);
                                if (errResp != null && !string.IsNullOrEmpty(errResp.message))
                                {
                                    msg = errResp.message;
                                }
                            }
                        }
                        catch { }

                        TriggerBanKick(msg);
                    }
                }
            }
        }
    }

    public static void NotifyBanned(string message)
    {
        if (Instance != null)
        {
            Instance.TriggerBanKick(message);
        }
    }

    private void TriggerBanKick(string message)
    {
        if (isHandlingBanKick) return;
        isHandlingBanKick = true;
        activeBanAlertMessage = string.IsNullOrEmpty(message)
            ? "Tài khoản của bạn đã bị khóa bởi quản trị viên!"
            : message;
        PendingBanNotice = activeBanAlertMessage;

        Debug.LogWarning($"[AuthManager] Phiên chơi bị ngắt do khóa tài khoản: {activeBanAlertMessage}");
        Logout();

        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        StartCoroutine(RedirectToLoginAfterDelayCoroutine());
    }

    private IEnumerator RedirectToLoginAfterDelayCoroutine()
    {
        yield return new WaitForSecondsRealtime(3f);
        ReturnToLoginScene();
    }

    private void ReturnToLoginScene()
    {
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        isHandlingBanKick = false;

        string activeScene = SceneManager.GetActiveScene().name;
        if (!string.Equals(activeScene, "login", StringComparison.OrdinalIgnoreCase))
        {
            SceneManager.LoadScene("login");
        }
    }

    private void OnGUI()
    {
        if (string.IsNullOrEmpty(activeBanAlertMessage)) return;

        if (banBackdropTex == null)
        {
            banBackdropTex = new Texture2D(1, 1);
            banBackdropTex.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.78f));
            banBackdropTex.Apply();
        }
        if (banPanelTex == null)
        {
            banPanelTex = new Texture2D(1, 1);
            banPanelTex.SetPixel(0, 0, new Color(0.14f, 0.05f, 0.07f, 0.97f));
            banPanelTex.Apply();
        }

        GUI.depth = -1000;
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), banBackdropTex);

        float boxW = Mathf.Min(520f, Screen.width - 40f);
        float boxH = 210f;
        Rect box = new Rect((Screen.width - boxW) * 0.5f, (Screen.height - boxH) * 0.5f, boxW, boxH);
        GUI.DrawTexture(box, banPanelTex);

        GUIStyle titleStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 20,
            fontStyle = FontStyle.Bold,
            wordWrap = true,
        };
        titleStyle.normal.textColor = new Color(1f, 0.35f, 0.35f, 1f);

        GUIStyle bodyStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 15,
            wordWrap = true,
        };
        bodyStyle.normal.textColor = Color.white;

        GUI.Label(new Rect(box.x + 20f, box.y + 18f, box.width - 40f, 36f), "TÀI KHOẢN ĐÃ BỊ KHÓA", titleStyle);
        GUI.Label(new Rect(box.x + 24f, box.y + 62f, box.width - 48f, 78f), activeBanAlertMessage, bodyStyle);

        if (GUI.Button(new Rect(box.x + (box.width - 180f) * 0.5f, box.y + 152f, 180f, 36f), "Về màn hình Đăng nhập"))
        {
            activeBanAlertMessage = null;
            ReturnToLoginScene();
        }
    }

    private void StartHeartbeat()
    {
        StopHeartbeat();
        if (!isActiveAndEnabled) return;
        heartbeatCoroutine = StartCoroutine(HeartbeatLoop());
    }

    private void StopHeartbeat()
    {
        if (heartbeatCoroutine != null)
        {
            StopCoroutine(heartbeatCoroutine);
            heartbeatCoroutine = null;
        }
    }

    private IEnumerator HeartbeatLoop()
    {
        float interval = Mathf.Max(3f, heartbeatIntervalSeconds);
        while (hasActiveServerSession && !string.IsNullOrEmpty(CurrentToken))
        {
            // Dùng WaitForSecondsRealtime để vẫn gửi heartbeat ngay cả khi mở Menu Pause (Time.timeScale = 0)
            yield return new WaitForSecondsRealtime(interval);
            if (!hasActiveServerSession || string.IsNullOrEmpty(CurrentToken)) yield break;
            yield return SendHeartbeatRequest(CurrentToken);
        }
    }

    private IEnumerator SendHeartbeatRequest(string token)
    {
        using (UnityWebRequest request = new UnityWebRequest(ApiConfig.HEARTBEAT, "POST"))
        {
            byte[] bodyRaw = Encoding.UTF8.GetBytes("{}");
            request.uploadHandler = new UploadHandlerRaw(bodyRaw);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("Authorization", "Bearer " + token);
            request.timeout = 5;

            yield return request.SendWebRequest();
        }
    }

    private IEnumerator SendLogoutCoroutine(string token)
    {
        using (UnityWebRequest request = new UnityWebRequest(ApiConfig.LOGOUT, "POST"))
        {
            byte[] bodyRaw = Encoding.UTF8.GetBytes("{}");
            request.uploadHandler = new UploadHandlerRaw(bodyRaw);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("Authorization", "Bearer " + token);
            request.timeout = 5;

            yield return request.SendWebRequest();
            if (request.result == UnityWebRequest.Result.Success)
            {
                Debug.Log("[AuthManager] Đã đồng bộ trạng thái đăng xuất lên Server.");
            }
            else
            {
                Debug.LogWarning($"[AuthManager] Không thể gọi API logout: {request.error}");
            }
        }
    }

    /// <summary>
    /// Gửi yêu cầu POST /api/auth/logout đồng bộ (timeout ngắn) khi thoát game hoặc nhấn Play lần nữa trong Unity Editor.
    /// (Coroutine UnityWebRequest bị Unity hủy ngay khi dừng Play Mode nên cần dùng HttpWebRequest đồng bộ).
    /// </summary>
    private void NotifyServerLogoutOnQuit()
    {
        if (!hasActiveServerSession || logoutSentForCurrentSession || string.IsNullOrEmpty(CurrentToken))
        {
            return;
        }

        string token = CurrentToken;
        hasActiveServerSession = false;
        logoutSentForCurrentSession = true;
        StopHeartbeat();

        try
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(ApiConfig.LOGOUT);
            req.Method = "POST";
            req.ContentType = "application/json";
            req.Headers["Authorization"] = "Bearer " + token;
            req.Timeout = quitLogoutTimeoutMs;
            req.ReadWriteTimeout = quitLogoutTimeoutMs;

            byte[] body = Encoding.UTF8.GetBytes("{}");
            req.ContentLength = body.Length;
            using (var reqStream = req.GetRequestStream())
            {
                reqStream.Write(body, 0, body.Length);
            }

            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            {
                Debug.Log($"[AuthManager] Đã gửi tín hiệu đăng xuất khi thoát game (HTTP {(int)resp.StatusCode}).");
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[AuthManager] Không thể gửi logout khi thoát game: {ex.Message}");
        }
    }

    private void LoadSavedToken()
    {
        if (PlayerPrefs.HasKey(PREF_KEY_TOKEN))
        {
            CurrentToken = PlayerPrefs.GetString(PREF_KEY_TOKEN);
            Debug.Log("[AuthManager] Đã tải phiên đăng nhập cũ từ PlayerPrefs.");
        }
    }

    /// <summary>
    /// Generic Coroutine gửi POST JSON request tới Backend bằng UnityWebRequest.
    /// </summary>
    private IEnumerator PostRequest<T>(string url, object bodyObject, Action<T> onSuccess, Action<string> onError)
    {
        string jsonBody = JsonUtility.ToJson(bodyObject);
        using (UnityWebRequest request = new UnityWebRequest(url, "POST"))
        {
            byte[] bodyRaw = Encoding.UTF8.GetBytes(jsonBody);
            request.uploadHandler = new UploadHandlerRaw(bodyRaw);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");

            // Tự động đính kèm Token nếu có (dành cho API yêu cầu Auth)
            if (!string.IsNullOrEmpty(CurrentToken))
            {
                request.SetRequestHeader("Authorization", "Bearer " + CurrentToken);
            }

            request.timeout = 10; // Giới hạn 10s tránh treo game

            yield return request.SendWebRequest();

            if (request.result == UnityWebRequest.Result.ConnectionError || 
                request.result == UnityWebRequest.Result.ProtocolError)
            {
                // Thử parse thông báo lỗi từ server JSON nếu có
                string errorMsg = "Không thể kết nối tới server!";
                try
                {
                    if (!string.IsNullOrEmpty(request.downloadHandler.text))
                    {
                        AuthResponse errResp = JsonUtility.FromJson<AuthResponse>(request.downloadHandler.text);
                        if (!string.IsNullOrEmpty(errResp.message)) errorMsg = errResp.message;
                    }
                }
                catch
                {
                    errorMsg = request.error;
                }
                onError?.Invoke(errorMsg);
            }
            else
            {
                try
                {
                    T result = JsonUtility.FromJson<T>(request.downloadHandler.text);
                    onSuccess?.Invoke(result);
                }
                catch (Exception ex)
                {
                    onError?.Invoke("Lỗi định dạng dữ liệu từ server: " + ex.Message);
                }
            }
        }
    }
}
