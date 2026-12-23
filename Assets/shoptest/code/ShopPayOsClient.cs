using System;
using System.Collections;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace ProjectShrink.Shop
{
    public enum PayOsConnectionMode
    {
        DirectCasIdPayOs = 0, // Gọi trực tiếp API payOS v2 (hệ sinh thái CasID / Casso) bằng ClientId + ApiKey + ChecksumKey
        CustomBackendApi = 1, // Gọi thông qua Backend Node.js riêng của đồ án (http://localhost:3000/api/payment/...)
        DemoOffline = 2       // Chế độ mô phỏng offline (không cần mạng / không cần khóa)
    }

    [Serializable]
    public class PayOsOrderInfo
    {
        public long orderCode;
        public int amount;
        public string description;
        public string bin;
        public string accountNumber;
        public string accountName;
        public string checkoutUrl;
        public string qrCodeRaw;
        public string status;
        public bool isDemoOrder;
    }

    /// <summary>
    /// Client tích hợp thanh toán VietQR tự động thông qua CasID / payOS (Casso Open Banking).
    /// - Hỗ trợ ký HMAC-SHA256 chuẩn payOS v2, tải ảnh mã VietQR thật ngay trong game, mở trang checkoutUrl
    ///   và tự động kiểm tra trạng thái đơn hàng (Polling mỗi 3 giây -> PAID tự cộng Xu).
    /// - Nếu chưa điền Key CasID/payOS, tự động chuyển sang chế độ Demo an toàn để test ngay.
    /// </summary>
    public class ShopPayOsClient : MonoBehaviour
    {
        [Header("1. Chế Độ Kết Nối CasID / payOS")]
        public PayOsConnectionMode connectionMode = PayOsConnectionMode.DirectCasIdPayOs;

        [Tooltip("Tắt (mặc định) để bắt buộc phải quét VietQR thật khi thiếu Key payOS — không cho bấm xác nhận giả lập.")]
        public bool allowDemoFallbackWhenKeysMissing = false;

        private const string DefaultClientId = "e824fee2-e6ed-4874-b4e7-3e8e758cb3ff";
        private const string DefaultApiKey = "5fbb931b-e696-44d6-9d6d-0c10a8bcbfca";
        private const string DefaultChecksumKey = "57f8a17f22cfd2c35a65df4a2a1280b648986ebbb0d525d95a3e86ad72c5ecec";

        [Header("2. Khóa Kênh Thanh Toán (Lấy từ CasID -> my.payos.vn)")]
        [Tooltip("Client ID của kênh thanh toán trên my.payos.vn (đăng nhập bằng tài khoản CasID)")]
        public string clientId = DefaultClientId;
        [Tooltip("API Key của kênh thanh toán trên my.payos.vn")]
        public string apiKey = DefaultApiKey;
        [Tooltip("Checksum Key dùng để tạo chữ ký bảo mật HMAC-SHA256")]
        public string checksumKey = DefaultChecksumKey;

        [Header("3. URL Điều Hướng Sau Thanh Toán")]
        public string returnUrl = "https://payos.vn/";
        public string cancelUrl = "https://payos.vn/";

        [Header("4. Cấu Hình Backend Riêng (Chỉ Dùng Khi Chọn CustomBackendApi)")]
        public string backendCreateUrl = "http://localhost:3000/api/payment/create";
        public string backendStatusUrlFormat = "http://localhost:3000/api/payment/status/{0}";

        [Header("5. Tự Động Kiểm Tra Giao Dịch (Polling)")]
        [Range(1.5f, 10f)] public float pollIntervalSeconds = 3f;

        private const string PayOsApiBase = "https://api-merchant.payos.vn/v2/payment-requests";

        private void Awake()
        {
            EnsureCredentialsPopulated();
        }

        private void EnsureCredentialsPopulated()
        {
            if (string.IsNullOrWhiteSpace(clientId)) clientId = DefaultClientId;
            if (string.IsNullOrWhiteSpace(apiKey)) apiKey = DefaultApiKey;
            if (string.IsNullOrWhiteSpace(checksumKey)) checksumKey = DefaultChecksumKey;
        }

        public bool HasValidDirectCredentials
        {
            get
            {
                EnsureCredentialsPopulated();
                return !string.IsNullOrWhiteSpace(clientId)
                    && !string.IsNullOrWhiteSpace(apiKey)
                    && !string.IsNullOrWhiteSpace(checksumKey);
            }
        }

        public bool IsUsingLiveGateway =>
            (connectionMode == PayOsConnectionMode.DirectCasIdPayOs && HasValidDirectCredentials)
            || (connectionMode == PayOsConnectionMode.CustomBackendApi && !string.IsNullOrWhiteSpace(backendCreateUrl));

        // --- JSON DTOs khớp chuẩn payOS v2 ---
        [Serializable]
        private class PayOsCreatePayload
        {
            public long orderCode;
            public int amount;
            public string description;
            public string cancelUrl;
            public string returnUrl;
            public string signature;
        }

        [Serializable]
        private class BackendCreatePayload
        {
            public long orderCode;
            public int amount;
            public string description;
            public string packageId;
            public string source;
        }

        [Serializable]
        private class PayOsApiWrapper
        {
            public string code;
            public string desc;
            public PayOsDataDto data;
        }

        [Serializable]
        private class PayOsDataDto
        {
            public string id;
            public long orderCode;
            public int amount;
            public string description;
            public string bin;
            public string accountNumber;
            public string accountName;
            public string status;
            public string checkoutUrl;
            public string qrCode;
            public bool isDemoOrder;
        }

        public void CreatePaymentOrder(
            TopUpPackage pkg,
            Action<PayOsOrderInfo> onCreated,
            Action<Texture2D> onQrTextureLoaded,
            Action<string> onError)
        {
            if (pkg == null)
            {
                onError?.Invoke("Gói nạp không hợp lệ.");
                return;
            }

            long orderCode = GenerateUniqueOrderCode();
            // payOS giới hạn nội dung chuyển khoản tối đa 25 ký tự không dấu
            string shortDesc = $"NAP VANG VIP {orderCode % 1000000}";

            if (connectionMode == PayOsConnectionMode.DemoOffline)
            {
                PayOsOrderInfo demo = new PayOsOrderInfo
                {
                    orderCode = orderCode,
                    amount = pkg.priceVnd,
                    description = shortDesc,
                    status = "PENDING",
                    isDemoOrder = true
                };
                onCreated?.Invoke(demo);
                return;
            }

            if (!IsUsingLiveGateway)
            {
                if (allowDemoFallbackWhenKeysMissing)
                {
                    PayOsOrderInfo demo = new PayOsOrderInfo
                    {
                        orderCode = orderCode,
                        amount = pkg.priceVnd,
                        description = shortDesc,
                        status = "PENDING",
                        isDemoOrder = true
                    };
                    onCreated?.Invoke(demo);
                    return;
                }

                onError?.Invoke("Chưa nhập đủ 3 khóa payOS (Client ID, API Key, Checksum Key) trên ShopCanvas! Hãy điền đủ từ my.payos.vn để tạo mã VietQR thật.");
                return;
            }

            if (connectionMode == PayOsConnectionMode.DirectCasIdPayOs)
            {
                StartCoroutine(CreateDirectPayOsRoutine(orderCode, pkg.priceVnd, shortDesc, onCreated, onQrTextureLoaded, onError));
            }
            else
            {
                StartCoroutine(CreateViaBackendRoutine(orderCode, pkg, shortDesc, onCreated, onQrTextureLoaded, onError));
            }
        }

        public void CheckOrderStatus(long orderCode, Action<string> onStatus, Action<string> onError)
        {
            if (!IsUsingLiveGateway)
            {
                onStatus?.Invoke("PENDING");
                return;
            }

            if (connectionMode == PayOsConnectionMode.DirectCasIdPayOs)
            {
                StartCoroutine(CheckDirectStatusRoutine(orderCode, onStatus, onError));
            }
            else
            {
                StartCoroutine(CheckBackendStatusRoutine(orderCode, onStatus, onError));
            }
        }

        private IEnumerator CreateDirectPayOsRoutine(
            long orderCode, int amount, string description,
            Action<PayOsOrderInfo> onCreated,
            Action<Texture2D> onQrTextureLoaded,
            Action<string> onError)
        {
            string safeReturn = string.IsNullOrWhiteSpace(returnUrl) ? "https://payos.vn/" : returnUrl.Trim();
            string safeCancel = string.IsNullOrWhiteSpace(cancelUrl) ? "https://payos.vn/" : cancelUrl.Trim();
            string signature = ComputePayOsSignature(amount, safeCancel, description, orderCode, safeReturn, checksumKey.Trim());

            PayOsCreatePayload payload = new PayOsCreatePayload
            {
                orderCode = orderCode,
                amount = amount,
                description = description,
                cancelUrl = safeCancel,
                returnUrl = safeReturn,
                signature = signature
            };

            string json = JsonUtility.ToJson(payload);
            using (UnityWebRequest req = new UnityWebRequest(PayOsApiBase, "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.SetRequestHeader("x-client-id", clientId.Trim());
                req.SetRequestHeader("x-api-key", apiKey.Trim());
                req.timeout = 15;

                yield return req.SendWebRequest();

                if (req.result != UnityWebRequest.Result.Success)
                {
                    string body = req.downloadHandler != null ? req.downloadHandler.text : "";
                    onError?.Invoke($"Lỗi kết nối payOS ({req.responseCode}): {req.error} {body}");
                    yield break;
                }

                PayOsApiWrapper resp = JsonUtility.FromJson<PayOsApiWrapper>(req.downloadHandler.text);
                if (resp == null || resp.code != "00" || resp.data == null)
                {
                    string desc = resp != null ? $"{resp.code} - {resp.desc}" : req.downloadHandler.text;
                    onError?.Invoke($"payOS từ chối tạo đơn: {desc}");
                    yield break;
                }

                PayOsOrderInfo info = MapOrderInfo(resp.data);
                onCreated?.Invoke(info);

                if (!string.IsNullOrWhiteSpace(info.qrCodeRaw) || (!string.IsNullOrWhiteSpace(info.bin) && !string.IsNullOrWhiteSpace(info.accountNumber)))
                {
                    yield return StartCoroutine(DownloadVietQrTextureRoutine(info, onQrTextureLoaded));
                }
            }
        }

        private IEnumerator CreateViaBackendRoutine(
            long orderCode, TopUpPackage pkg, string description,
            Action<PayOsOrderInfo> onCreated,
            Action<Texture2D> onQrTextureLoaded,
            Action<string> onError)
        {
            BackendCreatePayload payload = new BackendCreatePayload
            {
                orderCode = orderCode,
                amount = pkg.priceVnd,
                description = description,
                packageId = pkg.packageId,
                source = "GAME"
            };

            string json = JsonUtility.ToJson(payload);
            using (UnityWebRequest req = new UnityWebRequest(backendCreateUrl.Trim(), "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                if (AuthManager.Instance != null && !string.IsNullOrEmpty(AuthManager.Instance.CurrentToken))
                {
                    req.SetRequestHeader("Authorization", "Bearer " + AuthManager.Instance.CurrentToken);
                }
                req.timeout = 12;

                yield return req.SendWebRequest();

                if (req.result != UnityWebRequest.Result.Success)
                {
                    onError?.Invoke($"Không kết nối được Backend thanh toán ({req.error}).");
                    yield break;
                }

                PayOsApiWrapper resp = JsonUtility.FromJson<PayOsApiWrapper>(req.downloadHandler.text);
                if (resp == null || resp.data == null)
                {
                    onError?.Invoke("Phản hồi từ Backend không đúng định dạng payOS.");
                    yield break;
                }

                PayOsOrderInfo info = MapOrderInfo(resp.data);
                onCreated?.Invoke(info);

                if (!string.IsNullOrWhiteSpace(info.qrCodeRaw) || (!string.IsNullOrWhiteSpace(info.bin) && !string.IsNullOrWhiteSpace(info.accountNumber)))
                {
                    yield return StartCoroutine(DownloadVietQrTextureRoutine(info, onQrTextureLoaded));
                }
            }
        }

        private IEnumerator CheckDirectStatusRoutine(long orderCode, Action<string> onStatus, Action<string> onError)
        {
            string url = $"{PayOsApiBase}/{orderCode}";
            using (UnityWebRequest req = UnityWebRequest.Get(url))
            {
                req.SetRequestHeader("x-client-id", clientId.Trim());
                req.SetRequestHeader("x-api-key", apiKey.Trim());
                req.timeout = 10;

                yield return req.SendWebRequest();

                if (req.result != UnityWebRequest.Result.Success)
                {
                    onError?.Invoke(req.error);
                    yield break;
                }

                PayOsApiWrapper resp = JsonUtility.FromJson<PayOsApiWrapper>(req.downloadHandler.text);
                if (resp != null && resp.data != null && !string.IsNullOrWhiteSpace(resp.data.status))
                {
                    onStatus?.Invoke(resp.data.status.ToUpperInvariant());
                }
                else
                {
                    onError?.Invoke("Không đọc được trạng thái thanh toán từ payOS.");
                }
            }
        }

        private IEnumerator CheckBackendStatusRoutine(long orderCode, Action<string> onStatus, Action<string> onError)
        {
            string url = string.Format(backendStatusUrlFormat.Trim(), orderCode);
            using (UnityWebRequest req = UnityWebRequest.Get(url))
            {
                if (AuthManager.Instance != null && !string.IsNullOrEmpty(AuthManager.Instance.CurrentToken))
                {
                    req.SetRequestHeader("Authorization", "Bearer " + AuthManager.Instance.CurrentToken);
                }
                req.timeout = 10;

                yield return req.SendWebRequest();

                if (req.result != UnityWebRequest.Result.Success)
                {
                    onError?.Invoke(req.error);
                    yield break;
                }

                PayOsApiWrapper resp = JsonUtility.FromJson<PayOsApiWrapper>(req.downloadHandler.text);
                if (resp != null && resp.data != null && !string.IsNullOrWhiteSpace(resp.data.status))
                {
                    onStatus?.Invoke(resp.data.status.ToUpperInvariant());
                }
                else
                {
                    onError?.Invoke("Không đọc được trạng thái thanh toán từ Backend.");
                }
            }
        }

        private IEnumerator DownloadVietQrTextureRoutine(PayOsOrderInfo info, Action<Texture2D> onLoaded)
        {
            if (info == null) yield break;

            // 1. Ưu tiên dựng ảnh QR trực tiếp từ chuỗi qrCode thật do payOS trả về (resp.data.qrCode)
            if (!string.IsNullOrWhiteSpace(info.qrCodeRaw))
            {
                string encodedQrPayload = UnityWebRequest.EscapeURL(info.qrCodeRaw.Trim());
                string payOsQrImgUrl = $"https://api.qrserver.com/v1/create-qr-code/?size=400x400&margin=12&ecc=M&data={encodedQrPayload}";
                using (UnityWebRequest qrReq = UnityWebRequestTexture.GetTexture(payOsQrImgUrl))
                {
                    qrReq.timeout = 10;
                    yield return qrReq.SendWebRequest();
                    if (qrReq.result == UnityWebRequest.Result.Success)
                    {
                        Texture2D qrTex = DownloadHandlerTexture.GetContent(qrReq);
                        if (qrTex != null && qrTex.width > 16 && qrTex.height > 16)
                        {
                            onLoaded?.Invoke(qrTex);
                            yield break;
                        }
                    }
                }
            }

            // 2. Dự phòng VietQR theo đúng BIN + STK + số tiền + nội dung payOS cấp
            if (string.IsNullOrWhiteSpace(info.bin) || string.IsNullOrWhiteSpace(info.accountNumber)) yield break;
            string encodedDesc = UnityWebRequest.EscapeURL(info.description ?? "");
            string encodedName = UnityWebRequest.EscapeURL(info.accountName ?? "");
            string qrUrl = $"https://img.vietqr.io/image/{info.bin}-{info.accountNumber}-compact2.png?amount={info.amount}&addInfo={encodedDesc}&accountName={encodedName}";

            using (UnityWebRequest texReq = UnityWebRequestTexture.GetTexture(qrUrl))
            {
                texReq.timeout = 10;
                yield return texReq.SendWebRequest();
                if (texReq.result == UnityWebRequest.Result.Success)
                {
                    Texture2D tex = DownloadHandlerTexture.GetContent(texReq);
                    if (tex != null) onLoaded?.Invoke(tex);
                }
            }
        }

        private static PayOsOrderInfo MapOrderInfo(PayOsDataDto d)
        {
            return new PayOsOrderInfo
            {
                orderCode = d.orderCode,
                amount = d.amount,
                description = d.description,
                bin = d.bin,
                accountNumber = d.accountNumber,
                accountName = d.accountName,
                checkoutUrl = d.checkoutUrl,
                qrCodeRaw = d.qrCode,
                status = string.IsNullOrWhiteSpace(d.status) ? "PENDING" : d.status.ToUpperInvariant(),
                isDemoOrder = d.isDemoOrder
            };
        }

        private static long GenerateUniqueOrderCode()
        {
            // Tạo mã đơn hàng số nguyên dương duy nhất (9 chữ số, chuẩn payOS)
            long unixPart = DateTimeOffset.UtcNow.ToUnixTimeSeconds() % 1000000L;
            int randPart = UnityEngine.Random.Range(100, 999);
            return unixPart * 1000L + randPart;
        }

        public static string ComputePayOsSignature(int amount, string cancelUrl, string description, long orderCode, string returnUrl, string checksumKey)
        {
            string raw = $"amount={amount}&cancelUrl={cancelUrl}&description={description}&orderCode={orderCode}&returnUrl={returnUrl}";
            byte[] keyBytes = Encoding.UTF8.GetBytes(checksumKey);
            byte[] dataBytes = Encoding.UTF8.GetBytes(raw);
            using (HMACSHA256 hmac = new HMACSHA256(keyBytes))
            {
                byte[] hash = hmac.ComputeHash(dataBytes);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                {
                    sb.Append(hash[i].ToString("x2"));
                }
                return sb.ToString();
            }
        }
    }
}
