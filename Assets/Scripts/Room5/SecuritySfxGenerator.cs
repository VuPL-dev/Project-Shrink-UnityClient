using UnityEngine;

namespace ProjectShrink.Room5
{
    /// <summary>
    /// Tự tạo AudioClip SFX (Còi báo động, Tia Laser, Bíp mở khóa) bằng sóng âm C#
    /// mà không cần tải file .wav/.mp3 từ bên ngoài.
    /// </summary>
    public static class SecuritySfxGenerator
    {
        private static AudioClip s_alarmClip;
        private static AudioClip s_laserZapClip;
        private static AudioClip s_successClip;

        public static AudioClip GetAlarmSirenClip()
        {
            if (s_alarmClip != null) return s_alarmClip;
            int sampleRate = 22050;
            float duration = 1.4f;
            int count = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[count];
            float phase = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sampleRate;
                float freq = 540f + 320f * Mathf.Sin(t * Mathf.PI * 2f * 1.4f);
                phase += (2f * Mathf.PI * freq) / sampleRate;
                float env = Mathf.Min(1f, t * 10f) * Mathf.Min(1f, (duration - t) * 10f);
                data[i] = Mathf.Sin(phase) * 0.28f * env;
            }
            s_alarmClip = AudioClip.Create("SFX_SecurityAlarm", count, 1, sampleRate, false);
            s_alarmClip.SetData(data, 0);
            return s_alarmClip;
        }

        public static AudioClip GetLaserZapClip()
        {
            if (s_laserZapClip != null) return s_laserZapClip;
            int sampleRate = 22050;
            float duration = 0.28f;
            int count = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[count];
            float phase = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sampleRate;
                float freq = Mathf.Lerp(950f, 180f, t / duration);
                phase += (2f * Mathf.PI * freq) / sampleRate;
                float saw = 2f * ((phase / (2f * Mathf.PI)) % 1f) - 1f;
                float env = 1f - (t / duration);
                data[i] = saw * 0.30f * env;
            }
            s_laserZapClip = AudioClip.Create("SFX_LaserZap", count, 1, sampleRate, false);
            s_laserZapClip.SetData(data, 0);
            return s_laserZapClip;
        }

        public static AudioClip GetSuccessBeepClip()
        {
            if (s_successClip != null) return s_successClip;
            int sampleRate = 22050;
            float duration = 0.35f;
            int count = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[count];
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sampleRate;
                float freq = (t < 0.16f) ? 660f : 990f;
                float env = Mathf.Clamp01(1f - Mathf.Abs((t % 0.16f) - 0.08f) / 0.08f);
                data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.25f * env;
            }
            s_successClip = AudioClip.Create("SFX_SecuritySuccess", count, 1, sampleRate, false);
            s_successClip.SetData(data, 0);
            return s_successClip;
        }
    }
}
