using UnityEngine;

// 程序化美术资源（全部运行时生成，不依赖额外图片资源）：
//   MakeSkyScene(level)       —— 每关一种不同的星空画面（深空渐变 + 周期性星云 + 螺旋星系/行星/极光/星团/星尘带 + 星星）
//   MakePlanetTexture(index)  —— 九大行星（水金地火木土天海冥）球体贴图（带光照/纹理/土星环）
//   MakeBlackHoleCore / Disk  —— 黑洞：暗核 + 光子环 + 暖色辉光，以及可旋转的吸积盘
public static class SkyArt
{
    public static readonly string[] PlanetNames =
    {
        "MERCURY", "VENUS", "EARTH", "MARS", "JUPITER", "SATURN", "URANUS", "NEPTUNE", "PLUTO"
    };

    // ======================= 基础工具 =======================

    static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            int n = x * 374761393 + y * 668265263 + seed * 1442695041;
            n = (n ^ (n >> 13)) * 1274126177;
            n ^= n >> 16;
            return (n & 0x7fffffff) / (float)0x7fffffff;
        }
    }

    static int Wrap(int v, int p)
    {
        int m = v % p;
        return m < 0 ? m + p : m;
    }

    // 0..1 平滑过渡（Mathf.SmoothStep 是 from→to 插值，不是阈值斜坡，这里自己写）
    static float Ramp(float a, float b, float x)
    {
        float t = Mathf.Clamp01((x - a) / (b - a));
        return t * t * (3f - 2f * t);
    }

    // 双轴周期 value noise（用于可无缝平铺的星云）
    static float NoiseP(float x, float y, int px, int py, int seed)
    {
        int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
        float fx = x - xi, fy = y - yi;
        float u = fx * fx * (3f - 2f * fx);
        float v = fy * fy * (3f - 2f * fy);
        int x0 = Wrap(xi, px), x1 = (x0 + 1) % px;
        int y0 = Wrap(yi, py), y1 = (y0 + 1) % py;
        float a = Hash(x0, y0, seed), b = Hash(x1, y0, seed);
        float c = Hash(x0, y1, seed), d = Hash(x1, y1, seed);
        return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
    }

    static float FBMP(float x, float y, int px, int py, int seed, int oct)
    {
        float sum = 0f, amp = 0.5f, norm = 0f;
        int f = 1;
        for (int i = 0; i < oct; i++)
        {
            sum += NoiseP(x * f, y * f, px * f, py * f, seed + i * 31) * amp;
            norm += amp;
            amp *= 0.5f;
            f *= 2;
        }
        return sum / norm;
    }

    // 非周期 value noise（行星表面纹理用）
    static float Noise(float x, float y, int seed)
    {
        int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
        float fx = x - xi, fy = y - yi;
        float u = fx * fx * (3f - 2f * fx);
        float v = fy * fy * (3f - 2f * fy);
        float a = Hash(xi, yi, seed), b = Hash(xi + 1, yi, seed);
        float c = Hash(xi, yi + 1, seed), d = Hash(xi + 1, yi + 1, seed);
        return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
    }

    static float FBM(float x, float y, int seed, int oct)
    {
        float sum = 0f, amp = 0.5f, norm = 0f, f = 1f;
        for (int i = 0; i < oct; i++)
        {
            sum += Noise(x * f, y * f, seed + i * 17) * amp;
            norm += amp;
            amp *= 0.5f;
            f *= 2f;
        }
        return sum / norm;
    }

    static void AddColor(Color[] px, int w, int h, int x, int y, float r, float g, float b)
    {
        x = Wrap(x, w); y = Wrap(y, h);
        int i = y * w + x;
        Color c = px[i];
        c.r = Mathf.Min(1f, c.r + r);
        c.g = Mathf.Min(1f, c.g + g);
        c.b = Mathf.Min(1f, c.b + b);
        c.a = 1f;
        px[i] = c;
    }

    static void BlendColor(Color[] px, int w, int h, int x, int y, Color col, float alpha)
    {
        if (x < 0 || x >= w || y < 0 || y >= h || alpha <= 0f) return;
        int i = y * w + x;
        Color c = px[i];
        float a = Mathf.Clamp01(alpha);
        px[i] = new Color(Mathf.Lerp(c.r, col.r, a), Mathf.Lerp(c.g, col.g, a), Mathf.Lerp(c.b, col.b, a), 1f);
    }

    // ======================= 每关星空场景定义 =======================

    struct SkyDef
    {
        public Color top, bottom, nebA, nebB, nebCore;
        public float nebAmount, nebScale;
        public int feature;         // 0 星团, 1 螺旋星系, 2 行星, 3 极光, 4 星尘带, 5 带环行星
        public float fx, fy, fsize; // 特征中心(0..1)与尺寸(相对高度)
        public Color featCol, featCol2;
        public Color starWarm, starCool;
        public int seed;
    }

    static Color C(float r, float g, float b) { return new Color(r, g, b, 1f); }

    static SkyDef[] BuildDefs()
    {
        SkyDef[] d = new SkyDef[9];

        // 0 MERCURY 水星：冷蓝深空 + 密集星团
        d[0].top = C(0.010f, 0.030f, 0.100f); d[0].bottom = C(0.030f, 0.090f, 0.220f);
        d[0].nebA = C(0.15f, 0.35f, 0.80f); d[0].nebB = C(0.10f, 0.60f, 0.70f); d[0].nebCore = C(0.60f, 0.80f, 1.00f);
        d[0].nebAmount = 0.50f; d[0].nebScale = 5f;
        d[0].feature = 0; d[0].fx = 0.66f; d[0].fy = 0.62f; d[0].fsize = 0.38f;
        d[0].featCol = C(0.60f, 0.80f, 1.00f);
        d[0].starWarm = C(1.00f, 0.92f, 0.78f); d[0].starCool = C(0.82f, 0.92f, 1.00f); d[0].seed = 101;

        // 1 VENUS 金星：金橙暖云 + 螺旋星系
        d[1].top = C(0.090f, 0.040f, 0.020f); d[1].bottom = C(0.200f, 0.100f, 0.030f);
        d[1].nebA = C(0.90f, 0.58f, 0.18f); d[1].nebB = C(0.80f, 0.32f, 0.10f); d[1].nebCore = C(1.00f, 0.88f, 0.58f);
        d[1].nebAmount = 0.60f; d[1].nebScale = 4f;
        d[1].feature = 1; d[1].fx = 0.34f; d[1].fy = 0.60f; d[1].fsize = 0.44f;
        d[1].featCol = C(1.00f, 0.82f, 0.45f);
        d[1].starWarm = C(1.00f, 0.90f, 0.70f); d[1].starCool = C(0.95f, 0.95f, 1.00f); d[1].seed = 202;

        // 2 EARTH 地球：蔚蓝星云 + 蓝色行星
        d[2].top = C(0.010f, 0.050f, 0.130f); d[2].bottom = C(0.020f, 0.110f, 0.200f);
        d[2].nebA = C(0.10f, 0.50f, 0.88f); d[2].nebB = C(0.12f, 0.72f, 0.62f); d[2].nebCore = C(0.65f, 0.95f, 1.00f);
        d[2].nebAmount = 0.50f; d[2].nebScale = 5f;
        d[2].feature = 2; d[2].fx = 0.70f; d[2].fy = 0.58f; d[2].fsize = 0.15f;
        d[2].featCol = C(0.20f, 0.55f, 0.95f); d[2].featCol2 = C(0.55f, 0.90f, 0.70f);
        d[2].starWarm = C(1.00f, 0.95f, 0.85f); d[2].starCool = C(0.80f, 0.92f, 1.00f); d[2].seed = 303;

        // 3 MARS 火星：赤红星云 + 斜向星尘带
        d[3].top = C(0.110f, 0.020f, 0.020f); d[3].bottom = C(0.200f, 0.060f, 0.030f);
        d[3].nebA = C(0.88f, 0.30f, 0.12f); d[3].nebB = C(0.60f, 0.16f, 0.20f); d[3].nebCore = C(1.00f, 0.68f, 0.42f);
        d[3].nebAmount = 0.55f; d[3].nebScale = 4f;
        d[3].feature = 4; d[3].fx = 0.5f; d[3].fy = 0.5f; d[3].fsize = 0.4f;
        d[3].featCol = C(1.00f, 0.55f, 0.30f);
        d[3].starWarm = C(1.00f, 0.88f, 0.75f); d[3].starCool = C(0.92f, 0.92f, 1.00f); d[3].seed = 404;

        // 4 JUPITER 木星：暖金橙云 + 螺旋星系
        d[4].top = C(0.080f, 0.050f, 0.020f); d[4].bottom = C(0.160f, 0.100f, 0.030f);
        d[4].nebA = C(0.85f, 0.60f, 0.25f); d[4].nebB = C(0.60f, 0.32f, 0.15f); d[4].nebCore = C(1.00f, 0.88f, 0.62f);
        d[4].nebAmount = 0.55f; d[4].nebScale = 4f;
        d[4].feature = 1; d[4].fx = 0.66f; d[4].fy = 0.40f; d[4].fsize = 0.42f;
        d[4].featCol = C(1.00f, 0.80f, 0.50f);
        d[4].starWarm = C(1.00f, 0.90f, 0.72f); d[4].starCool = C(0.92f, 0.95f, 1.00f); d[4].seed = 505;

        // 5 SATURN 土星：金紫星云 + 带环行星
        d[5].top = C(0.040f, 0.030f, 0.090f); d[5].bottom = C(0.090f, 0.060f, 0.140f);
        d[5].nebA = C(0.80f, 0.65f, 0.30f); d[5].nebB = C(0.42f, 0.30f, 0.70f); d[5].nebCore = C(1.00f, 0.92f, 0.72f);
        d[5].nebAmount = 0.55f; d[5].nebScale = 5f;
        d[5].feature = 5; d[5].fx = 0.30f; d[5].fy = 0.58f; d[5].fsize = 0.15f;
        d[5].featCol = C(0.95f, 0.82f, 0.55f); d[5].featCol2 = C(0.85f, 0.70f, 0.40f);
        d[5].starWarm = C(1.00f, 0.92f, 0.76f); d[5].starCool = C(0.86f, 0.92f, 1.00f); d[5].seed = 606;

        // 6 URANUS 天王星：青色极光
        d[6].top = C(0.010f, 0.060f, 0.090f); d[6].bottom = C(0.020f, 0.120f, 0.140f);
        d[6].nebA = C(0.20f, 0.78f, 0.82f); d[6].nebB = C(0.15f, 0.52f, 0.78f); d[6].nebCore = C(0.72f, 0.98f, 1.00f);
        d[6].nebAmount = 0.50f; d[6].nebScale = 5f;
        d[6].feature = 3; d[6].fx = 0.5f; d[6].fy = 0.62f; d[6].fsize = 0.42f;
        d[6].featCol = C(0.45f, 0.95f, 0.85f);
        d[6].starWarm = C(0.95f, 0.98f, 1.00f); d[6].starCool = C(0.78f, 0.95f, 1.00f); d[6].seed = 707;

        // 7 NEPTUNE 海王星：深靛蓝 + 蓝色行星
        d[7].top = C(0.010f, 0.020f, 0.110f); d[7].bottom = C(0.020f, 0.050f, 0.200f);
        d[7].nebA = C(0.14f, 0.26f, 0.88f); d[7].nebB = C(0.22f, 0.45f, 0.96f); d[7].nebCore = C(0.62f, 0.78f, 1.00f);
        d[7].nebAmount = 0.55f; d[7].nebScale = 4f;
        d[7].feature = 2; d[7].fx = 0.72f; d[7].fy = 0.44f; d[7].fsize = 0.14f;
        d[7].featCol = C(0.22f, 0.42f, 0.92f); d[7].featCol2 = C(0.35f, 0.60f, 1.00f);
        d[7].starWarm = C(1.00f, 0.94f, 0.84f); d[7].starCool = C(0.82f, 0.90f, 1.00f); d[7].seed = 808;

        // 8 PLUTO 冥王星：紫红星云 + 螺旋星系
        d[8].top = C(0.050f, 0.020f, 0.090f); d[8].bottom = C(0.100f, 0.040f, 0.160f);
        d[8].nebA = C(0.58f, 0.26f, 0.85f); d[8].nebB = C(0.78f, 0.36f, 0.58f); d[8].nebCore = C(0.96f, 0.78f, 1.00f);
        d[8].nebAmount = 0.60f; d[8].nebScale = 5f;
        d[8].feature = 1; d[8].fx = 0.32f; d[8].fy = 0.40f; d[8].fsize = 0.40f;
        d[8].featCol = C(0.88f, 0.62f, 1.00f);
        d[8].starWarm = C(1.00f, 0.92f, 0.95f); d[8].starCool = C(0.88f, 0.86f, 1.00f); d[8].seed = 909;

        return d;
    }

    static readonly SkyDef[] Defs = BuildDefs();

    // ======================= 星空场景 =======================

    public static Texture2D MakeSkyScene(int level, int w = 1024, int h = 512)
    {
        SkyDef d = Defs[Mathf.Clamp(level, 0, Defs.Length - 1)];
        Color[] px = new Color[w * h];

        // 1) 深空底色（垂直渐变）
        for (int y = 0; y < h; y++)
        {
            float v = (float)y / (h - 1);
            Color baseCol = Color.Lerp(d.bottom, d.top, v);
            int row = y * w;
            for (int x = 0; x < w; x++) px[row + x] = baseCol;
        }

        // 2) 周期性星云（低分辨率算 FBM，再周期双线性放大；u/v 归一化到 [0,1)，
        //    扭曲场与星云都按整数周期取样，保证左右/上下完全无缝——鼠标平移时不会出现接缝）
        if (d.nebAmount > 0f)
        {
            int sw = Mathf.Max(128, w / 2), sh = Mathf.Max(64, h / 2);
            int period = Mathf.Max(2, Mathf.RoundToInt(d.nebScale));
            int warpK = Mathf.Max(1, period / 2);
            Color[] cp = new Color[sw * sh];
            for (int sy = 0; sy < sh; sy++)
            {
                float v01 = (float)sy / sh;
                for (int sx = 0; sx < sw; sx++)
                {
                    float u01 = (float)sx / sw;
                    // 低频扭曲场：周期数 = warpK，跨贴图边界连续
                    float warp = FBMP(u01 * warpK, v01 * warpK, warpK, warpK, d.seed + 101, 2) - 0.5f;
                    // 主星云：周期数 = period，按周期场平移后仍然周期
                    float n = FBMP(u01 * period + warp * 1.6f, v01 * period + warp * 1.6f, period, period, d.seed + 7, 4);
                    // 高频细节两级扰动：让云内部出现丝缕状湍流，避免大片平坦色块
                    float fine = FBMP(u01 * period * 2f + warp * 2.4f, v01 * period * 2f + warp * 2.4f, period * 2, period * 2, d.seed + 21, 3);
                    float fine2 = FBMP(u01 * period * 4f, v01 * period * 4f, period * 4, period * 4, d.seed + 47, 2);
                    float cloud = Ramp(0.42f, 0.80f, n) * Mathf.Clamp01(0.40f + 0.70f * fine + 0.30f * (fine2 - 0.5f));
                    if (cloud <= 0.002f) { cp[sy * sw + sx] = new Color(0f, 0f, 0f, 0f); continue; }
                    float hue = Mathf.Clamp01(warp + 0.5f);
                    Color neb = Color.Lerp(d.nebA, d.nebB, Ramp(0.25f, 0.75f, hue));
                    float core = Ramp(0.60f, 0.92f, n);
                    neb = Color.Lerp(neb, d.nebCore, Mathf.Clamp01(core * 0.55f + (fine - 0.5f) * 0.35f));
                    float a = Mathf.Clamp01(Mathf.Pow(cloud, 1.3f) * d.nebAmount);
                    // 预乘 alpha 存储，双线性放大时不会在云边产生透明黑边
                    cp[sy * sw + sx] = new Color(neb.r * a, neb.g * a, neb.b * a, a);
                }
            }
            for (int y = 0; y < h; y++)
            {
                float fy = ((float)y + 0.5f) / h * sh - 0.5f;
                int y0 = Mathf.FloorToInt(fy);
                float ty = fy - y0;
                int ya = Wrap(y0, sh), yb = Wrap(y0 + 1, sh);
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    float fx = ((float)x + 0.5f) / w * sw - 0.5f;
                    int x0 = Mathf.FloorToInt(fx);
                    float tx = fx - x0;
                    int xa = Wrap(x0, sw), xb = Wrap(x0 + 1, sw);
                    Color c00 = cp[ya * sw + xa], c10 = cp[ya * sw + xb];
                    Color c01 = cp[yb * sw + xa], c11 = cp[yb * sw + xb];
                    Color neb = Color.Lerp(Color.Lerp(c00, c10, tx), Color.Lerp(c01, c11, tx), ty);
                    if (neb.a <= 0.002f) continue;
                    Color old = px[row + x];
                    float inv = 1f - neb.a;
                    px[row + x] = new Color(
                        Mathf.Clamp01(old.r * inv + neb.r),
                        Mathf.Clamp01(old.g * inv + neb.g),
                        Mathf.Clamp01(old.b * inv + neb.b), 1f);
                }
            }
        }

        // 3) 每关特色画面
        ApplyFeature(px, w, h, d);

        // 4) 星星
        AddStars(px, w, h, d, 620 + level * 75);

        Texture2D tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.name = "SkyScene_" + level;
        tex.SetPixels(px);
        tex.Apply(false, false);
        tex.wrapMode = TextureWrapMode.Repeat;
        tex.filterMode = FilterMode.Bilinear;
        return tex;
    }

    static void AddStars(Color[] px, int w, int h, SkyDef d, int count)
    {
        System.Random rng = new System.Random(d.seed * 7919 + 12345);
        for (int i = 0; i < count; i++)
        {
            int x = rng.Next(w), y = rng.Next(h);
            float roll = (float)rng.NextDouble();
            float bright = roll < 0.72f ? 0.42f + (float)rng.NextDouble() * 0.34f
                                        : 0.80f + (float)rng.NextDouble() * 0.20f;
            Color tint = (float)rng.NextDouble() < 0.30f ? d.starWarm : d.starCool;
            float r = tint.r * bright, g = tint.g * bright, b = tint.b * bright;
            AddColor(px, w, h, x, y, r, g, b);
            float s = 0.5f;
            AddColor(px, w, h, x + 1, y, r * s, g * s, b * s);
            AddColor(px, w, h, x - 1, y, r * s, g * s, b * s);
            AddColor(px, w, h, x, y + 1, r * s, g * s, b * s);
            AddColor(px, w, h, x, y - 1, r * s, g * s, b * s);
            float c = 0.24f;
            AddColor(px, w, h, x + 1, y + 1, r * c, g * c, b * c);
            AddColor(px, w, h, x - 1, y + 1, r * c, g * c, b * c);
            AddColor(px, w, h, x + 1, y - 1, r * c, g * c, b * c);
            AddColor(px, w, h, x - 1, y - 1, r * c, g * c, b * c);
            if (bright > 0.92f)
            {
                float h2 = 0.16f;
                AddColor(px, w, h, x + 2, y, r * h2, g * h2, b * h2);
                AddColor(px, w, h, x - 2, y, r * h2, g * h2, b * h2);
                AddColor(px, w, h, x, y + 2, r * h2, g * h2, b * h2);
                AddColor(px, w, h, x, y - 2, r * h2, g * h2, b * h2);
            }
        }
    }

    static void ApplyFeature(Color[] px, int w, int h, SkyDef d)
    {
        float cx = d.fx * w, cy = d.fy * h;
        float aspect = (float)w / h;

        switch (d.feature)
        {
            case 0: // 密集星团
            {
                System.Random rng = new System.Random(d.seed * 31 + 7);
                int n = 520;
                for (int i = 0; i < n; i++)
                {
                    float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
                    float rr = (float)Mathf.Pow((float)rng.NextDouble(), 1.6f) * d.fsize * h * 1.1f;
                    int x = Mathf.RoundToInt(cx + Mathf.Cos(ang) * rr);
                    int y = Mathf.RoundToInt(cy + Mathf.Sin(ang) * rr * 0.75f);
                    float b = 0.35f + (float)rng.NextDouble() * 0.6f;
                    AddColor(px, w, h, x, y, d.featCol.r * b, d.featCol.g * b, d.featCol.b * b);
                    AddColor(px, w, h, x + 1, y, d.featCol.r * b * 0.4f, d.featCol.g * b * 0.4f, d.featCol.b * b * 0.4f);
                    AddColor(px, w, h, x, y + 1, d.featCol.r * b * 0.4f, d.featCol.g * b * 0.4f, d.featCol.b * b * 0.4f);
                }
                float R = d.fsize * h;
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float dx = x - cx, dy = y - cy;
                    float r2 = (dx * dx + dy * dy) / (R * R);
                    if (r2 > 2.2f) continue;
                    float g = Mathf.Exp(-r2 * 2.6f) * 0.42f;
                    if (g > 0.004f) AddColor(px, w, h, x, y, d.featCol.r * g, d.featCol.g * g, d.featCol.b * g);
                }
                break;
            }
            case 1: // 螺旋星系
            {
                float scale = d.fsize * h;
                for (int y = 0; y < h; y++)
                {
                    float dy = y - cy; dy -= Mathf.Round(dy / h) * h;
                    for (int x = 0; x < w; x++)
                    {
                        float dx = x - cx; dx -= Mathf.Round(dx / w) * w;
                        float r = Mathf.Sqrt(dx * dx + dy * dy) / scale;
                        if (r > 1.7f) continue;
                        float theta = Mathf.Atan2(dy, dx);
                        float arms = Mathf.Sin(theta * 2f + Mathf.Log(r * 7f + 0.12f) * 6.5f + d.seed * 0.13f);
                        float armI = Mathf.Pow(0.5f + 0.5f * arms, 2.2f);
                        float glow = Mathf.Exp(-r * r * 9f);
                        float swirl = Mathf.Exp(-r * 2.4f) * (0.22f + 0.78f * armI);
                        float lum = (glow * 0.85f + swirl * 0.72f) * Mathf.Clamp01(1.2f - r);
                        if (lum <= 0.004f) continue;
                        Color col = Color.Lerp(d.featCol, d.nebCore, Mathf.Clamp01(glow * 1.15f));
                        AddColor(px, w, h, x, y, col.r * lum, col.g * lum, col.b * lum);
                    }
                }
                break;
            }
            case 2: // 行星
            case 5: // 带环行星
            {
                bool ringed = d.feature == 5;
                float R = d.fsize * h;
                float cosT = Mathf.Cos(-18f * Mathf.Deg2Rad), sinT = Mathf.Sin(-18f * Mathf.Deg2Rad);
                for (int y = 0; y < h; y++)
                {
                    float dy = y - cy;
                    for (int x = 0; x < w; x++)
                    {
                        float dx = x - cx;
                        float ddx = dx - Mathf.Round(dx / w) * w;
                        float ddy = dy - Mathf.Round(dy / h) * h;
                        float ux = ddx / R, uy = ddy / R;
                        float dist2 = ux * ux + uy * uy;
                        if (dist2 < 1f)
                        {
                            float dist = Mathf.Sqrt(dist2);
                            float nz = Mathf.Sqrt(Mathf.Max(0f, 1f - dist2));
                            float diff = Mathf.Clamp01(ux * -0.55f + uy * 0.55f + nz * 0.63f);
                            float bands = 0.5f + 0.5f * Mathf.Sin(uy * 8f + FBM(ux * 2f + 5f, uy * 2f + 3f, d.seed + 55, 3) * 4f);
                            Color baseCol = Color.Lerp(d.featCol, d.featCol2, bands * 0.55f);
                            float shade = 0.08f + 0.95f * Mathf.Pow(diff, 0.85f);
                            float rim = Mathf.Pow(1f - nz, 2.5f);
                            Color col = new Color(
                                baseCol.r * shade + d.nebCore.r * rim * 0.45f,
                                baseCol.g * shade + d.nebCore.g * rim * 0.45f,
                                baseCol.b * shade + d.nebCore.b * rim * 0.45f, 1f);
                            float edge = Mathf.Clamp01((1f - dist) * R * 0.8f);
                            BlendColor(px, w, h, x, y, col, edge * 0.96f);
                        }
                        else if (dist2 < 2.2f)
                        {
                            float g = Mathf.Exp(-(Mathf.Sqrt(dist2) - 1f) * 5f) * 0.22f;
                            if (g > 0.004f) AddColor(px, w, h, x, y, d.featCol.r * g, d.featCol.g * g, d.featCol.b * g);
                        }
                        if (ringed)
                        {
                            float rx = ux * cosT + uy * sinT;
                            float ry = -ux * sinT + uy * cosT;
                            float er = Mathf.Sqrt(rx * rx + (ry / 0.28f) * (ry / 0.28f));
                            if (er > 1.28f && er < 1.85f && (dist2 >= 1f || ry >= 0f))
                            {
                                float t = Mathf.InverseLerp(1.28f, 1.85f, er);
                                float band = 0.5f + 0.5f * Mathf.Sin(t * 26f);
                                float a = Mathf.Clamp01(0.55f - 0.28f * band) * Ramp(0f, 0.12f, t) * (1f - Ramp(0.85f, 1f, t));
                                if (a > 0.01f)
                                {
                                    Color rc = Color.Lerp(new Color(0.96f, 0.88f, 0.68f), new Color(0.80f, 0.68f, 0.46f), band);
                                    AddColor(px, w, h, x, y, rc.r * a * 0.55f, rc.g * a * 0.55f, rc.b * a * 0.55f);
                                }
                            }
                        }
                    }
                }
                break;
            }
            case 3: // 极光光幕
            {
                float R = d.fsize * h;
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        float u = (float)x / w;
                        float band = 0f;
                        for (int k = 0; k < 3; k++)
                        {
                            float baseY = cy + (k - 1) * R * 0.5f;
                            float yc = baseY + Mathf.Sin(u * Mathf.PI * 2f * (1f + k) + k * 1.9f + d.seed) * R * 0.25f;
                            float thick = R * (0.15f + 0.05f * k);
                            float dd = (y - yc) / thick;
                            float inten = Mathf.Exp(-dd * dd) * (0.55f + 0.45f * Mathf.Sin(u * Mathf.PI * 2f * 3f + k * 2.3f));
                            band += inten;
                        }
                        band *= 0.40f * d.nebAmount;
                        if (band > 0.004f) AddColor(px, w, h, x, y, d.featCol.r * band, d.featCol.g * band, d.featCol.b * band);
                    }
                }
                break;
            }
            case 4: // 斜向星尘带
            {
                for (int y = 0; y < h; y++)
                {
                    float v = (float)y / h;
                    for (int x = 0; x < w; x++)
                    {
                        float u = (float)x / w;
                        float n = FBMP(u * 3f + 1f, v * 3f + 2f, 3, 3, d.seed + 33, 3);
                        float stripe = 0.5f + 0.5f * Mathf.Sin((u * 2f + v * 3f) * Mathf.PI * 2f * 2f + n * 3.2f);
                        float inten = Mathf.Pow(stripe, 3f) * 0.30f * Mathf.Clamp01(0.35f + n);
                        if (inten > 0.004f) AddColor(px, w, h, x, y, d.featCol.r * inten, d.featCol.g * inten, d.featCol.b * inten);
                    }
                }
                break;
            }
        }
    }

    // ======================= 九大行星贴图 =======================

    public static Texture2D MakePlanetTexture(int index, int size = 256)
    {
        Color[] px = new Color[size * size];
        for (int i = 0; i < px.Length; i++) px[i] = new Color(0f, 0f, 0f, 0f);

        bool saturn = index == 5;
        // 土星要留出环的空间（环外径 1.85R 不能超出贴图半宽 0.5*size）
        float R = saturn ? size * 0.262f : size * 0.345f;
        float cx = size * 0.5f, cy = size * 0.5f;
        float cosT = Mathf.Cos(-20f * Mathf.Deg2Rad), sinT = Mathf.Sin(-20f * Mathf.Deg2Rad);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f - cx) / R;
                float dy = (y + 0.5f - cy) / R;
                float dist2 = dx * dx + dy * dy;

                // 土星环（后半圈，在行星后面）
                if (saturn)
                {
                    float rx = dx * cosT + dy * sinT;
                    float ry = -dx * sinT + dy * cosT;
                    float er = Mathf.Sqrt(rx * rx + (ry / 0.30f) * (ry / 0.30f));
                    if (er > 1.25f && er < 1.85f && ry < 0f && dist2 >= 1f)
                        DrawRingPixel(px, size, x, y, er);
                }

                if (dist2 < 1f)
                {
                    float dist = Mathf.Sqrt(dist2);
                    float nz = Mathf.Sqrt(Mathf.Max(0f, 1f - dist2));
                    float diff = Mathf.Clamp01(dx * -0.55f + dy * 0.55f + nz * 0.63f);
                    float shade = 0.09f + 0.95f * Mathf.Pow(diff, 0.85f);
                    Color baseCol = PlanetSurface(index, dx, dy, nz);
                    Color atm = PlanetAtmosphere(index);
                    float rim = Mathf.Pow(1f - nz, 2.6f);
                    Color col = new Color(
                        baseCol.r * shade + atm.r * rim * 0.55f,
                        baseCol.g * shade + atm.g * rim * 0.55f,
                        baseCol.b * shade + atm.b * rim * 0.55f, 1f);
                    float aa = Mathf.Clamp01((1f - dist) * R + 0.5f);
                    px[y * size + x] = new Color(col.r, col.g, col.b, aa);

                    if (saturn)
                    {
                        float rx = dx * cosT + dy * sinT;
                        float ry = -dx * sinT + dy * cosT;
                        float er = Mathf.Sqrt(rx * rx + (ry / 0.30f) * (ry / 0.30f));
                        if (er > 1.25f && er < 1.85f && ry >= 0f)
                            DrawRingPixel(px, size, x, y, er);
                    }
                }
                else if (saturn)
                {
                    float rx = dx * cosT + dy * sinT;
                    float ry = -dx * sinT + dy * cosT;
                    float er = Mathf.Sqrt(rx * rx + (ry / 0.30f) * (ry / 0.30f));
                    if (er > 1.25f && er < 1.85f) DrawRingPixel(px, size, x, y, er);
                }
            }
        }

        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.name = "Planet_" + index;
        tex.SetPixels(px);
        tex.Apply(false, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        return tex;
    }

    static void DrawRingPixel(Color[] px, int size, int x, int y, float er)
    {
        float t = Mathf.InverseLerp(1.25f, 1.85f, er);
        float band = 0.5f + 0.5f * Mathf.Sin(t * 26f);
        float alpha = Mathf.Clamp01(0.60f - 0.26f * band) * Ramp(0f, 0.12f, t) * (1f - Ramp(0.84f, 1f, t));
        if (alpha <= 0.01f) return;
        Color ring = Color.Lerp(new Color(0.96f, 0.88f, 0.68f), new Color(0.78f, 0.66f, 0.46f), band);
        int i = y * size + x;
        Color old = px[i];
        float outA = alpha + old.a * (1f - alpha);
        if (outA < 0.001f) return;
        px[i] = new Color(
            (ring.r * alpha + old.r * old.a * (1f - alpha)) / outA,
            (ring.g * alpha + old.g * old.a * (1f - alpha)) / outA,
            (ring.b * alpha + old.b * old.a * (1f - alpha)) / outA,
            Mathf.Clamp01(outA));
    }

    static Color PlanetAtmosphere(int index)
    {
        switch (index)
        {
            case 0: return C(0.72f, 0.72f, 0.78f);
            case 1: return C(1.00f, 0.85f, 0.55f);
            case 2: return C(0.45f, 0.66f, 1.00f);
            case 3: return C(1.00f, 0.50f, 0.35f);
            case 4: return C(1.00f, 0.85f, 0.65f);
            case 5: return C(1.00f, 0.90f, 0.70f);
            case 6: return C(0.60f, 0.95f, 1.00f);
            case 7: return C(0.40f, 0.60f, 1.00f);
            default: return C(0.80f, 0.70f, 0.85f);
        }
    }

    static Color PlanetSurface(int index, float dx, float dy, float nz)
    {
        switch (index)
        {
            case 0: // MERCURY 水星：灰色陨石坑
            {
                float n = FBM(dx * 5f + 3f, dy * 5f + 7f, 11, 3);
                float cr = Noise(dx * 11f + 1f, dy * 11f + 4f, 23);
                Color c = C(0.64f, 0.62f, 0.60f);
                c = Color.Lerp(c, C(0.42f, 0.40f, 0.39f), Ramp(0.50f, 0.78f, n) * 0.75f);
                c = Color.Lerp(c, C(0.78f, 0.76f, 0.73f), Ramp(0.66f, 0.86f, cr) * 0.45f);
                return c;
            }
            case 1: // VENUS 金星：黄白浓云
            {
                float sw = 0.5f + 0.5f * Mathf.Sin(dy * 7f + FBM(dx * 2.5f + 2f, dy * 2.5f + 5f, 31, 3) * 5f);
                Color c = Color.Lerp(C(0.94f, 0.84f, 0.55f), C(0.82f, 0.66f, 0.36f), sw * 0.65f);
                c = Color.Lerp(c, C(1.00f, 0.95f, 0.80f), Ramp(0.72f, 0.95f, FBM(dx * 4f, dy * 4f, 37, 2)) * 0.40f);
                return c;
            }
            case 2: // EARTH 地球：海洋/大陆/云层/极冠
            {
                float cont = FBM(dx * 2.2f + 4f, dy * 2.2f + 8f, 41, 4);
                float land = Ramp(0.52f, 0.60f, cont);
                Color ocean = Color.Lerp(C(0.05f, 0.22f, 0.58f), C(0.10f, 0.40f, 0.78f), Mathf.Clamp01(nz));
                Color soil = Color.Lerp(C(0.16f, 0.50f, 0.24f), C(0.62f, 0.55f, 0.34f), Ramp(0.58f, 0.78f, cont));
                Color c = Color.Lerp(ocean, soil, land);
                float cloud = Ramp(0.60f, 0.78f, FBM(dx * 4.5f + 11f, dy * 3.2f + 2f, 47, 3));
                c = Color.Lerp(c, Color.white, cloud * 0.78f);
                float pole = Ramp(0.74f, 0.86f, Mathf.Abs(dy) + (Noise(dx * 6f, dy * 6f, 53) - 0.5f) * 0.12f);
                c = Color.Lerp(c, C(0.95f, 0.97f, 1.00f), pole * 0.9f);
                return c;
            }
            case 3: // MARS 火星：红橙地表 + 暗斑 + 极冠
            {
                float n = FBM(dx * 3.2f + 6f, dy * 3.2f + 1f, 61, 4);
                Color c = C(0.80f, 0.38f, 0.20f);
                c = Color.Lerp(c, C(0.52f, 0.22f, 0.13f), Ramp(0.40f, 0.68f, 1f - n) * 0.8f);
                c = Color.Lerp(c, C(0.92f, 0.55f, 0.32f), Ramp(0.58f, 0.85f, n) * 0.45f);
                float pole = Ramp(0.78f, 0.88f, dy + (Noise(dx * 5f, dy * 5f, 67) - 0.5f) * 0.08f);
                c = Color.Lerp(c, C(0.96f, 0.94f, 0.90f), pole * 0.9f);
                return c;
            }
            case 4: // JUPITER 木星：条纹 + 大红斑
            {
                float turb = FBM(dx * 1.8f + 3f, dy * 4.5f + 2f, 71, 3);
                float lat = dy * 8.5f + (turb - 0.5f) * 3.2f;
                float t = 0.5f + 0.5f * Mathf.Sin(lat);
                Color cream = C(0.94f, 0.86f, 0.70f);
                Color tan = C(0.78f, 0.58f, 0.36f);
                Color rust = C(0.64f, 0.38f, 0.24f);
                Color c = t < 0.55f ? Color.Lerp(tan, cream, t / 0.55f) : Color.Lerp(cream, rust, (t - 0.55f) / 0.45f);
                float sx = (dx + 0.28f) / 0.24f, sy = (dy - 0.20f) / 0.14f;
                float sd = sx * sx + sy * sy;
                if (sd < 1f) c = Color.Lerp(c, C(0.82f, 0.32f, 0.20f), (1f - Ramp(0.40f, 1f, sd)) * 0.9f);
                return c;
            }
            case 5: // SATURN 土星：淡金条纹
            {
                float t = 0.5f + 0.5f * Mathf.Sin(dy * 7.5f + FBM(dx * 2f, dy * 2f, 83, 2) * 2f);
                return Color.Lerp(C(0.80f, 0.68f, 0.44f), C(0.96f, 0.88f, 0.68f), t * 0.7f + 0.15f);
            }
            case 6: // URANUS 天王星：淡青
            {
                float t = 0.5f + 0.5f * Mathf.Sin(dy * 5f + 1f);
                return Color.Lerp(C(0.45f, 0.78f, 0.84f), C(0.68f, 0.92f, 0.95f), t * 0.5f + 0.25f);
            }
            case 7: // NEPTUNE 海王星：深蓝 + 白羽
            {
                float t = 0.5f + 0.5f * Mathf.Sin(dy * 6f + FBM(dx * 2f, dy * 3f, 97, 2) * 1.5f);
                Color c = Color.Lerp(C(0.10f, 0.22f, 0.68f), C(0.24f, 0.46f, 0.92f), t);
                float wisp = Ramp(0.68f, 0.85f, FBM(dx * 3.2f + 9f, dy * 4.5f, 101, 3));
                c = Color.Lerp(c, C(0.72f, 0.84f, 1.00f), wisp * 0.55f);
                return c;
            }
            default: // PLUTO 冥王星：褐灰 + 亮斑
            {
                float n = FBM(dx * 2.8f + 2f, dy * 2.8f + 6f, 107, 4);
                Color c = Color.Lerp(C(0.46f, 0.34f, 0.27f), C(0.72f, 0.58f, 0.46f), n);
                float hx = (dx - 0.10f) / 0.52f, hy = (dy + 0.05f) / 0.40f;
                float hd = hx * hx + hy * hy;
                if (hd < 1f) c = Color.Lerp(c, C(0.90f, 0.82f, 0.72f), (1f - Ramp(0.30f, 1f, hd)) * 0.75f);
                return c;
            }
        }
    }

    // ======================= 黑洞贴图 =======================

    // 黑洞核心：暗核 + 亮光子环 + 暖橙外辉光（透明背景）
    public static Texture2D MakeBlackHoleCore(int size = 256)
    {
        Color[] px = new Color[size * size];
        float half = size * 0.5f;
        const float coreR = 0.40f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f - half) / half;
                float dy = (y + 0.5f - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                Color c = new Color(0f, 0f, 0f, 0f);

                // 暗核
                if (r < coreR)
                {
                    float edge = Mathf.Clamp01((coreR - r) * half * 0.5f);
                    float warm = Ramp(coreR - 0.09f, coreR, r);
                    c = new Color(0.012f + 0.30f * warm, 0.010f + 0.12f * warm, 0.012f + 0.03f * warm, edge);
                }
                // 光子环
                float rd = r - coreR - 0.022f;
                float ring = Mathf.Exp(-(rd / 0.020f) * (rd / 0.020f));
                float ringA = Mathf.Clamp01(ring * 1.15f);
                if (ringA > 0.003f)
                {
                    Color rc = new Color(1.0f, 0.88f, 0.66f, 1f);
                    float a = ringA + c.a * (1f - ringA);
                    if (a > 0.001f)
                    {
                        c = new Color(
                            (rc.r * ringA + c.r * c.a * (1f - ringA)) / a,
                            (rc.g * ringA + c.g * c.a * (1f - ringA)) / a,
                            (rc.b * ringA + c.b * c.a * (1f - ringA)) / a, a);
                    }
                }
                // 外辉光
                if (r > coreR)
                {
                    float g = Mathf.Exp(-(r - coreR) * 8.5f) * 0.55f;
                    if (g > 0.003f)
                    {
                        Color gc = new Color(1.0f, 0.55f, 0.20f, 1f);
                        float a = g + c.a * (1f - g);
                        if (a > 0.001f)
                        {
                            c = new Color(
                                (gc.r * g + c.r * c.a * (1f - g)) / a,
                                (gc.g * g + c.g * c.a * (1f - g)) / a,
                                (gc.b * g + c.b * c.a * (1f - g)) / a, a);
                        }
                    }
                }
                px[y * size + x] = c;
            }
        }
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.name = "BlackHoleCore";
        tex.SetPixels(px);
        tex.Apply(false, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        return tex;
    }

    // 吸积盘：带旋臂条纹的环形盘（UI 中绕中心旋转形成吸积旋转效果）
    public static Texture2D MakeBlackHoleDisk(int size = 512)
    {
        Color[] px = new Color[size * size];
        float half = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f - half) / half;
                float dy = (y + 0.5f - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                if (r < 0.44f || r > 1.0f) { px[y * size + x] = new Color(0f, 0f, 0f, 0f); continue; }
                float t = Mathf.InverseLerp(0.44f, 1.0f, r);
                float theta = Mathf.Atan2(dy, dx);
                float s1 = 0.5f + 0.5f * Mathf.Sin(theta * 7f + r * 10f + Mathf.Sin(theta * 3f + r * 5f) * 1.6f);
                float s2 = 0.5f + 0.5f * Mathf.Sin(theta * 13f - r * 7f + 1.9f);
                float n = Noise(theta * 2.2f + 20f, r * 9f, 211);
                float streak = 0.30f + 0.34f * s1 + 0.20f * s2 + 0.16f * n;
                float prof = Ramp(0f, 0.10f, t) * (0.30f + 0.70f * Mathf.Pow(1f - t, 1.5f));
                float b = Mathf.Clamp01(prof * streak * 1.35f);
                if (b <= 0.003f) { px[y * size + x] = new Color(0f, 0f, 0f, 0f); continue; }
                Color col = Color.Lerp(new Color(1.0f, 0.80f, 0.48f), new Color(1.0f, 0.42f, 0.10f), t);
                if (s1 > 0.78f) col = Color.Lerp(col, new Color(1.0f, 0.97f, 0.88f), (s1 - 0.78f) * 2.2f);
                float edge = 1f - Ramp(0.93f, 1.0f, r);
                px[y * size + x] = new Color(col.r, col.g, col.b, Mathf.Clamp01(b * edge));
            }
        }
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.name = "BlackHoleDisk";
        tex.SetPixels(px);
        tex.Apply(false, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        return tex;
    }

    // ======================= 玻璃流体 / 虚拟键盘用贴图 =======================

    // 可无缝平铺的流体噪声（RGB 三个通道各一种流速场），供玻璃流体着色器采样
    public static Texture2D MakeFluidTexture(int size = 256)
    {
        Color[] px = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            float v = (float)y / size;
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size;
                float r = FBMP(u * 3f, v * 3f, 3, 3, 501, 3);
                float g = FBMP(u * 4f, v * 4f, 4, 4, 733, 3);
                float b = FBMP(u * 6f, v * 6f, 6, 6, 977, 2);
                px[y * size + x] = new Color(
                    Mathf.Clamp01((r - 0.25f) / 0.5f),
                    Mathf.Clamp01((g - 0.25f) / 0.5f),
                    Mathf.Clamp01((b - 0.25f) / 0.5f), 1f);
            }
        }
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.name = "FluidNoise";
        tex.SetPixels(px);
        tex.Apply(false, false);
        tex.wrapMode = TextureWrapMode.Repeat;
        tex.filterMode = FilterMode.Bilinear;
        return tex;
    }

    // 玻璃圆角面板（配合 Image.Type.Sliced 使用）：内部半透明、边缘一圈高光
    public static Texture2D MakeGlassPanelTexture(int size = 64, float radius = 16f)
    {
        Color[] px = new Color[size * size];
        float half = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(0f, Mathf.Abs(x + 0.5f - half) - (half - radius));
                float dy = Mathf.Max(0f, Mathf.Abs(y + 0.5f - half) - (half - radius));
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(radius - d + 0.5f);
                float rim = Mathf.Clamp01(1f - Mathf.Abs(d - (radius - 1.8f)) / 1.8f);
                float grad = 0.80f + 0.20f * ((float)y / size);
                float alpha = a * (0.76f * grad + 0.24f * rim);
                float bright = 0.86f + 0.14f * rim;
                px[y * size + x] = new Color(bright, bright, bright, Mathf.Clamp01(alpha));
            }
        }
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.name = "GlassPanel";
        tex.SetPixels(px);
        tex.Apply(false, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        return tex;
    }

    // 柔和径向光晕（按键点亮 / 提示时垫在下面）
    public static Texture2D MakeSoftGlow(int size = 64)
    {
        Color[] px = new Color[size * size];
        float half = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f - half) / half;
                float dy = (y + 0.5f - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Pow(Mathf.Clamp01(1f - r), 2.4f);
                px[y * size + x] = new Color(1f, 1f, 1f, a);
            }
        }
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.name = "SoftGlow";
        tex.SetPixels(px);
        tex.Apply(false, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        return tex;
    }

    // 飞碟：金属碟身 + 玻璃穹顶 + 一圈彩灯 + 柔和辉光（透明背景）
    public static Texture2D MakeUfoTexture(int size = 256)
    {
        Color[] px = new Color[size * size];
        float half = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f - half) / half;
                float dy = (y + 0.5f - half) / half;
                Color c = new Color(0f, 0f, 0f, 0f);

                // 外辉光（青蓝色）
                float gr = Mathf.Sqrt(dx * dx + (dy + 0.03f) * (dy + 0.03f) * 2.2f);
                float halo = Mathf.Pow(Mathf.Clamp01(1f - gr / 0.95f), 2.6f) * 0.42f;
                if (halo > 0.002f) c = new Color(0.35f, 0.85f, 1f, halo);

                // 碟身：横向扁椭圆
                float bx = dx / 0.86f;
                float by = (dy + 0.06f) / 0.235f;
                float bd = bx * bx + by * by;
                if (bd < 1f)
                {
                    float ny = (dy + 0.06f) / 0.235f;
                    float shade = Mathf.Clamp01(0.55f + 0.45f * ny);
                    float band = 0.5f + 0.5f * Mathf.Sin(ny * 9f + 0.6f);
                    Color body = Color.Lerp(new Color(0.22f, 0.30f, 0.42f), new Color(0.82f, 0.90f, 1.00f), shade);
                    body = Color.Lerp(body, new Color(0.45f, 0.62f, 0.80f), band * 0.25f);
                    float rim = Mathf.Pow(Mathf.Clamp01(bd), 6f) * Mathf.Clamp01(ny * 0.5f + 0.6f);
                    body = Color.Lerp(body, Color.white, rim * 0.55f);
                    float a = Mathf.Clamp01((1f - Mathf.Sqrt(bd)) * 26f);
                    Overlay(ref c, body, a * 0.97f);
                }
                // 穹顶玻璃罩
                float gx = dx / 0.36f;
                float gy = (dy - 0.10f) / 0.30f;
                float gd = gx * gx + gy * gy;
                if (gd < 1f)
                {
                    float ny = (dy - 0.10f) / 0.30f;
                    Color dome = Color.Lerp(new Color(0.10f, 0.35f, 0.55f), new Color(0.75f, 0.95f, 1.0f), Mathf.Clamp01(ny * 0.6f + 0.55f));
                    float hx = dx + 0.12f, hy = dy - 0.20f;
                    float hl = Mathf.Exp(-(hx * hx + hy * hy) * 60f);
                    dome = Color.Lerp(dome, Color.white, hl * 0.85f);
                    float a = Mathf.Clamp01((1f - Mathf.Sqrt(gd)) * 20f);
                    Overlay(ref c, dome, a * 0.92f);
                }
                // 碟身一圈彩灯（橙 / 青 / 粉交替）
                for (int k = 0; k < 5; k++)
                {
                    float lx = -0.56f + k * 0.28f;
                    float ly = -0.085f;
                    float ldx = (dx - lx) / 0.075f;
                    float ldy = (dy - ly) / 0.055f;
                    float ld = Mathf.Sqrt(ldx * ldx + ldy * ldy);
                    Color lc = k % 3 == 0 ? new Color(1f, 0.72f, 0.30f) : (k % 3 == 1 ? new Color(0.35f, 1f, 0.92f) : new Color(1f, 0.85f, 0.60f));
                    if (ld < 1f)
                    {
                        float core = Mathf.Exp(-ld * ld * 2.2f);
                        Color lit = Color.Lerp(lc, Color.white, core * 0.7f);
                        float a = Mathf.Clamp01((1f - ld) * 5f);
                        Overlay(ref c, lit, a * 0.95f);
                        float glow = Mathf.Exp(-ld * ld * 0.7f) * 0.5f;
                        if (glow > 0.01f) Overlay(ref c, lc, glow * (1f - a));
                    }
                    else
                    {
                        float glow = Mathf.Exp(-ld * ld * 0.55f) * 0.45f;
                        if (glow > 0.012f) Overlay(ref c, lc, glow * 0.6f);
                    }
                }
                px[y * size + x] = c;
            }
        }
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.name = "Ufo";
        tex.SetPixels(px);
        tex.Apply(false, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        return tex;
    }

    static void Overlay(ref Color dst, Color src, float a)
    {
        if (a <= 0f) return;
        float outA = a + dst.a * (1f - a);
        if (outA < 0.0001f) return;
        dst = new Color(
            (src.r * a + dst.r * dst.a * (1f - a)) / outA,
            (src.g * a + dst.g * dst.a * (1f - a)) / outA,
            (src.b * a + dst.b * dst.a * (1f - a)) / outA,
            Mathf.Clamp01(outA));
    }

    // 导弹（朝上，尾焰在下）：银白弹体 + 红色弹头 + 尾翼 + 橙色尾焰
    public static Texture2D MakeMissileTexture(int w = 128, int h = 192)
    {
        Color[] px = new Color[w * h];
        float cx = w * 0.5f;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float dx = (x + 0.5f - cx) / (w * 0.5f);      // -1..1
                float v = (float)y / h;                        // 0 底 .. 1 顶
                Color c = new Color(0f, 0f, 0f, 0f);

                // 尾焰（y 0..0.32）
                if (v < 0.36f)
                {
                    float ft = v / 0.36f;                      // 0 底部 .. 1 喷口
                    float halfW = Mathf.Lerp(0.05f, 0.24f, ft * ft);
                    float dd = Mathf.Abs(dx) / halfW;
                    if (dd < 1.4f)
                    {
                        float a = Mathf.Clamp01(1f - dd) * Mathf.Clamp01(ft * 2.2f);
                        Color fc = Color.Lerp(new Color(1f, 0.42f, 0.10f), new Color(1f, 0.95f, 0.70f), Mathf.Clamp01(ft * 1.2f) * Mathf.Clamp01(1.1f - dd));
                        Overlay(ref c, fc, a * 0.9f);
                    }
                    // 外焰辉光
                    float gl = Mathf.Exp(-(dx * dx) * 14f) * Mathf.Clamp01(ft * 1.4f) * 0.45f;
                    if (gl > 0.01f) Overlay(ref c, new Color(1f, 0.55f, 0.18f), gl);
                }

                // 尾翼（y 0.24..0.46，向两侧展开）
                if (v > 0.22f && v < 0.50f)
                {
                    float ft = (v - 0.22f) / 0.28f;
                    float finW = Mathf.Lerp(0.20f, 0.62f, ft);
                    float ax = Mathf.Abs(dx);
                    if (ax > 0.16f && ax < finW)
                    {
                        float a = Mathf.Clamp01((finW - ax) * 26f) * Mathf.Clamp01((ax - 0.16f) * 26f);
                        Color fin = Color.Lerp(new Color(0.55f, 0.16f, 0.14f), new Color(0.92f, 0.28f, 0.20f), ft);
                        Overlay(ref c, fin, a * 0.96f);
                    }
                }

                // 弹体（y 0.28..0.80）：圆柱，上半收成圆锥弹头
                if (v > 0.28f && v < 0.86f)
                {
                    float halfW;
                    float colorT;
                    if (v < 0.66f)
                    {
                        halfW = 0.175f;
                        colorT = 0f;
                    }
                    else
                    {
                        float nt = (v - 0.66f) / 0.20f;         // 0..1 到弹尖
                        halfW = 0.175f * Mathf.Pow(1f - Mathf.Clamp01(nt), 0.72f);
                        colorT = Mathf.Clamp01(nt);
                    }
                    float ax = Mathf.Abs(dx);
                    if (ax < halfW + 0.02f)
                    {
                        float a = Mathf.Clamp01((halfW - ax) * 60f);
                        // 圆柱明暗：左亮右暗 + 高光条
                        float shade = Mathf.Clamp01(0.72f - dx * 0.55f);
                        Color body = Color.Lerp(new Color(0.62f, 0.68f, 0.78f), new Color(0.97f, 0.98f, 1f), shade);
                        float stripe = Mathf.Abs(v - 0.50f) < 0.028f ? 1f : 0f;
                        body = Color.Lerp(body, new Color(0.25f, 0.45f, 0.85f), stripe * 0.85f);
                        float hl = Mathf.Exp(-(dx + 0.07f) * (dx + 0.07f) * 160f);
                        body = Color.Lerp(body, Color.white, hl * 0.6f);
                        // 弹头红色
                        if (colorT > 0.02f) body = Color.Lerp(body, new Color(0.95f, 0.22f, 0.16f), Mathf.Clamp01(colorT * 3f));
                        Overlay(ref c, body, a * 0.98f);
                    }
                }
                px[y * w + x] = c;
            }
        }
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.name = "Missile";
        tex.SetPixels(px);
        tex.Apply(false, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        return tex;
    }

    // 轨道环（第 4 关解谜：虚线椭圆轨道，拉伸成椭圆使用）
    public static Texture2D MakeOrbitRingTexture(int size = 256)
    {
        Color[] px = new Color[size * size];
        float half = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f - half) / half;
                float dy = (y + 0.5f - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float band = Mathf.Exp(-((r - 0.93f) / 0.022f) * ((r - 0.93f) / 0.022f));
                float ang = Mathf.Atan2(dy, dx);
                float dash = 0.55f + 0.45f * Mathf.Sin(ang * 26f);
                float glow = Mathf.Exp(-((r - 0.93f) / 0.07f) * ((r - 0.93f) / 0.07f)) * 0.22f;
                float a = Mathf.Clamp01(band * dash * 0.85f + glow);
                px[y * size + x] = new Color(0.55f, 0.86f, 1f, a);
            }
        }
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.name = "OrbitRing";
        tex.SetPixels(px);
        tex.Apply(false, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        return tex;
    }

    // 爆炸：白热核心 + 橙色火环 + 放射状火星
    public static Texture2D MakeExplosionTexture(int size = 256)
    {
        Color[] px = new Color[size * size];
        float half = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f - half) / half;
                float dy = (y + 0.5f - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Atan2(dy, dx);
                Color c = new Color(0f, 0f, 0f, 0f);

                // 外辉光
                float halo = Mathf.Pow(Mathf.Clamp01(1f - r), 2.2f) * 0.55f;
                if (halo > 0.004f) c = new Color(1f, 0.62f, 0.22f, halo);

                // 白热核心
                if (r < 0.42f)
                {
                    float core = Mathf.Pow(Mathf.Clamp01(1f - r / 0.42f), 1.4f);
                    Color cc = Color.Lerp(new Color(1f, 0.78f, 0.35f), new Color(1f, 0.99f, 0.92f), core);
                    Overlay(ref c, cc, Mathf.Clamp01((0.42f - r) * 12f) * 0.98f);
                }
                // 火环
                float ring = Mathf.Exp(-((r - 0.50f) / 0.085f) * ((r - 0.50f) / 0.085f));
                if (ring > 0.01f)
                {
                    Color rc = Color.Lerp(new Color(1f, 0.45f, 0.12f), new Color(1f, 0.85f, 0.45f), Mathf.Clamp01(1f - r * 1.4f));
                    Overlay(ref c, rc, Mathf.Clamp01(ring) * 0.9f);
                }
                // 放射状火星（14 条尖刺）
                float spikes = Mathf.Pow(Mathf.Abs(Mathf.Sin(ang * 7f)), 10f);
                float sl = Mathf.Clamp01((r - 0.30f) / 0.12f) * Mathf.Clamp01((0.95f - r) / 0.35f);
                float spikeA = spikes * sl * 0.85f;
                if (spikeA > 0.01f)
                {
                    Color sc = Color.Lerp(new Color(1f, 0.92f, 0.65f), new Color(1f, 0.42f, 0.12f), Mathf.Clamp01((r - 0.4f) / 0.5f));
                    Overlay(ref c, sc, spikeA);
                }
                px[y * size + x] = c;
            }
        }
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.name = "Explosion";
        tex.SetPixels(px);
        tex.Apply(false, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        return tex;
    }

    // 黑洞通道贴图（不透明）：中心暗核 + 光子环 + 旋转吸积盘 + 向深处汇聚的实体隧道内壁。
    // 用作第 4 关 3D 弯曲通道的底图，遮住背后的星空，形成"走进黑洞通道"的视觉。
    public static Texture2D MakeBlackHoleTunnel(int size = 512)
    {
        Color[] px = new Color[size * size];
        float half = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f - half) / half;
                float dy = (y + 0.5f - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Atan2(dy, dx);

                // 实体隧道内壁：深蓝紫基底 + 向中心汇聚的纵向能量条纹 + 环状层次
                float wall = 0.5f + 0.5f * Mathf.Sin(ang * 18f + Mathf.Log(Mathf.Max(0.06f, r)) * 4.5f);
                float rib = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(ang * 9f + r * 3f), 6f);
                float ringBands = 0.5f + 0.5f * Mathf.Sin(r * 26f + Mathf.Sin(ang * 4f) * 1.2f);
                float n = Noise(ang * 2.6f + 11f, r * 7f, 97);
                float depth = Mathf.Clamp01((r - 0.16f) / 0.84f);       // 0=深处 1=近处
                Color baseCol = Color.Lerp(new Color(0.016f, 0.020f, 0.055f),
                                           new Color(0.10f, 0.075f, 0.22f), depth);
                baseCol += new Color(0.10f, 0.14f, 0.30f) * (wall * 0.35f + rib * 0.55f) * depth;
                baseCol += new Color(0.16f, 0.10f, 0.24f) * ringBands * 0.18f * depth;
                baseCol += new Color(0.05f, 0.07f, 0.12f) * n * depth;

                // 吸积盘：绕中心的旋臂条纹（0.20 ~ 0.62）
                float diskT = Mathf.Clamp01((r - 0.20f) / 0.42f);
                float swirl = Mathf.Sin(ang * 5f + Mathf.Log(Mathf.Max(0.08f, r)) * 14f + r * 8f);
                float streak = Mathf.Pow(0.5f + 0.5f * swirl, 3f);
                float diskProf = Mathf.Sin(Mathf.Clamp01(diskT) * Mathf.PI);
                Color diskCol = Color.Lerp(new Color(1f, 0.86f, 0.55f), new Color(1f, 0.36f, 0.10f), diskT);
                float diskA = Mathf.Clamp01(diskProf * (0.25f + 0.75f * streak) * 0.85f);
                Color c = Color.Lerp(baseCol, diskCol, diskA);

                // 光子环（r≈0.185 亮橙细环）
                float photon = Mathf.Exp(-((r - 0.185f) / 0.018f) * ((r - 0.185f) / 0.018f));
                if (photon > 0.003f)
                    c = Color.Lerp(c, new Color(1f, 0.92f, 0.72f, 1f), Mathf.Clamp01(photon));

                // 暗核：r < 0.16 纯黑（事件视界）
                if (r < 0.16f)
                    c = new Color(0.004f, 0.004f, 0.012f, 1f);

                px[y * size + x] = new Color(c.r, c.g, c.b, 1f);   // 不透明
            }
        }
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.name = "BlackHoleTunnel";
        tex.SetPixels(px);
        tex.Apply(false, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        return tex;
    }

    // 山洞内壁贴图（完全不透明）：四周是黑色岩壁，中央是一个能看到外面光亮的洞口。
    // 用作第 4 关的通道底图，彻底遮住洞口之外的星空/驾驶室背景。
    public static Texture2D MakeCaveWallTexture(int size = 512)
    {
        Color[] px = new Color[size * size];
        float half = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f - half) / half;
                float dy = (y + 0.5f - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Atan2(dy, dx);

                // 洞口边缘不规则（岩壁轮廓），约 r=0.30
                float rim = 0.30f + 0.045f * Mathf.Sin(ang * 5f + 0.4f)
                                  + 0.030f * Mathf.Sin(ang * 9f + 1.8f)
                                  + 0.018f * (Noise(ang * 3f + 5f, 2f, 61) - 0.5f);
                float n = Noise(dx * 6f + 13f, dy * 6f + 7f, 73);
                float strata = 0.5f + 0.5f * Mathf.Sin(r * 30f + ang * 2.5f + n * 2.2f);

                Color c;
                if (r < rim)
                {
                    // 洞口内：能看到外面的光亮（柔和冷蓝天光），中心稍亮，边缘被岩壁压暗
                    float k = r / Mathf.Max(0.001f, rim);
                    Color sky = Color.Lerp(new Color(0.52f, 0.68f, 0.82f),
                                           new Color(0.16f, 0.26f, 0.38f), k);
                    float vign = 1f - Mathf.Pow(k, 3.5f) * 0.88f;
                    c = sky * vign;
                    // 洞口边缘的岩壁阴影
                    c *= Mathf.Lerp(0.35f, 1f, Mathf.Clamp01((rim - r) / 0.09f));
                }
                else
                {
                    // 洞壁：近黑的岩石，只有靠近洞口一圈有微弱反光，越往外越黑
                    float d = r - rim;
                    float lit = Mathf.Exp(-d * 7.5f);
                    Color rock = new Color(0.020f, 0.022f, 0.030f);
                    rock += new Color(0.085f, 0.080f, 0.072f) * lit;
                    rock += new Color(0.030f, 0.032f, 0.038f) * strata * lit * (0.5f + 0.5f * n);
                    rock *= 1f - Mathf.Clamp01(d * 0.9f);      // 四周彻底压黑
                    c = rock;
                }
                px[y * size + x] = new Color(c.r, c.g, c.b, 1f);   // 不透明
            }
        }
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.name = "CaveWall";
        tex.SetPixels(px);
        tex.Apply(false, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        return tex;
    }

    // 连续山洞通道内壁贴图（不透明、可平铺）：中心洞口透出外面天光，四周是连续的黑色岩壁，
    // 岩壁带「沿半径的层理 + 沿角度的辐射裂纹」，缩放/偏移 uv 时产生向洞口推进的纵深与弯道感。
    // 没有一圈圈方框，是一整条连续通道。
    public static Texture2D MakeCaveTunnelTexture(int size = 512)
    {
        Color[] px = new Color[size * size];
        float half = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f - half) / half;
                float dy = (y + 0.5f - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Atan2(dy, dx);

                // 洞口边缘略不规则（自然岩石轮廓，避免星形花瓣感）
                float rim = 0.30f + 0.018f * Mathf.Sin(ang * 5f + 0.4f)
                                  + 0.011f * Mathf.Sin(ang * 9f + 1.8f)
                                  + 0.012f * (Noise(ang * 3f + 5f, 2f, 61) - 0.5f);
                float n = Noise(dx * 7f + 13f, dy * 7f + 7f, 73);
                float n2 = Noise(dx * 3f + 31f, dy * 3f + 17f, 181);

                Color c;
                if (r < rim)
                {
                    // 洞口内：能看到外面的天光（柔和冷蓝白），中心最亮
                    float k = r / Mathf.Max(0.001f, rim);
                    Color sky = Color.Lerp(new Color(0.62f, 0.76f, 0.88f),
                                           new Color(0.18f, 0.28f, 0.40f), k);
                    c = sky * (1f - Mathf.Pow(k, 3.2f) * 0.82f);
                    c *= Mathf.Lerp(0.30f, 1f, Mathf.Clamp01((rim - r) / 0.08f));
                }
                else
                {
                    float d = r - rim;
                    // 沿半径的岩层（对数周期，缩放时自相似 → 连续推进感）
                    float logr = Mathf.Log(Mathf.Max(0.02f, r));
                    float strata = 0.5f + 0.5f * Mathf.Sin(logr * 30f + n2 * 3f + ang * 1.6f);
                    // 沿角度的辐射裂纹/岩块棱线
                    float crack = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(ang * 14f + Mathf.Sin(logr * 9f) * 1.3f), 8f);
                    float mottle = 0.5f + 0.5f * Mathf.Sin(logr * 17f + ang * 6f + n * 2.4f);

                    float lit = Mathf.Exp(-d * 5.2f);             // 洞口附近受天光照射
                    Color rock = new Color(0.014f, 0.016f, 0.021f);
                    rock += new Color(0.115f, 0.112f, 0.105f) * lit;
                    rock += new Color(0.055f, 0.058f, 0.066f) * strata * (0.35f + 0.65f * lit) * (0.5f + 0.5f * n);
                    rock += new Color(0.040f, 0.042f, 0.048f) * crack * lit;
                    rock += new Color(0.025f, 0.027f, 0.032f) * mottle * lit;
                    rock *= 1f - Mathf.Clamp01(d * 0.85f);        // 四周彻底压黑
                    c = rock;
                }
                px[y * size + x] = new Color(c.r, c.g, c.b, 1f);   // 不透明
            }
        }
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.name = "CaveTunnel";
        tex.SetPixels(px);
        tex.Apply(false, false);
        tex.wrapMode = TextureWrapMode.Repeat;   // uv 偏移时可平铺，避免越界
        tex.filterMode = FilterMode.Bilinear;
        return tex;
    }
}
