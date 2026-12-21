using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectShrink.Audio
{
    /// <summary>
    /// Thư viện tổng hợp & nạp Âm Thanh Phản Hồi (Win theo từng Ending 1–4, Lose Độc/3 Mạng/Hết giờ,
    /// Nhảy mượt, Tiếp đất, Checkpoint, Báo động Độc/Mất mạng, Uống Thuốc Giải Độc & Hóa Lớn, Nhặt USB).
    /// Ưu tiên nạp file trong Resources/Audio/Feedback/ nếu có và tự động tổng hợp PCM ở Runtime (0 phụ thuộc).
    /// </summary>
    public static class AudioFeedbackLibrary
    {
        private const int SampleRate = 22050;
        private static readonly Dictionary<string, AudioClip> s_cache = new Dictionary<string, AudioClip>(24);

        public static AudioClip GetJumpClip() => GetOrBuild("Feedback_Jump", "Audio/Feedback/SFX_Jump", SynthesizeJump);
        public static AudioClip GetLandClip() => GetOrBuild("Feedback_Land", "Audio/Feedback/SFX_Land", SynthesizeLand);

        public static AudioClip GetCheckpointClip() => GetOrBuild("Feedback_Checkpoint", "Audio/Feedback/SFX_Checkpoint", SynthesizeCheckpoint);
        public static AudioClip GetPoisonAlertClip() => GetOrBuild("Feedback_PoisonAlert", "Audio/Feedback/SFX_PoisonAlert", SynthesizePoisonAlert);
        public static AudioClip GetLifeLostAlarmClip() => GetOrBuild("Feedback_LifeLost", "Audio/Feedback/SFX_LifeLost", SynthesizeLifeLost);
        public static AudioClip GetDrinkAntidoteClip() => GetOrBuild("Feedback_DrinkAntidote", "Audio/Feedback/SFX_DrinkAntidote", SynthesizeDrinkAntidote);
        public static AudioClip GetGiantAntidoteGrowClip() => GetOrBuild("Feedback_GiantGrow", "Audio/Feedback/SFX_GiantGrow", SynthesizeGiantAntidoteGrow);
        public static AudioClip GetUsbPickupClip() => GetOrBuild("Feedback_UsbPickup", "Audio/Feedback/SFX_UsbPickup", SynthesizeUsbPickup);

        public static AudioClip GetMapVictorySfx() => GetOrBuild("Feedback_MapVictory", "Audio/Feedback/SFX_MapVictory", SynthesizeMapVictory);

        public static AudioClip GetEndingWinSfx(int endingNumber)
        {
            int num = Mathf.Clamp(endingNumber, 1, 4);
            return GetOrBuild($"Feedback_Win_E{num}", $"Audio/Feedback/SFX_Win_Ending{num}", () => SynthesizeEndingWinSfx(num));
        }

        public static AudioClip GetEndingWinBgm(int endingNumber)
        {
            int num = Mathf.Clamp(endingNumber, 1, 4);
            return GetOrBuild($"Feedback_WinBgm_E{num}", $"Audio/Feedback/BGM_Win_Ending{num}", () => SynthesizeEndingWinBgm(num));
        }

        public static AudioClip GetLoseSfx(bool isTimeout)
        {
            string key = isTimeout ? "Feedback_Lose_Timeout" : "Feedback_Lose_Poison";
            string res = isTimeout ? "Audio/Feedback/SFX_Lose_Timeout" : "Audio/Feedback/SFX_Lose_Poison";
            return GetOrBuild(key, res, () => SynthesizeLoseSfx(isTimeout));
        }

        public static AudioClip GetLoseBgm()
        {
            return GetOrBuild("Feedback_LoseBgm", "Audio/Feedback/BGM_Lose", SynthesizeLoseBgm);
        }

        private static AudioClip GetOrBuild(string cacheKey, string resourcePath, Func<AudioClip> builder)
        {
            if (s_cache.TryGetValue(cacheKey, out AudioClip cached) && cached != null)
                return cached;

            AudioClip fromRes = Resources.Load<AudioClip>(resourcePath);
            if (fromRes != null)
            {
                s_cache[cacheKey] = fromRes;
                return fromRes;
            }

            AudioClip built = builder();
            s_cache[cacheKey] = built;
            return built;
        }

        private static AudioClip CreateClip(string name, float[] data)
        {
            // Khử click ở 2 đầu clip để nối vòng lặp và phát đơn êm tuyệt đối
            int fadeSamples = Mathf.Min(110, data.Length / 10);
            for (int i = 0; i < fadeSamples; i++)
            {
                float w = i / (float)Mathf.Max(1, fadeSamples);
                data[i] *= w;
                data[data.Length - 1 - i] *= w;
            }

            AudioClip clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        // =====================================================================
        // 1. NHẢY & TIẾP ĐẤT (GỌN, SẠCH, PHẢN HỒI TỨC THÌ — KHÔNG RÈ/DÀI)
        // =====================================================================
        private static AudioClip SynthesizeJump()
        {
            float dur = 0.17f;
            int len = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[len];
            float phase = 0f;
            uint rng = 42197u;

            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float p = t / dur;
                float freq = Mathf.Lerp(170f, 520f, Mathf.Pow(p, 0.72f));
                phase += (2f * Mathf.PI * freq) / SampleRate;

                rng = rng * 1664525u + 1013904223u;
                float airNoise = (((rng & 0xFFFF) / 32768f) - 1f) * Mathf.Exp(-p * 7.5f) * 0.08f;

                float env = Mathf.Clamp01(t / 0.012f) * Mathf.Pow(Mathf.Clamp01(1f - p), 1.45f);
                float tone = Mathf.Sin(phase) * 0.42f + Mathf.Sin(phase * 2f) * 0.10f;
                data[i] = Mathf.Clamp((tone * env) + airNoise, -0.78f, 0.78f);
            }
            return CreateClip("SFX_Jump_Clean", data);
        }

        private static AudioClip SynthesizeLand()
        {
            float dur = 0.10f;
            int len = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[len];
            float phase = 0f;
            uint rng = 19873u;

            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float p = t / dur;
                float freq = Mathf.Lerp(120f, 52f, p);
                phase += (2f * Mathf.PI * freq) / SampleRate;

                rng = rng * 1664525u + 1013904223u;
                float thudNoise = (((rng & 0xFFFF) / 32768f) - 1f) * Mathf.Exp(-p * 12f) * 0.10f;

                float env = Mathf.Clamp01(t / 0.008f) * Mathf.Exp(-p * 6.5f);
                float tone = Mathf.Sin(phase) * 0.36f;
                data[i] = Mathf.Clamp(tone * env + thudNoise, -0.70f, 0.70f);
            }
            return CreateClip("SFX_Land_Soft", data);
        }

        // =====================================================================
        // 2. SFX CƠ CHẾ MỚI (CHECKPOINT / ĐỘC-MẤT MẠNG / GIẢI ĐỘC-HÓA LỚN / USB)
        // =====================================================================
        private static AudioClip SynthesizeCheckpoint()
        {
            float dur = 0.65f;
            int len = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[len];

            float[] freqs = { 587.33f, 880.00f, 1174.66f };
            float[] starts = { 0.00f, 0.10f, 0.21f };
            float[] durs = { 0.22f, 0.24f, 0.42f };

            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float s = 0f;
                for (int n = 0; n < freqs.Length; n++)
                {
                    if (t >= starts[n] && t <= starts[n] + durs[n])
                    {
                        float nt = t - starts[n];
                        float env = Mathf.Clamp01(nt / 0.015f) * Mathf.Exp(-nt * (n == 2 ? 4.2f : 7.0f));
                        s += (Mathf.Sin(2f * Mathf.PI * freqs[n] * t) * 0.26f
                            + Mathf.Sin(2f * Mathf.PI * freqs[n] * 2f * t) * 0.08f) * env;
                    }
                }
                // Xung kích hoạt ấm ở đáy
                s += Mathf.Sin(2f * Mathf.PI * 146.83f * t) * Mathf.Exp(-t * 6.5f) * 0.16f;
                data[i] = Mathf.Clamp(s, -0.82f, 0.82f);
            }
            return CreateClip("SFX_Checkpoint_Save", data);
        }

        private static AudioClip SynthesizePoisonAlert()
        {
            float dur = 0.44f;
            int len = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[len];

            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                // 2 tiếng bíp báo động sinh học ngắn: [0.00-0.15] và [0.22-0.40]
                float pulse1 = (t < 0.16f) ? Mathf.Sin((t / 0.16f) * Mathf.PI) : 0f;
                float pulse2 = (t >= 0.21f && t < 0.41f) ? Mathf.Sin(((t - 0.21f) / 0.20f) * Mathf.PI) : 0f;
                float env = Mathf.Max(pulse1, pulse2);

                float fHigh = (t >= 0.21f) ? 740f : 622.25f;
                float wave = Mathf.Sin(2f * Mathf.PI * fHigh * t) * 0.24f
                           + Mathf.Sin(2f * Mathf.PI * (fHigh * 1.414f) * t) * 0.08f
                           + Mathf.Sin(2f * Mathf.PI * 155f * t) * 0.14f;
                data[i] = Mathf.Clamp(wave * env, -0.78f, 0.78f);
            }
            return CreateClip("SFX_Poison_Alert", data);
        }

        private static AudioClip SynthesizeLifeLost()
        {
            float dur = 0.74f;
            int len = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[len];

            float[] freqs = { 440.00f, 349.23f, 220.00f };
            float[] starts = { 0.00f, 0.16f, 0.34f };
            float[] durs = { 0.18f, 0.20f, 0.40f };

            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float s = 0f;
                for (int n = 0; n < freqs.Length; n++)
                {
                    if (t >= starts[n] && t <= starts[n] + durs[n])
                    {
                        float nt = t - starts[n];
                        float env = Mathf.Clamp01(nt / 0.015f) * Mathf.Exp(-nt * 4.5f);
                        s += (Mathf.Sin(2f * Mathf.PI * freqs[n] * t) * 0.24f
                            + Mathf.Sin(2f * Mathf.PI * freqs[n] * 0.5f * t) * 0.16f) * env;
                    }
                }
                data[i] = Mathf.Clamp(s, -0.82f, 0.82f);
            }
            return CreateClip("SFX_LifeLost_Alarm", data);
        }

        private static AudioClip SynthesizeDrinkAntidote()
        {
            float dur = 0.56f;
            int len = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[len];
            float phase = 0f;

            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float s = 0f;

                // Tiếng uống / sủi bọt thanh lọc (0 -> 0.24s)
                if (t < 0.25f)
                {
                    float p = t / 0.25f;
                    float gulpFreq = Mathf.Lerp(210f, 440f, p) + Mathf.Sin(t * 75f) * 45f;
                    phase += (2f * Mathf.PI * gulpFreq) / SampleRate;
                    float gEnv = Mathf.Sin(p * Mathf.PI);
                    s += Mathf.Sin(phase) * 0.26f * gEnv;
                }

                // Chuông thanh khiết giảm độc (0.18s -> 0.56s)
                if (t >= 0.18f)
                {
                    float nt = t - 0.18f;
                    float env = Mathf.Clamp01(nt / 0.02f) * Mathf.Exp(-nt * 6.0f);
                    s += (Mathf.Sin(2f * Mathf.PI * 523.25f * t) * 0.18f
                        + Mathf.Sin(2f * Mathf.PI * 783.99f * t) * 0.18f) * env;
                }

                data[i] = Mathf.Clamp(s, -0.80f, 0.80f);
            }
            return CreateClip("SFX_DrinkAntidote", data);
        }

        private static AudioClip SynthesizeGiantAntidoteGrow()
        {
            float dur = 1.42f;
            int len = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[len];
            float swellPhase = 0f;

            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float s = 0f;

                // 1. Tiếng uống bình thuốc (0 -> 0.26s)
                if (t < 0.26f)
                {
                    float p = t / 0.26f;
                    float gulp = Mathf.Sin(2f * Mathf.PI * (220f + p * 180f + Mathf.Sin(t * 70f) * 35f) * t);
                    s += gulp * 0.24f * Mathf.Sin(p * Mathf.PI);
                }

                // 2. Năng lượng Hóa Lớn dâng trào đồng bộ TransformToOriginalSize (0.18s -> 1.18s)
                if (t >= 0.16f && t <= 1.25f)
                {
                    float gp = Mathf.Clamp01((t - 0.16f) / 1.09f);
                    float freq = Mathf.Lerp(130.81f, 523.25f, gp * gp * 0.85f + gp * 0.15f);
                    swellPhase += (2f * Mathf.PI * freq) / SampleRate;
                    float gEnv = Mathf.Clamp01(gp / 0.15f) * Mathf.Clamp01((1.25f - t) / 0.22f);
                    s += (Mathf.Sin(swellPhase) * 0.24f + Mathf.Sin(swellPhase * 1.5f) * 0.12f) * gEnv;
                }

                // 3. Hợp âm tỏa sáng đạt kích thước người thật (0.78s -> 1.42s)
                if (t >= 0.78f)
                {
                    float nt = t - 0.78f;
                    float env = Mathf.Clamp01(nt / 0.03f) * Mathf.Exp(-nt * 3.8f);
                    s += (Mathf.Sin(2f * Mathf.PI * 523.25f * t) * 0.14f
                        + Mathf.Sin(2f * Mathf.PI * 659.25f * t) * 0.14f
                        + Mathf.Sin(2f * Mathf.PI * 783.99f * t) * 0.14f
                        + Mathf.Sin(2f * Mathf.PI * 1046.50f * t) * 0.10f) * env;
                }

                data[i] = Mathf.Clamp(s, -0.84f, 0.84f);
            }
            return CreateClip("SFX_GiantAntidoteGrow", data);
        }

        private static AudioClip SynthesizeUsbPickup()
        {
            float dur = 0.78f;
            int len = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[len];

            float[] notes = { 659.25f, 830.61f, 987.77f, 1318.51f }; // E5 - G#5 - B5 - E6
            float[] starts = { 0.00f, 0.09f, 0.18f, 0.28f };
            float[] durs = { 0.16f, 0.16f, 0.18f, 0.48f };

            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float s = 0f;
                for (int n = 0; n < notes.Length; n++)
                {
                    if (t >= starts[n] && t <= starts[n] + durs[n])
                    {
                        float nt = t - starts[n];
                        float env = Mathf.Clamp01(nt / 0.01f) * Mathf.Exp(-nt * (n == 3 ? 4.4f : 8.5f));
                        s += (Mathf.Sin(2f * Mathf.PI * notes[n] * t) * 0.25f
                            + Mathf.Sin(2f * Mathf.PI * notes[n] * 2f * t) * 0.07f) * env;
                    }
                }
                data[i] = Mathf.Clamp(s, -0.82f, 0.82f);
            }
            return CreateClip("SFX_UsbPickup", data);
        }

        // =====================================================================
        // 3. WIN SFX & BGM RIÊNG CHO TỪNG ENDING (1 -> 4) + MAP CLEAR
        // =====================================================================
        private static AudioClip SynthesizeMapVictory()
        {
            float dur = 1.35f;
            int len = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[len];
            float[] notes = { 392.00f, 493.88f, 587.33f, 783.99f };
            float[] starts = { 0.00f, 0.14f, 0.28f, 0.44f };
            float[] durs = { 0.20f, 0.20f, 0.22f, 0.88f };

            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float s = 0f;
                for (int n = 0; n < notes.Length; n++)
                {
                    if (t >= starts[n] && t <= starts[n] + durs[n])
                    {
                        float nt = t - starts[n];
                        float env = Mathf.Clamp01(nt / 0.015f) * Mathf.Exp(-nt * (n == 3 ? 2.6f : 5.5f));
                        s += (Mathf.Sin(2f * Mathf.PI * notes[n] * t) * 0.24f
                            + Mathf.Sin(2f * Mathf.PI * notes[n] * 1.5f * t) * 0.07f) * env;
                    }
                }
                data[i] = Mathf.Clamp(s, -0.80f, 0.80f);
            }
            return CreateClip("SFX_MapVictory", data);
        }

        private static AudioClip SynthesizeEndingWinSfx(int endingNum)
        {
            float[] notes;
            float[] starts;
            float[] durs;
            float padRoot;

            switch (endingNum)
            {
                case 1: // Ending 1: True Ending (C Major hào hùng rực rỡ)
                    notes = new[] { 261.63f, 329.63f, 392.00f, 523.25f, 659.25f, 783.99f, 1046.50f };
                    starts = new[] { 0.00f, 0.14f, 0.28f, 0.44f, 0.70f, 0.96f, 1.24f };
                    durs = new[] { 0.24f, 0.24f, 0.24f, 0.34f, 0.34f, 0.38f, 1.95f };
                    padRoot = 130.81f;
                    break;
                case 2: // Ending 2: Antidote Survival (G Major ấm áp nhẹ nhõm)
                    notes = new[] { 392.00f, 493.88f, 587.33f, 739.99f, 783.99f };
                    starts = new[] { 0.00f, 0.18f, 0.36f, 0.58f, 0.88f };
                    durs = new[] { 0.28f, 0.28f, 0.32f, 0.40f, 1.85f };
                    padRoot = 196.00f;
                    break;
                case 3: // Ending 3: Data Sacrifice (A Minor -> E Suspended bi tráng dữ liệu)
                    notes = new[] { 440.00f, 523.25f, 659.25f, 587.33f, 659.25f };
                    starts = new[] { 0.00f, 0.20f, 0.42f, 0.68f, 0.96f };
                    durs = new[] { 0.30f, 0.30f, 0.36f, 0.36f, 1.75f };
                    padRoot = 110.00f;
                    break;
                default: // Ending 4: Incomplete Escape (D Minor căng thẳng hồi hộp)
                    notes = new[] { 293.66f, 349.23f, 440.00f, 392.00f, 440.00f };
                    starts = new[] { 0.00f, 0.20f, 0.42f, 0.66f, 0.94f };
                    durs = new[] { 0.28f, 0.28f, 0.34f, 0.34f, 1.55f };
                    padRoot = 146.83f;
                    break;
            }

            float dur = starts[starts.Length - 1] + durs[durs.Length - 1] + 0.15f;
            int len = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[len];

            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float s = 0f;
                for (int n = 0; n < notes.Length; n++)
                {
                    if (t >= starts[n] && t <= starts[n] + durs[n])
                    {
                        float nt = t - starts[n];
                        float env = Mathf.Clamp01(nt / 0.02f) * Mathf.Clamp01(1f - nt / durs[n] * 0.72f);
                        s += (Mathf.Sin(2f * Mathf.PI * notes[n] * t) * 0.21f
                            + Mathf.Sin(2f * Mathf.PI * notes[n] * 1.5f * t) * 0.07f
                            + Mathf.Sin(2f * Mathf.PI * notes[n] * 0.5f * t) * 0.10f) * env;
                    }
                }

                float padEnv = Mathf.Clamp01(t / 0.25f) * Mathf.Clamp01((dur - t) / 0.6f);
                s += (Mathf.Sin(2f * Mathf.PI * padRoot * t) + Mathf.Sin(2f * Mathf.PI * padRoot * 1.5f * t) * 0.6f) * 0.09f * padEnv;
                data[i] = Mathf.Clamp(s, -0.84f, 0.84f);
            }
            return CreateClip($"SFX_Win_Ending{endingNum}", data);
        }

        private static AudioClip SynthesizeEndingWinBgm(int endingNum)
        {
            // Vòng lặp 8.0s liền mạch (16 nhịp ở 120 BPM) với màu âm khác biệt hoàn toàn cho từng Ending
            float dur = 8.0f;
            int len = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[len];

            float[] chordRoots;
            float[] leadScale;
            float thirdRatio;

            switch (endingNum)
            {
                case 1: // C -> G -> Am -> F (rực rỡ, chiến thắng)
                    chordRoots = new[] { 130.81f, 98.00f, 110.00f, 87.31f };
                    leadScale = new[] { 523.25f, 659.25f, 783.99f, 1046.50f, 783.99f, 659.25f, 587.33f, 523.25f };
                    thirdRatio = 1.25f;
                    break;
                case 2: // G -> D -> Em -> C (nhẹ nhõm, chữa lành)
                    chordRoots = new[] { 98.00f, 146.83f, 164.81f, 130.81f };
                    leadScale = new[] { 392.00f, 493.88f, 587.33f, 739.99f, 587.33f, 493.88f, 440.00f, 392.00f };
                    thirdRatio = 1.25f;
                    break;
                case 3: // Am -> F -> Dm -> E (bi tráng, hy sinh)
                    chordRoots = new[] { 110.00f, 87.31f, 146.83f, 164.81f };
                    leadScale = new[] { 440.00f, 523.25f, 659.25f, 587.33f, 523.25f, 440.00f, 392.00f, 440.00f };
                    thirdRatio = 1.1892f;
                    break;
                default: // Dm -> Bb -> Gm -> A (bí ẩn, còn dang dở)
                    chordRoots = new[] { 146.83f, 116.54f, 98.00f, 110.00f };
                    leadScale = new[] { 293.66f, 349.23f, 440.00f, 392.00f, 349.23f, 329.63f, 293.66f, 261.63f };
                    thirdRatio = 1.1892f;
                    break;
            }

            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                int bar = Mathf.FloorToInt(t / 2.0f) % 4;
                float barFrac = (t - bar * 2.0f) / 2.0f;

                float root = chordRoots[bar];
                float padEnv = 0.72f + 0.28f * Mathf.Sin(barFrac * Mathf.PI);
                float pad = (Mathf.Sin(2f * Mathf.PI * root * t) * 0.20f
                           + Mathf.Sin(2f * Mathf.PI * root * thirdRatio * 2f * t) * 0.11f
                           + Mathf.Sin(2f * Mathf.PI * root * 1.5f * 2f * t) * 0.10f) * padEnv;

                float stepPos = t * 2.0f; // 2 nốt/giây
                int noteIdx = Mathf.FloorToInt(stepPos) % leadScale.Length;
                float noteFrac = stepPos - Mathf.FloorToInt(stepPos);
                float leadFreq = leadScale[noteIdx];
                float leadEnv = Mathf.Clamp01(noteFrac / 0.04f) * Mathf.Exp(-noteFrac * 3.4f);
                float lead = (Mathf.Sin(2f * Mathf.PI * leadFreq * t) * 0.16f
                            + Mathf.Sin(2f * Mathf.PI * leadFreq * 2f * t) * 0.04f) * leadEnv;

                // Nhịp trống mềm chỉ có ở Ending 1 & 2
                float pulse = 0f;
                if (endingNum <= 2)
                {
                    float beatFrac = (t * 2.0f) - Mathf.FloorToInt(t * 2.0f);
                    pulse = Mathf.Sin(2f * Mathf.PI * 58f * beatFrac) * Mathf.Exp(-beatFrac * 11f) * 0.14f;
                }

                data[i] = Mathf.Clamp(pad + lead + pulse, -0.78f, 0.78f);
            }
            return CreateClip($"BGM_Win_Ending{endingNum}", data);
        }

        // =====================================================================
        // 4. LOSE SFX & BGM (CHẾT HẾT 3 MẠNG / 100% ĐỘC / HẾT GIỜ)
        // =====================================================================
        private static AudioClip SynthesizeLoseSfx(bool isTimeout)
        {
            float dur = isTimeout ? 2.15f : 2.55f;
            int len = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[len];

            float[] notes = isTimeout
                ? new[] { 587.33f, 523.25f, 440.00f, 349.23f, 220.00f }
                : new[] { 392.00f, 349.23f, 311.13f, 261.63f, 196.00f };
            float[] starts = { 0.00f, 0.28f, 0.58f, 0.90f, 1.24f };
            float[] durs = { 0.30f, 0.32f, 0.34f, 0.38f, 1.20f };

            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float s = 0f;

                for (int n = 0; n < notes.Length; n++)
                {
                    if (t >= starts[n] && t <= starts[n] + durs[n])
                    {
                        float nt = t - starts[n];
                        float env = Mathf.Clamp01(nt / 0.018f) * Mathf.Exp(-nt * (n == 4 ? 1.8f : 3.8f));
                        s += (Mathf.Sin(2f * Mathf.PI * notes[n] * t) * 0.22f
                            + Mathf.Sin(2f * Mathf.PI * notes[n] * 0.5f * t) * 0.14f) * env;
                    }
                }

                // Tiếng còi cảnh báo nhỏ khi hết giờ ở 0.5s đầu
                if (isTimeout && t < 0.6f)
                {
                    float b = Mathf.Sin(t * Mathf.PI * 10f) > 0f ? 1f : 0f;
                    s += Mathf.Sin(2f * Mathf.PI * 784f * t) * 0.09f * b * Mathf.Clamp01(1f - t / 0.6f);
                }

                data[i] = Mathf.Clamp(s, -0.82f, 0.82f);
            }
            return CreateClip(isTimeout ? "SFX_Lose_Timeout" : "SFX_Lose_Poison", data);
        }

        private static AudioClip SynthesizeLoseBgm()
        {
            float dur = 8.0f;
            int len = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[len];

            float[] roots = { 73.42f, 65.41f, 58.27f, 55.00f }; // Dm -> C -> Bb -> A trầm buồn
            float[] bellNotes = { 293.66f, 261.63f, 233.08f, 220.00f };

            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                int bar = Mathf.FloorToInt(t / 2.0f) % 4;
                float barFrac = (t - bar * 2.0f) / 2.0f;

                float root = roots[bar];
                float droneEnv = 0.68f + 0.32f * Mathf.Sin(barFrac * Mathf.PI);
                float drone = (Mathf.Sin(2f * Mathf.PI * root * t) * 0.20f
                             + Mathf.Sin(2f * Mathf.PI * root * 1.1892f * 2f * t) * 0.09f) * droneEnv;

                float bellEnv = Mathf.Clamp01(barFrac / 0.04f) * Mathf.Exp(-barFrac * 3.8f);
                float bell = Mathf.Sin(2f * Mathf.PI * bellNotes[bar] * t) * 0.14f * bellEnv;

                data[i] = Mathf.Clamp(drone + bell, -0.74f, 0.74f);
            }
            return CreateClip("BGM_Lose_Dark", data);
        }
    }
}
