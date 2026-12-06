using UnityEngine;

namespace ProjectShrink.Room5
{
    /// <summary>
    /// Đèn an ninh xoay quét trang trí cho Map 5 (gắn lên denanninh.glb):
    /// - Chỉ xoay quét ánh sáng đỏ qua lại tạo không khí phòng an ninh, không kích hoạt còi báo động hay gọi quái.
    /// - Tự tắt đèn khi hoàn thành Nhiệm vụ 4 (Override Trạm An Ninh Trung Tâm).
    /// </summary>
    public class Room5LightScanner : MonoBehaviour
    {
        public float sweepAngle = 48f;
        public float sweepSpeed = 1.1f;
        public float detectRange = 0.85f;
        public float detectHalfAngle = 22f;
        public Light scanSpotLight;

        public bool IsDisabled { get; private set; }
        private Quaternion baseRotation;

        private void Start()
        {
            baseRotation = transform.rotation;
        }

        public void DisableScanner()
        {
            IsDisabled = true;
            if (scanSpotLight != null) scanSpotLight.enabled = false;
        }

        private void Update()
        {
            if (IsDisabled) return;

            float yaw = Mathf.Sin(Time.time * sweepSpeed) * sweepAngle;
            transform.rotation = baseRotation * Quaternion.Euler(0f, yaw, 0f);
        }
    }
}
