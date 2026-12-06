using System;
using System.IO;
using UnityEngine;

/// <summary>
/// Bộ tổng hợp & phát Âm Thanh / Nhạc Nền cho Map 7 (Phòng Lõi Trung Tâm & Máy Phóng Đại):
/// - Tạo file nhạc .wav chuẩn PCM 16-bit lưu tại Assets/Resources/Audio/Map7/ (qua Editor Builder)
///   đồng thời hỗ trợ tổng hợp AudioClip trực tiếp ở Runtime nếu chưa bake file.
/// - Bao gồm:
///   1. ReactorAmbient   : Tiếng rền năng lượng trầm ấm của Phòng Lõi Trung Tâm
///   2. BossBattleMusic  : Nhạc nền chiến đấu Thủ Lĩnh Đột Biến kịch tính (tự tăng nhịp ở Phase 2)
///   3. VictoryFanfare   : Nhạc Cutscene Phóng Đại & Màn hình Chiến Thắng hào hùng
///   4. SFX Kích hoạt Trạm điện, Lắp Lõi, Gầm rú Phase 2 & Tia Phóng Đại
/// </summary>
public static class Map7AudioHelper
{
    private const int SampleRate = 22050;

    private static AudioClip cachedReactorLoop;
    private static AudioClip cachedBossLoop;
    private static AudioClip cachedVictoryClip;
    private static AudioClip cachedNodeActivateSfx;
    private static AudioClip cachedBossRoarSfx;
    private static AudioClip cachedMagnifyBeamSfx;

    public static AudioClip GetReactorAmbientClip()
    {
        if (cachedReactorLoop != null) return cachedReactorLoop;
        cachedReactorLoop = Resources.Load<AudioClip>("Audio/Map7/ReactorAmbient");
        if (cachedReactorLoop == null) cachedReactorLoop = SynthesizeReactorAmbient();
        return cachedReactorLoop;
    }

    public static AudioClip GetBossBattleClip()
    {
        if (cachedBossLoop != null) return cachedBossLoop;
        cachedBossLoop = Resources.Load<AudioClip>("Audio/Map7/BossBattleTheme");
        if (cachedBossLoop == null) cachedBossLoop = SynthesizeBossBattleLoop();
        return cachedBossLoop;
    }

    public static AudioClip GetVictoryFanfareClip()
    {
        if (cachedVictoryClip != null) return cachedVictoryClip;
        cachedVictoryClip = Resources.Load<AudioClip>("Audio/Map7/VictoryFanfare");
        if (cachedVictoryClip == null) cachedVictoryClip = SynthesizeVictoryFanfare();
        return cachedVictoryClip;
    }

    public static AudioClip GetNodeActivateSfx()
    {
        if (cachedNodeActivateSfx == null) cachedNodeActivateSfx = SynthesizeNodeActivateSfx();
        return cachedNodeActivateSfx;
    }

    public static AudioClip GetBossRoarSfx()
    {
        if (cachedBossRoarSfx == null) cachedBossRoarSfx = SynthesizeBossRoarSfx();
        return cachedBossRoarSfx;
    }

    public static AudioClip GetMagnifyBeamSfx()
    {
        if (cachedMagnifyBeamSfx == null) cachedMagnifyBeamSfx = SynthesizeMagnifyBeamSfx();
        return cachedMagnifyBeamSfx;
    }

    public static float[] BuildReactorSamples()
    {
        float duration = 4.0f;
        int count = Mathf.RoundToInt(SampleRate * duration);
        float[] data = new float[count];
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float lfo = 0.65f + 0.35f * Mathf.Sin(t * Mathf.PI * 0.5f);
            float sub = Mathf.Sin(2f * Mathf.PI * 55f * t) * 0.22f;
            float harm = Mathf.Sin(2f * Mathf.PI * 110f * t + Mathf.Sin(t * Mathf.PI) * 0.6f) * 0.12f;
            float shimmer = Mathf.Sin(2f * Mathf.PI * 220f * t) * 0.04f * Mathf.Sin(t * Mathf.PI * 1.5f);
            data[i] = Mathf.Clamp((sub + harm + shimmer) * lfo, -0.8f, 0.8f);
        }
        return data;
    }

    public static float[] BuildBossBattleSamples()
    {
        // Chu kỳ 8 giây (16 phách ở 120 BPM) với bassline D minor kịch tính + trống kick/snare + synth arpeggio
        float duration = 8.0f;
        int count = Mathf.RoundToInt(SampleRate * duration);
        float[] data = new float[count];

        float[] bassNotes =
        {
            73.42f, 73.42f, 87.31f, 73.42f,
            65.41f, 65.41f, 82.41f, 69.30f,
            73.42f, 73.42f, 98.00f, 87.31f,
            65.41f, 69.30f, 58.27f, 55.00f
        };

        float[] leadNotes =
        {
            293.66f, 349.23f, 440.00f, 349.23f, 329.63f, 293.66f, 261.63f, 293.66f,
            293.66f, 349.23f, 466.16f, 440.00f, 392.00f, 349.23f, 329.63f, 277.18f,
            293.66f, 440.00f, 587.33f, 523.25f, 466.16f, 440.00f, 392.00f, 349.23f,
            329.63f, 349.23f, 392.00f, 329.63f, 293.66f, 261.63f, 277.18f, 220.00f
        };

        uint rng = 13379u;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float beat = t * 2.0f; // 120 BPM -> 2 beats/sec
            int beatIdx = Mathf.FloorToInt(beat) % 16;
            float beatFrac = beat - Mathf.FloorToInt(beat);

            float eighth = t * 4.0f;
            int eighthIdx = Mathf.FloorToInt(eighth) % 32;
            float eighthFrac = eighth - Mathf.FloorToInt(eighth);

            // 1. Kick drum mỗi đầu phách
            float kickEnv = Mathf.Exp(-beatFrac * 14f);
            float kickFreq = Mathf.Lerp(42f, 135f, kickEnv);
            float kick = Mathf.Sin(2f * Mathf.PI * kickFreq * beatFrac) * kickEnv * 0.34f;

            // 2. Snare / Hi-hat điện tử ở phách lẻ
            rng = rng * 1664525u + 1013904223u;
            float noise = ((rng & 0xFFFF) / 32768f) - 1f;
            float snare = 0f;
            if (beatIdx % 2 == 1)
            {
                snare = noise * Mathf.Exp(-beatFrac * 18f) * 0.16f;
            }
            float hat = noise * Mathf.Exp(-eighthFrac * 36f) * 0.05f;

            // 3. Saw-Synth Bass mạnh mẽ
            float bf = bassNotes[beatIdx];
            float bassEnv = Mathf.Exp(-eighthFrac * 3.2f);
            float saw = (2f * ((t * bf) - Mathf.Floor(0.5f + t * bf)));
            float subSin = Mathf.Sin(2f * Mathf.PI * bf * t);
            float bass = (saw * 0.15f + subSin * 0.18f) * bassEnv;

            // 4. Lead Arpeggio căng thẳng
            float lf = leadNotes[eighthIdx];
            float leadEnv = Mathf.Exp(-eighthFrac * 4.5f);
            float sq = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * lf * t)) * 0.075f;
            float lead = (sq + Mathf.Sin(2f * Mathf.PI * lf * 2f * t) * 0.04f) * leadEnv;

            data[i] = Mathf.Clamp(kick + snare + hat + bass + lead, -0.88f, 0.88f);
        }
        return data;
    }

    public static float[] BuildVictoryFanfareSamples()
    {
        float duration = 5.5f;
        int count = Mathf.RoundToInt(SampleRate * duration);
        float[] data = new float[count];

        // Hợp âm chiến thắng C Major -> G Major -> A Minor -> F Major -> C Major hào hùng
        float[] melody = { 261.63f, 329.63f, 392.00f, 523.25f, 659.25f, 587.33f, 659.25f, 783.99f };
        float[] noteStarts = { 0.0f, 0.22f, 0.44f, 0.68f, 1.15f, 1.55f, 1.90f, 2.35f };
        float[] noteDurs = { 0.22f, 0.22f, 0.24f, 0.45f, 0.38f, 0.34f, 0.42f, 2.95f };

        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float sample = 0f;

            for (int n = 0; n < melody.Length; n++)
            {
                if (t >= noteStarts[n] && t <= noteStarts[n] + noteDurs[n])
                {
                    float nt = t - noteStarts[n];
                    float fadeOut = Mathf.Clamp01(1f - (nt / noteDurs[n]) * 0.65f);
                    float attack = Mathf.Clamp01(nt / 0.02f);
                    float f = melody[n];
                    float tone = Mathf.Sin(2f * Mathf.PI * f * t) * 0.22f
                               + Mathf.Sin(2f * Mathf.PI * f * 1.5f * t) * 0.08f
                               + Mathf.Sin(2f * Mathf.PI * f * 0.5f * t) * 0.12f;
                    sample += tone * attack * fadeOut;
                }
            }

            // Nền Pad C Major ấm sáng
            float padEnv = Mathf.Clamp01(t / 0.4f) * Mathf.Clamp01((duration - t) / 1.1f);
            float pad = (Mathf.Sin(2f * Mathf.PI * 130.81f * t)
                       + Mathf.Sin(2f * Mathf.PI * 196.00f * t)
                       + Mathf.Sin(2f * Mathf.PI * 261.63f * t)) * 0.07f * padEnv;

            data[i] = Mathf.Clamp(sample + pad, -0.85f, 0.85f);
        }
        return data;
    }

    private static AudioClip SynthesizeReactorAmbient()
    {
        float[] samples = BuildReactorSamples();
        AudioClip clip = AudioClip.Create("ReactorAmbient_Runtime", samples.Length, 1, SampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private static AudioClip SynthesizeBossBattleLoop()
    {
        float[] samples = BuildBossBattleSamples();
        AudioClip clip = AudioClip.Create("BossBattleTheme_Runtime", samples.Length, 1, SampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private static AudioClip SynthesizeVictoryFanfare()
    {
        float[] samples = BuildVictoryFanfareSamples();
        AudioClip clip = AudioClip.Create("VictoryFanfare_Runtime", samples.Length, 1, SampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private static AudioClip SynthesizeNodeActivateSfx()
    {
        int len = Mathf.RoundToInt(SampleRate * 0.75f);
        float[] data = new float[len];
        for (int i = 0; i < len; i++)
        {
            float t = i / (float)SampleRate;
            float freq = Mathf.Lerp(320f, 960f, t / 0.75f);
            float env = Mathf.Clamp01(1f - t / 0.75f);
            data[i] = (Mathf.Sin(2f * Mathf.PI * freq * t) * 0.28f + Mathf.Sin(2f * Mathf.PI * freq * 1.5f * t) * 0.14f) * env;
        }
        AudioClip clip = AudioClip.Create("NodeActivate_SFX", len, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip SynthesizeBossRoarSfx()
    {
        int len = Mathf.RoundToInt(SampleRate * 1.15f);
        float[] data = new float[len];
        uint rng = 98765u;
        for (int i = 0; i < len; i++)
        {
            float t = i / (float)SampleRate;
            rng = rng * 1664525u + 1013904223u;
            float n = ((rng & 0xFFFF) / 32768f) - 1f;
            float f = Mathf.Lerp(145f, 58f, t / 1.15f);
            float env = Mathf.Sin(Mathf.Clamp01(t / 1.15f) * Mathf.PI);
            data[i] = Mathf.Clamp((Mathf.Sin(2f * Mathf.PI * f * t) * 0.36f + n * 0.18f) * env, -0.85f, 0.85f);
        }
        AudioClip clip = AudioClip.Create("BossRoar_SFX", len, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip SynthesizeMagnifyBeamSfx()
    {
        int len = Mathf.RoundToInt(SampleRate * 2.6f);
        float[] data = new float[len];
        for (int i = 0; i < len; i++)
        {
            float t = i / (float)SampleRate;
            float p = t / 2.6f;
            float f = Mathf.Lerp(180f, 880f, p * p);
            float vibrato = Mathf.Sin(t * 24f) * 14f;
            float env = Mathf.Sin(Mathf.Clamp01(p) * Mathf.PI);
            data[i] = (Mathf.Sin(2f * Mathf.PI * (f + vibrato) * t) * 0.25f + Mathf.Sin(2f * Mathf.PI * f * 0.5f * t) * 0.16f) * env;
        }
        AudioClip clip = AudioClip.Create("MagnifyBeam_SFX", len, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    public static void WriteWavFile(string filePath, float[] samples)
    {
        string dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        int sampleCount = samples.Length;
        int byteRate = SampleRate * 2;
        int dataSize = sampleCount * 2;

        using (FileStream fs = new FileStream(filePath, FileMode.Create, FileAccess.Write))
        using (BinaryWriter bw = new BinaryWriter(fs))
        {
            bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
            bw.Write(36 + dataSize);
            bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
            bw.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
            bw.Write(16);
            bw.Write((short)1); // PCM
            bw.Write((short)1); // Mono
            bw.Write(SampleRate);
            bw.Write(byteRate);
            bw.Write((short)2); // BlockAlign
            bw.Write((short)16); // BitsPerSample
            bw.Write(System.Text.Encoding.ASCII.GetBytes("data"));
            bw.Write(dataSize);

            for (int i = 0; i < sampleCount; i++)
            {
                short pcm = (short)Mathf.RoundToInt(Mathf.Clamp(samples[i], -1f, 1f) * 32767f);
                bw.Write(pcm);
            }
        }
    }
}
