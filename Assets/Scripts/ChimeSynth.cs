using UnityEngine;

// 运行时合成的音频（不依赖任何音频资源）：
//   GetClearClip(level) —— 每关通关的奖励音乐：五声音阶钟琴琶音 + 柔和垫音，逐关移调，越往后越明亮
//   TickClip / WrongClip —— 按键轻响 / 打错提示音
public static class ChimeSynth
{
    const int SampleRate = 44100;
    static readonly AudioClip[] clearClips = new AudioClip[9];
    static AudioClip tickClip, wrongClip, failClip, launchClip, boomClip;

    public static AudioClip TickClip
    {
        get { if (tickClip == null) tickClip = MakeTick(); return tickClip; }
    }

    public static AudioClip WrongClip
    {
        get { if (wrongClip == null) wrongClip = MakeWrong(); return wrongClip; }
    }

    // 倒计时结束的失败音乐（下行小调）
    public static AudioClip FailClip
    {
        get { if (failClip == null) failClip = MakeFail(); return failClip; }
    }

    // 导弹发射"咻"
    public static AudioClip LaunchClip
    {
        get { if (launchClip == null) launchClip = MakeLaunch(); return launchClip; }
    }

    // 导弹命中爆炸"轰"
    public static AudioClip BoomClip
    {
        get { if (boomClip == null) boomClip = MakeBoom(); return boomClip; }
    }

    public static AudioClip GetClearClip(int level)
    {
        int lv = Mathf.Clamp(level, 0, clearClips.Length - 1);
        if (clearClips[lv] == null) clearClips[lv] = MakeClear(lv);
        return clearClips[lv];
    }

    static AudioClip MakeClear(int level)
    {
        // 大调五声音阶（宫商角徵羽）
        int[] scale = { 0, 2, 4, 7, 9, 12, 14, 16, 19 };
        // 每关移调：C 大调起，逐关升高两个半音
        float root = 261.63f * Mathf.Pow(2f, (level * 2) / 12f);
        // 旋律（音阶下标）、起始时间、余韵时长
        int[] melody = { 0, 2, 4, 2, 5, 4, 6, 7 };
        float[] start = { 0.00f, 0.11f, 0.22f, 0.35f, 0.46f, 0.60f, 0.73f, 0.88f };
        float[] dur = { 0.9f, 0.9f, 0.9f, 0.9f, 0.9f, 1.0f, 1.1f, 1.6f };
        float total = 2.5f;
        int n = Mathf.CeilToInt(total * SampleRate);
        float[] data = new float[n];

        // 1) 钟琴旋律
        for (int k = 0; k < melody.Length; k++)
        {
            float f = root * Mathf.Pow(2f, scale[melody[k]] / 12f);
            AddBell(data, start[k], dur[k], f, 0.42f);
            // 高八度轻叠音，增加晶莹感
            AddBell(data, start[k], dur[k] * 0.6f, f * 2f, 0.10f);
        }
        // 2) 柔和垫音（根音 + 五度 + 八度）
        AddPad(data, 0.02f, 1.9f, root, 0.11f);
        AddPad(data, 0.02f, 1.9f, root * 1.5f, 0.07f);
        AddPad(data, 0.02f, 1.9f, root * 2f, 0.06f);
        // 3) 尾部淡出 + 归一化（避免爆音）
        int fadeN = (int)(0.25f * SampleRate);
        for (int i = 0; i < fadeN; i++)
        {
            float g = (float)i / fadeN;
            data[n - 1 - i] *= g;
        }
        Normalize(data, 0.86f);

        AudioClip clip = AudioClip.Create("ClearJingle_" + level, n, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    static void AddBell(float[] data, float t0, float dur, float freq, float amp)
    {
        int i0 = Mathf.Max(0, (int)(t0 * SampleRate));
        int len = Mathf.Min(data.Length - i0, (int)(dur * SampleRate));
        if (len <= 0) return;
        // 泛音列：基音 + 八度 + 十二度 + 高次泛音（钟琴/八音盒质感）
        float[] ratio = { 1f, 2f, 3f, 4.02f, 5.4f };
        float[] pamp = { 1f, 0.34f, 0.14f, 0.07f, 0.035f };
        float[] decay = { 3.0f, 4.6f, 6.4f, 8.5f, 11f };
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float att = Mathf.Clamp01(t / 0.006f);
            float v = 0f;
            for (int p = 0; p < ratio.Length; p++)
            {
                float w = 2f * Mathf.PI * freq * ratio[p] * t;
                v += Mathf.Sin(w) * pamp[p] * Mathf.Exp(-t * decay[p]);
            }
            // 轻微颤动让余韵更"活"
            v *= 1f + 0.05f * Mathf.Sin(2f * Mathf.PI * 5.2f * t);
            data[i0 + i] += v * amp * att;
        }
    }

    static void AddPad(float[] data, float t0, float dur, float freq, float amp)
    {
        int i0 = Mathf.Max(0, (int)(t0 * SampleRate));
        int len = Mathf.Min(data.Length - i0, (int)(dur * SampleRate));
        if (len <= 0) return;
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / SampleRate;
            float att = Mathf.Clamp01(t / 0.18f);
            float rel = 1f - Mathf.Clamp01((t - (dur - 0.35f)) / 0.35f);
            float env = att * rel * Mathf.Exp(-t * 0.9f);
            float w = 2f * Mathf.PI * freq * t;
            float v = Mathf.Sin(w) + 0.18f * Mathf.Sin(2f * w) + 0.06f * Mathf.Sin(3f * w);
            // 轻微失谐叠层，听感更暖
            v += 0.5f * Mathf.Sin(2f * Mathf.PI * freq * 1.004f * t);
            data[i0 + i] += v * amp * 0.66f * env;
        }
    }

    static AudioClip MakeFail()
    {
        // 下行三音 + 低音收尾
        float[] freqs = { 392.0f, 311.1f, 261.6f, 196.0f };
        float[] starts = { 0.00f, 0.20f, 0.40f, 0.66f };
        float total = 1.8f;
        float[] data = new float[(int)(total * SampleRate)];
        for (int k = 0; k < freqs.Length; k++)
        {
            int i0 = (int)(starts[k] * SampleRate);
            float dur = k == freqs.Length - 1 ? 1.1f : 0.7f;
            int len = Mathf.Min(data.Length - i0, (int)(dur * SampleRate));
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Clamp01(t / 0.012f) * Mathf.Exp(-t * (k == freqs.Length - 1 ? 2.6f : 4.2f));
                float w = 2f * Mathf.PI * freqs[k] * t;
                float v = Mathf.Sin(w) * 0.7f + Mathf.Sin(w * 2f) * 0.22f + Mathf.Sin(w * 0.5f) * 0.30f;
                data[i0 + i] += v * 0.34f * env;
            }
        }
        int fadeN = (int)(0.2f * SampleRate);
        for (int i = 0; i < fadeN; i++) data[data.Length - 1 - i] *= (float)i / fadeN;
        Normalize(data, 0.8f);
        AudioClip c = AudioClip.Create("Fail", data.Length, 1, SampleRate, false);
        c.SetData(data, 0);
        return c;
    }

    static AudioClip MakeLaunch()
    {
        // 快速下滑的"咻"
        float[] data = new float[(int)(0.16f * SampleRate)];
        float phase = 0f;
        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / SampleRate;
            float f = Mathf.Lerp(1500f, 380f, Mathf.Clamp01(t / 0.14f));
            phase += 2f * Mathf.PI * f / SampleRate;
            float env = Mathf.Clamp01(t / 0.005f) * Mathf.Exp(-t * 16f);
            data[i] = (Mathf.Sin(phase) * 0.7f + Mathf.Sin(phase * 2f) * 0.25f) * env * 0.5f;
        }
        Normalize(data, 0.55f);
        AudioClip c = AudioClip.Create("Launch", data.Length, 1, SampleRate, false);
        c.SetData(data, 0);
        return c;
    }

    static AudioClip MakeBoom()
    {
        // 低频冲击 + 噪声衰减
        float[] data = new float[(int)(0.42f * SampleRate)];
        System.Random rng = new System.Random(4242);
        float lp = 0f;
        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / SampleRate;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (noise - lp) * 0.25f;                    // 低通噪声
            float env = Mathf.Clamp01(t / 0.004f) * Mathf.Exp(-t * 9f);
            float f = Mathf.Lerp(150f, 45f, Mathf.Clamp01(t / 0.30f));
            float body = Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Exp(-t * 8f);
            data[i] = (body * 0.8f + lp * 0.7f * Mathf.Exp(-t * 12f)) * env * 0.75f;
        }
        Normalize(data, 0.75f);
        AudioClip c = AudioClip.Create("Boom", data.Length, 1, SampleRate, false);
        c.SetData(data, 0);
        return c;
    }

    static AudioClip MakeTick()
    {
        float[] data = new float[(int)(0.09f * SampleRate)];
        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / SampleRate;
            float env = Mathf.Clamp01(t / 0.002f) * Mathf.Exp(-t * 55f);
            data[i] = (Mathf.Sin(2f * Mathf.PI * 1320f * t) + 0.4f * Mathf.Sin(2f * Mathf.PI * 2640f * t)) * env * 0.5f;
        }
        Normalize(data, 0.6f);
        AudioClip c = AudioClip.Create("KeyTick", data.Length, 1, SampleRate, false);
        c.SetData(data, 0);
        return c;
    }

    static AudioClip MakeWrong()
    {
        float[] data = new float[(int)(0.16f * SampleRate)];
        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / SampleRate;
            float env = Mathf.Clamp01(t / 0.004f) * Mathf.Exp(-t * 22f);
            float f = 196f - 60f * t; // 下滑音，表示打错
            data[i] = Mathf.Sin(2f * Mathf.PI * f * t) * env * 0.55f;
        }
        Normalize(data, 0.6f);
        AudioClip c = AudioClip.Create("KeyWrong", data.Length, 1, SampleRate, false);
        c.SetData(data, 0);
        return c;
    }

    static void Normalize(float[] data, float peak)
    {
        float m = 0f;
        for (int i = 0; i < data.Length; i++) { float a = Mathf.Abs(data[i]); if (a > m) m = a; }
        if (m < 1e-5f) return;
        float g = peak / m;
        for (int i = 0; i < data.Length; i++) data[i] = Mathf.Clamp(data[i] * g, -1f, 1f);
    }
}
