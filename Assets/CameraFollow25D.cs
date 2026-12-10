using UnityEngine;

/// <summary>
/// Camera 2.5D Little Nightmares:
/// - Giữ nguyên góc đặt sẵn hoặc bám mượt theo nhân vật bên trong không gian nội thất phòng.
/// - Hỗ trợ khóa biên Camera (useCameraBounds) để không lọt ra ngoài vách phòng hoặc chạm trần.
/// </summary>
public class CameraFollow25D : MonoBehaviour
{
    [Header("1. Target Nhân Vật")]
    public Transform target;

    [Header("2. Tự Động Lấy Góc Hiện Tại (Khuyên Dùng)")]
    [Tooltip("Tự động ghi nhớ vị trí và góc nhìn bạn vừa đặt trước khi bấm Play")]
    public bool lockCurrentSceneView = true;

    [Header("3. Độ Mượt (Smooth Damping)")]
    [Range(0.01f, 1f)]
    public float smoothSpeed = 0.08f;

    [Header("4. Thông Số Offset (Tự tính hoặc chỉnh tay)")]
    public Vector3 offset;
    public Vector3 fixedRotation;

    [Header("5. Khóa Biên Camera Nội Thất (Tùy chọn)")]
    public bool clampWithinRoom { get => useCameraBounds; set => useCameraBounds = value; }
    public bool clampInsideRoomWalls { get => useCameraBounds; set => useCameraBounds = value; }
    public bool useCameraBounds = false;
    public bool keepTargetVisibleWhenClamped = true;
    public Vector3 minCameraBounds = new Vector3(-100f, -100f, -100f);
    public Vector3 maxCameraBounds = new Vector3(100f, 100f, 100f);
    public float minCamX { get => minCameraBounds.x; set => minCameraBounds.x = value; }
    public float maxCamX { get => maxCameraBounds.x; set => maxCameraBounds.x = value; }
    public float minCamZ { get => minCameraBounds.z; set => minCameraBounds.z = value; }
    public float maxCamZ { get => maxCameraBounds.z; set => maxCameraBounds.z = value; }

    private Vector3 currentVelocity;
    private float stableTargetY;
    private bool hasStableY = false;
    private PlayerController cachedPlayerController;

    void Start()
    {
        if (target == null) return;

        stableTargetY = target.position.y;
        hasStableY = true;
        cachedPlayerController = target.GetComponent<PlayerController>();

        if (lockCurrentSceneView)
        {
            offset = transform.position - target.position;
            fixedRotation = transform.eulerAngles;
        }
        else
        {
            SnapImmediately();
        }
    }

    public void SnapImmediately()
    {
        if (target == null) return;
        currentVelocity = Vector3.zero;
        stableTargetY = target.position.y;
        hasStableY = true;
        Vector3 desired = target.position + offset;
        if (useCameraBounds)
        {
            desired.x = Mathf.Clamp(desired.x, minCameraBounds.x, maxCameraBounds.x);
            desired.y = Mathf.Clamp(desired.y, minCameraBounds.y, maxCameraBounds.y);
            desired.z = Mathf.Clamp(desired.z, minCameraBounds.z, maxCameraBounds.z);
        }
        transform.position = desired;
        ApplyLookOrFixedRotation(desired);
    }

    void LateUpdate()
    {
        if (target == null) return;

        if (!hasStableY)
        {
            stableTargetY = target.position.y;
            hasStableY = true;
        }

        if (cachedPlayerController == null)
            cachedPlayerController = target.GetComponent<PlayerController>();

        bool isGroundedNow = cachedPlayerController == null || cachedPlayerController.IsGrounded || cachedPlayerController.IsOnLadder;
        float dy = target.position.y - stableTargetY;
        // Chỉ cập nhật cao độ Camera khi nhân vật đứng trên mặt đất/leo thang (hoặc thay đổi tầng cao rõ rệt), không rung lắc khi nhảy!
        if (isGroundedNow || dy < -0.04f || dy > 0.38f)
        {
            stableTargetY = Mathf.Lerp(stableTargetY, target.position.y, isGroundedNow ? 12f * Time.unscaledDeltaTime : 6f * Time.unscaledDeltaTime);
        }

        Vector3 trackedPos = new Vector3(target.position.x, stableTargetY, target.position.z);
        Vector3 desiredPosition = trackedPos + offset;
        if (useCameraBounds)
        {
            desiredPosition.x = Mathf.Clamp(desiredPosition.x, minCameraBounds.x, maxCameraBounds.x);
            desiredPosition.y = Mathf.Clamp(desiredPosition.y, minCameraBounds.y, maxCameraBounds.y);
            desiredPosition.z = Mathf.Clamp(desiredPosition.z, minCameraBounds.z, maxCameraBounds.z);
        }

        transform.position = Vector3.SmoothDamp(transform.position, desiredPosition, ref currentVelocity, smoothSpeed);
        ApplyLookOrFixedRotation(transform.position);
    }

    private void ApplyLookOrFixedRotation(Vector3 camPos)
    {
        if (useCameraBounds && keepTargetVisibleWhenClamped && target != null)
        {
            Vector3 unClamped = target.position + offset;
            if ((camPos - unClamped).sqrMagnitude > 0.0004f)
            {
                Vector3 toTarget = (target.position + Vector3.up * 0.04f) - camPos;
                if (toTarget.sqrMagnitude > 0.0001f)
                {
                    Quaternion lookRot = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
                    Vector3 lookEuler = lookRot.eulerAngles;
                    transform.eulerAngles = new Vector3(
                        Mathf.LerpAngle(fixedRotation.x, lookEuler.x, 0.55f),
                        Mathf.LerpAngle(fixedRotation.y, lookEuler.y, 0.35f),
                        0f);
                    return;
                }
            }
        }
        transform.eulerAngles = fixedRotation;
    }
}
