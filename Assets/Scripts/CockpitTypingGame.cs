using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if ENABLE_PICO_XR_SDK
using ByteDance.PICO.XR;
#endif

// 新玩法（旧 3D 驾驶舱与旧 UI 已全部移除）：
//   1) 背景图固定为 16:9 完整显示（Resources/cockpit_frame.png：原背景图的窗口区域透明，
//      驾驶舱外框/仪表/浑天仪作为前景固定不动；中央八卦盘已抹除，改为虚拟键盘显示）；
//   2) 窗口内是动态星空，鼠标移动即可自由环顾（无缝平铺平移，带平滑跟随）；
//   3) 星空上显示垂直排列的英文字母（每关单词 = 该关对应行星的英文名）：
//      字母大小不一、呈波浪形排布并持续起伏，带玻璃流体着色效果，并以 3D 旋转方式显示
//      （关卡越靠后摆幅越大、转速越快）；玩家用键盘打出对应字母即可通关（打对变绿并弹跳，
//      打错抖动变红，退格可撤销）；
//   4) 中央位置显示虚拟键盘（玻璃按键，始终水平可读并跟随驾驶室推进移动）：
//      每输入一个字母，对应按键点亮（打对常亮青绿、打错闪红，下一个待输入字母的按键呼吸提示）；
//   5) 难度递增：第 2 关起有飞碟随机从窗口外飞向屏幕，飞过字母时会把字母挡住（字母隐身闪烁），
//      关卡越靠后飞碟越密、越快、同时出现越多；
//   6) 通关后：驾驶室向前推进一点点（保持到下一关通关才继续推进，不再做倾斜）→ 播放通关音乐
//      → 出现黑洞（旋转吸积盘 + 暗核光子环）→ 解锁下一颗行星（依次九大行星）→
//      字母整体旋转 90° 继续出现 → 星空切换成另一幅画面 → 进入下一关；
//   7) 每关都有倒计时（HUD 右上角，最后 10 秒变红闪烁），时间归零 → 游戏结束（TIME'S UP / GAME OVER，
//      播放失败音乐，并播放语音提示“按 R 键，返回重新比赛” Resources/voice_restart.mp3，按 R 重新开始）；
//   8) 特殊关卡：
//      第 2 关（VENUS）—— 字母从窗口上方不断往下落（落到底部回到顶部并略微加速），
//                         打对字母后从窗口下沿发射追踪导弹，命中后爆炸把字母打掉；
//      第 3 关（EARTH）—— 屏幕像过山车一样左右摇摆、上下起伏（视野层周期晃动），
//                         字母从正前方（窗口中央、最大）向深空飞去，越来越小并向消失点汇聚；
//      第 4 关（MARS） —— 黑山洞通道：窗口里是一整条连续的山洞通道内壁（不是一圈圈方框），
//                         四周黑黑的岩壁，只有中央洞口能看到外面的天光，洞口之外一律全黑
//                         （不显示背景星空）；uvRect 缩放/偏移让岩壁持续向玩家涌来、并做 9 段 S 形弯曲；
//                         MARS 的字母贴在通道左右两侧墙壁/边缘上，近大远小、带 3D 侧倾；
//                         打对后字母发光放大并从墙上消散消失；走完一轮 9 个弯道若字母还没消灭完，
//                         就回到入口重新再走一次通道（已消灭的不再出现）；
//   9) 难度递增：关卡越靠后字母移动/旋转速度越快（LevelSpeedK，1.0x→约 1.96x），
//      驾驶室逐关向前推进（ClearPushStep，每通一关 +2.1%，第 9 关约 1.19x），
//      窗口内可见的星空范围越小（SkyZoomForLevel，视野放大 1.0x→约 1.76x），
//      字母整体逐关缩小（LetterScaleForLevel，屏幕上净尺寸 1.0→约 0.66），倒计时也越短；
//   10) 情景句：第三关（地球）与第七关（天王星）在窗口上方显示一句描述该星球的英文句子，忽隐忽现；
//   11) 九关全部通关后驾驶室回到原位并显示通关横幅，按 R 可重新开始。
[DisallowMultipleComponent]
public class CockpitTypingGame : MonoBehaviour
{
    const int LevelCount = 9;
    static readonly string[] Words = SkyArt.PlanetNames;

    // ---- 关卡玩法模式 ----
    const int ModeWave = 0;      // 经典波浪 + 3D 旋转
    const int ModeFalling = 1;   // 第 2 关：字母下落 + 导弹
    const int ModeDepth = 2;     // 第 3 关：过山车晃动 + 字母纵深飞行
    const int ModeOrbit = 3;     // （旧）轨道解谜，现第 4 关已改为立体迷宫
    const int ModeMaze = 4;      // 第 4 关：走进 3D 走廊迷宫，墙壁上显示文字，打字后文字消散
    // 第 4 关 3D 弯曲通道迷宫（lettersRoot 局部坐标，原点 = 窗口中心）
    const int MazeTurns = 9;             // 通道的弯道数量（9 段 S 形摆动，对应九大行星）
    const float MazeBendAmp = 330f;      // 通道中心线的左右弯曲幅度（字母贴壁用）
    const float MazeRingFar = 0.10f;     // 字母在远端的最小缩放
    const float MazeRingNear = 1.55f;    // 字母在近端的最大缩放
    const float MazeTravelSpeed = 0.13f; // 通道行进速度（一轮/秒的占比，随关卡加速）
    const float MazeWallX = 430f;        // 左右墙面上字母的横向距离
    const float MazeVanishTime = 0.62f;  // 打对后文字消散时长

    // 第 2 关下落参数（lettersRoot 局部坐标，原点 = WindowCenter）
    const float FallTopY = 262f;
    const float FallBottomY = -270f;
    const float FallMaxSpeed = 235f;

    // 第 3 关纵深参数
    const float DepthNear = 1.0f;
    const float DepthFar = 3.6f;
    const float DepthFocal = 1.62f;
    const float DepthSpeed = 0.62f;
    const float DepthCenterX = 0f;
    const float DepthCenterY = -8f;

    // （旧）第 4 关轨道解谜参数，现未启用，保留备用（lettersRoot 局部坐标）
    const float OrbitCenterX = 0f;
    const float OrbitCenterY = -12f;
    const float OrbitRx = 430f, OrbitRy = 150f;
    const float OrbitTiltDeg = -8f;
    const float OrbitSpeed = 0.52f;      // 真字母公转角速度（弧度/秒）
    const float DecoyRx = 255f, DecoyRy = 86f;
    const float DecoySpeed = -0.42f;     // 干扰字母内圈反向旋转
    static readonly char[] OrbitDecoys = { 'X', 'T', 'N' };

    // ---- 窗口安全区（Stage 归一化坐标：左下 (0,0)，右上 (1,1)）----
    static readonly Vector2 WindowCenter = new Vector2(0.5f, 0.638f);
    static readonly Vector2 BlackHoleCenter = new Vector2(0.5f, 0.648f);
    const float PlanetRowY = 0.422f;
    // 行星行中心与间距：窗口下沿左侧有浑天仪遮挡（安全区约 0.254..0.854），
    // 因此整行以窗口可见区中心 0.554 为基准排布，保证 MERCURY 的球体和标签完整可见
    const float PlanetRowCenterX = 0.554f;
    const float PlanetSpacingX = 0.062f;

    // ---- 字母排版（大小不一 + 波浪形）----
    const float LetterSpacing = 66f;
    const int LetterFontSize = 58;

    // ---- 虚拟键盘（覆盖中央八卦盘区域）----
    const float KeyboardCenterX = 0.505f;
    const float KeyboardCenterY = 0.24f;
    const float KeyW = 46f, KeyH = 36f, KeyGapX = 4f, KeyGapY = 4f;
    const float KeyScale = 1.5f;   // 虚拟键盘整体放大系数（原尺寸偏小，等比放大更易看清/点击）
    static readonly string[] KeyRows = { "QWERTYUIOP", "ASDFGHJKL", "ZXCVBNM" };
    static readonly Color KeyIdleColor = new Color(0.62f, 0.78f, 0.95f, 0.55f);
    static readonly Color KeyLitColor = new Color(0.45f, 1f, 0.80f, 0.98f);
    static readonly Color KeyFlashColor = new Color(1f, 0.35f, 0.32f, 0.95f);
    static readonly Color KeyLabelIdle = new Color(0.72f, 0.86f, 1f, 0.85f);
    static readonly Color KeyLabelLit = new Color(1f, 1f, 0.95f, 1f);

    // ---- 通关时驾驶室向前推进量（不再做 45° 倾斜）----
    const float ClearPushStep = 0.021f;   // 每通一关向前推进一点点（约 2.1% 靠近窗口），保持到下一关通关才继续推进

    // ---- 星空平铺（1024x512 贴图按 16:9 舞台显示，像素保持正方形）----
    const float UvW = 1f;
    const float UvH = 1.125f;

    enum State { Playing, Transition, Finished, GameOver }

    class PlanetSlot
    {
        public RectTransform root;
        public Image image;
        public Text label;
        public CanvasGroup group;
    }

    static Font font;

    Canvas canvas;
    RectTransform stageRt;
    RectTransform worldRoot;       // 天空 + 效果 + 字母 + 相框 + 键盘（通关时整体向前推进）
    RectTransform viewRoot;        // 视野层：天空/黑洞/行星/字母/飞碟/导弹（第 3 关过山车晃动作用于此，相框固定不动）
    RawImage skyImage;
    Texture2D frameTex;
    Texture2D frameTexMr;                  // 半透明驾驶舱边框（MR 模式用）
    UnityEngine.UI.Image blackBackdrop;    // 全屏黑底（MR 模式下隐藏，透出真实环境）
    RawImage frameImg;                     // 相框（MR 模式下换成半透明贴图）
    bool mrMode;                           // 当前是否处于 MR（透视）模式
    readonly Texture2D[] skyTextures = new Texture2D[LevelCount];
    readonly Texture2D[] planetTextures = new Texture2D[LevelCount];

    // 共享美术 / 材质 / 音频
    Texture2D fluidTex;
    Material glassMat;             // 字母用玻璃流体材质
    Material keyGlassMat;          // 按键用玻璃流体材质（描边宽度更大）
    Sprite glowSprite;
    Sprite glassPanelSprite;
    AudioSource audioSource;

    // 虚拟键盘
    RectTransform keyboardRoot;
    float keyboardPanelW, keyboardPanelH;
    readonly Image[] keyBg = new Image[26];
    readonly Image[] keyGlow = new Image[26];
    readonly Text[] keyLabel = new Text[26];
    readonly RectTransform[] keyRts = new RectTransform[26];
    readonly bool[] keyLit = new bool[26];
    readonly float[] keyFlash = new float[26];
    readonly float[] keyPop = new float[26];

    // 手势打字（PICO 手部追踪）：捏合射线指向虚拟键盘按键 → 打字，与键盘/触屏并存
#if ENABLE_PICO_XR_SDK
    const bool HandTypingEnabled = true;      // 手势打字总开关
    const float HandRayMaxDistance = 12f;     // 手势射线最大有效距离（米）
    const float HandFocusPlaneDist = 1.6f;    // 键盘交互平面到相机的距离（米），真机校准用
    readonly bool[] handPinchPrev = new bool[2];   // 左右手上一次的捏合状态（取上升沿，避免连发）
    bool handWarned;                               // 手部追踪不可用时只警告一次
#endif

    // 飞碟（后期关卡出现，飞向屏幕并遮挡字母）
    class Ufo
    {
        public RectTransform rt;
        public Image img;
        public Vector2 start, target, perp;
        public float t, dur, scaleFrom, scaleTo, wobble, phase;
        public float sizePx;
    }
    RectTransform ufoLayer;
    readonly List<Ufo> ufos = new List<Ufo>();
    float ufoTimer;
    Sprite ufoSprite;
    bool[] letterBlocked = new bool[0];
    System.Random rng = new System.Random(20261216);

    // 第 2 关：导弹与爆炸
    class Missile
    {
        public RectTransform rt;
        public Image img;
        public int targetIndex;
        public Vector2 pos;      // 舞台局部像素坐标（原点舞台中心）
        public float speed;
        public float trail;
    }
    class Explosion
    {
        public RectTransform rt;
        public Image img;
        public float t, dur, sizePx;
    }
    RectTransform fxLayer;       // 导弹/爆炸层（位于字母、飞碟之上，相框之下）
    Sprite missileSprite, explosionSprite;
    readonly List<Missile> missiles = new List<Missile>();
    readonly List<Explosion> explosions = new List<Explosion>();

    // 第 2/3 关字母运动状态
    bool[] letterKilled = new bool[0];
    float[] fallX = new float[0], fallY = new float[0], fallSpeed = new float[0];
    float[] depthZ = new float[0], depthX = new float[0], depthY = new float[0];

    // 第 3 关过山车晃动权重（0 = 平静，1 = 全幅晃动）
    float swayWeight;

    // （旧）第 4 关轨道解谜状态，现未启用，保留备用
    Sprite orbitRingSprite;
    RectTransform orbitRingRt, orbitDecoyRingRt, orbitCoreRt;
    Image orbitCoreImg;
    float[] orbitAngle = new float[0], orbitAngVel = new float[0], orbitCapture = new float[0];
    readonly List<Text> decoyTexts = new List<Text>();
    readonly List<RectTransform> decoyRts = new List<RectTransform>();
    float[] decoyAngle = new float[0], decoySpeed = new float[0];

    // 第 4 关：黑洞通道状态
    Texture2D caveTunnelTex;                             // 连续山洞通道内壁贴图（不透明）
    RawImage mazeTunnelRaw;                              // 通道内壁（uvRect 缩放/偏移做推进与弯道）
    RectTransform mazeRoot;                              // 走廊层（星空之上、字母之下）
    float mazeTravel;                                    // 本轮行进进度 0→1（走完 9 个弯道）
    int mazeLoopCount;                                   // 已重走次数（字母未清空则循环重走）
    float[] mazeWallSide = new float[0];                 // 字母所在墙：-1 左墙 / +1 右墙
    float[] mazePhase = new float[0];                    // 字母沿走廊的相位（0 远 → 1 近）
    float[] mazeVanish = new float[0];                   // 打对后消散进度 0→1
    readonly List<Image> mazeGlows = new List<Image>();   // 文字消散时的发光光晕（与字母一一对应）
    CanvasGroup mazeGroup;                              // 走廊层整体淡出（坠入黑洞时）
    bool mazeDiving;                                   // 通道走完 → 正在坠入黑洞
    bool mazeTypingOpen;                               // 字母从黑洞喷出落位后才允许打字
    int mazeSeq;                                       // 黑洞流程协程序号（重开/失败时失效旧协程）
    float diveWeight;                                  // 坠入黑洞的过山车晃动权重
    float mazeSprayT = -1f;                            // 字母喷出动画计时（<0 未开始）

    // 倒计时
    Text timerText;
    float timeLeft;

    // 星空视野缩放（关卡越靠后可见范围越小）
    float skyZoomCur = 1f;

    // 失败语音提示（Resources/voice_restart.mp3：“按 R 键，返回重新比赛”）
    AudioClip voiceRestartClip;
    bool voiceLoadTried;

    RectTransform lettersRoot;
    CanvasGroup lettersGroup;
    readonly List<Text> letterTexts = new List<Text>();
    readonly List<RectTransform> letterRts = new List<RectTransform>();
    float[] letterPops = new float[0];
    Vector2[] letterBasePos = new Vector2[0];
    float wrongFlash;
    float letterShake;

    float worldTilt;
    float worldTiltScale = 1f;
    float worldForward;          // 累计向前推进量（0 = 原位）

    RectTransform bhRoot, bhDiskRt, bhCoreRt;
    CanvasGroup bhGroup;
    Text bannerText, revealText, levelText, hintText, sentenceText;
    CanvasGroup bannerGroup, revealGroup, sentenceGroup;
    readonly PlanetSlot[] planetSlots = new PlanetSlot[LevelCount];
    int highlightIndex = -1;
    bool highlightPulse;

    State state = State.Playing;
    int level;
    string word = "";
    int progress;
    // 第 5 关起一关要依次打多个英文单词：词序表 + 当前词序号
    string[] levelWords;
    int wordIndex;
    float currentAngle;
    float levelStartTime;

    Vector2 pan, panTarget;
    Vector2 lastMouse;
    bool hasLastMouse;

    // ======================= 启动 =======================

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (FindObjectOfType<CockpitTypingGame>() != null) return;
        new GameObject("CockpitTypingGame").AddComponent<CockpitTypingGame>();
    }

    void Start()
    {
        HideLegacySceneUI();
        LoadSharedArt();
        BuildUI();
        LoadTextures();
        SetupAudio();
        pan = Vector2.zero; panTarget = Vector2.zero;
        currentAngle = 0f;
        SetWorldPush(0f);
        skyImage.color = Color.white;
        StartLevel(0);
        Debug.Log("[星空打字] 已启动：背景 16:9 固定，窗口星空随鼠标移动，输入字母通关；八卦盘为虚拟键盘，字母波浪玻璃流体显示。");
    }

    // 共享美术：流体噪声贴图 + 玻璃流体材质 + 键盘用精灵
    void LoadSharedArt()
    {
        fluidTex = SkyArt.MakeFluidTexture(256);
        Texture2D glowTex = SkyArt.MakeSoftGlow(64);
        glowSprite = Sprite.Create(glowTex, new Rect(0f, 0f, 64f, 64f), new Vector2(0.5f, 0.5f), 100f);
        Texture2D panelTex = SkyArt.MakeGlassPanelTexture(64, 16f);
        glassPanelSprite = Sprite.Create(panelTex, new Rect(0f, 0f, 64f, 64f), new Vector2(0.5f, 0.5f), 100f,
            0, SpriteMeshType.FullRect, new Vector4(22f, 22f, 22f, 22f));
        Texture2D ufoTex = SkyArt.MakeUfoTexture(256);
        ufoSprite = Sprite.Create(ufoTex, new Rect(0f, 0f, 256f, 256f), new Vector2(0.5f, 0.5f), 100f);
        Texture2D missileTex = SkyArt.MakeMissileTexture(128, 192);
        missileSprite = Sprite.Create(missileTex, new Rect(0f, 0f, 128f, 192f), new Vector2(0.5f, 0.5f), 100f);
        Texture2D boomTex = SkyArt.MakeExplosionTexture(256);
        explosionSprite = Sprite.Create(boomTex, new Rect(0f, 0f, 256f, 256f), new Vector2(0.5f, 0.5f), 100f);
        Texture2D ringTex = SkyArt.MakeOrbitRingTexture(256);
        orbitRingSprite = Sprite.Create(ringTex, new Rect(0f, 0f, 256f, 256f), new Vector2(0.5f, 0.5f), 100f);
        caveTunnelTex = SkyArt.MakeCaveTunnelTexture(512);

        Shader gs = Resources.Load<Shader>("Shaders/GlassFluidUI");
        if (gs == null) gs = Shader.Find("Cockpit/GlassFluidUI");
        if (gs != null)
        {
            glassMat = new Material(gs);
            glassMat.name = "GlassFluid_Letter";
            glassMat.SetTexture("_FluidTex", fluidTex);
            glassMat.SetFloat("_FluidScale", 0.0045f);
            glassMat.SetFloat("_FluidSpeed", 0.11f);
            glassMat.SetFloat("_EdgeWidth", 0.0016f);
            glassMat.SetFloat("_RimPower", 2.3f);
            glassMat.SetFloat("_BodyAlpha", 0.72f);

            keyGlassMat = new Material(gs);
            keyGlassMat.name = "GlassFluid_Key";
            keyGlassMat.SetTexture("_FluidTex", fluidTex);
            keyGlassMat.SetFloat("_FluidScale", 0.0065f);
            keyGlassMat.SetFloat("_FluidSpeed", 0.16f);
            keyGlassMat.SetFloat("_EdgeWidth", 0.035f);
            keyGlassMat.SetFloat("_RimPower", 1.5f);
            keyGlassMat.SetFloat("_BodyAlpha", 0.52f);
        }
    }

    void SetupAudio()
    {
        if (audioSource == null)
        {
            GameObject go = new GameObject("CockpitAudio");
            go.transform.SetParent(transform, false);
            audioSource = go.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
            audioSource.volume = 0.9f;
        }
        if (FindObjectOfType<AudioListener>() == null) gameObject.AddComponent<AudioListener>();
    }

    void PlayClearMusic(int lv)
    {
        if (audioSource == null) return;
        AudioClip clip = ChimeSynth.GetClearClip(lv);
        if (clip != null)
        {
            audioSource.PlayOneShot(clip, 0.9f);
            Debug.Log("[星空打字] 播放通关音乐：第 " + (lv + 1) + " 关（" + clip.length.ToString("0.0") + "s）");
        }
    }

    void PlayKeyTick(bool ok)
    {
        if (audioSource == null) return;
        AudioClip clip = ok ? ChimeSynth.TickClip : ChimeSynth.WrongClip;
        if (clip != null) audioSource.PlayOneShot(clip, ok ? 0.22f : 0.30f);
    }

    void PlayOneShot(AudioClip clip, float vol)
    {
        if (audioSource == null || clip == null) return;
        audioSource.PlayOneShot(clip, vol);
    }

    // 兜底：如果场景里还残留旧 UI 画布（示例 UI 等），全部关闭，只留新游戏画布
    static void HideLegacySceneUI()
    {
        string[] names = { "ListItemHostCanvas", "TabBarHostCanvas", "PicoListItemPanel", "PicoTabBarPanel", "Canvas" };
        foreach (GameObject go in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            if (go == null) continue;
            foreach (string n in names)
            {
                if (go.name == n) { go.SetActive(false); break; }
            }
        }
    }

    static Font GetFont()
    {
        if (font == null)
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        }
        return font;
    }

    // 中文字体（谜语用）：Resources/Fonts/NotoSansSC.otf，加载失败则回退内置字体
    static Font chineseFont;
    static Font GetChineseFont()
    {
        if (chineseFont == null)
            chineseFont = Resources.Load<Font>("Fonts/NotoSansSC");
        return chineseFont != null ? chineseFont : GetFont();
    }

    Texture2D LoadFrameTexture()
    {
        // 首选 Resources 里的透明窗口相框（窗口区域 alpha=0，透出后面的动态星空）
        Texture2D tex = Resources.Load<Texture2D>("cockpit_frame");
        if (tex == null)
        {
            string p = System.IO.Path.Combine(Application.dataPath, "Resources", "cockpit_frame.png");
            if (System.IO.File.Exists(p))
            {
                try
                {
                    byte[] data = System.IO.File.ReadAllBytes(p);
                    Texture2D t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (t.LoadImage(data)) tex = t;
                }
                catch { tex = null; }
            }
        }
        if (tex == null)
        {
            // 最后兜底：原始背景图（窗口不透明，游戏仍可运行）
            tex = Resources.Load<Texture2D>("image_373312b1");
            if (tex == null)
            {
                string p2 = System.IO.Path.Combine(Application.dataPath, "Textures", "cockpit_background.jpg");
                if (System.IO.File.Exists(p2))
                {
                    try
                    {
                        byte[] data = System.IO.File.ReadAllBytes(p2);
                        Texture2D t = new Texture2D(2, 2, TextureFormat.RGB24, false);
                        if (t.LoadImage(data)) tex = t;
                    }
                    catch { tex = null; }
                }
            }
        }
        if (tex != null) tex.wrapMode = TextureWrapMode.Clamp;
        return tex;
    }

    // ======================= UI 构建 =======================

    static RectTransform NewStretch(Transform parent, string name)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        return rt;
    }

    static Text MakeText(Transform parent, string name, string value, int size, Color color, TextAnchor align,
        Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 sizeDelta, bool bold)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = sizeDelta;
        Text t = go.AddComponent<Text>();
        t.font = GetFont();
        t.fontSize = size;
        t.color = color;
        t.text = value;
        t.alignment = align;
        t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        Shadow sh = go.AddComponent<Shadow>();
        sh.effectColor = new Color(0f, 0f, 0f, 0.85f);
        sh.effectDistance = new Vector2(2f, -2f);
        return t;
    }

    void BuildUI()
    {
        GameObject canvasGo = new GameObject("CockpitGameCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5000;
        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        RectTransform canvasRt = canvasGo.GetComponent<RectTransform>();

        // 全屏黑底（非 16:9 屏幕上下/左右留黑边）
        GameObject bgGo = new GameObject("BlackBackdrop", typeof(RectTransform), typeof(Image));
        RectTransform bgRt = bgGo.GetComponent<RectTransform>();
        bgRt.SetParent(canvasRt, false);
        bgRt.anchorMin = Vector2.zero; bgRt.anchorMax = Vector2.one;
        bgRt.offsetMin = Vector2.zero; bgRt.offsetMax = Vector2.zero;
        Image bgImg = bgGo.GetComponent<Image>();
        bgImg.color = Color.black;
        bgImg.raycastTarget = false;
        blackBackdrop = bgImg;

        // 16:9 舞台：完整显示整张背景图，不裁切
        GameObject stageGo = new GameObject("Stage16x9", typeof(RectTransform));
        stageRt = stageGo.GetComponent<RectTransform>();
        stageRt.SetParent(canvasRt, false);
        stageRt.anchorMin = Vector2.zero; stageRt.anchorMax = Vector2.one;
        stageRt.offsetMin = Vector2.zero; stageRt.offsetMax = Vector2.zero;
        AspectRatioFitter arf = stageGo.AddComponent<AspectRatioFitter>();
        arf.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        arf.aspectRatio = 16f / 9f;
        // 舞台裁切：第 3 关视野层晃动/旋转时，星空不会溢出 16:9 舞台到两侧黑边上
        stageGo.AddComponent<RectMask2D>();

        // 0) 世界层：视野层 + 固定相框 + 虚拟键盘（通关时整体向前推进；HUD 不随之推进）
        worldRoot = NewStretch(stageRt, "World");
        // 0.1) 视野层：天空/效果/字母/飞碟/导弹（第 3 关过山车晃动只作用于视野层，相框固定不动）
        viewRoot = NewStretch(worldRoot, "ViewRoot");

        // 1) 动态星空（铺满舞台，仅窗口透明处可见）
        GameObject skyGo = new GameObject("SkyView", typeof(RectTransform), typeof(RawImage));
        RectTransform skyRt = skyGo.GetComponent<RectTransform>();
        skyRt.SetParent(viewRoot, false);
        skyRt.anchorMin = Vector2.zero; skyRt.anchorMax = Vector2.one;
        skyRt.offsetMin = Vector2.zero; skyRt.offsetMax = Vector2.zero;
        skyImage = skyGo.GetComponent<RawImage>();
        skyImage.raycastTarget = false;
        skyImage.uvRect = new Rect(0f, 0f, UvW, UvH);

        // 2) 效果层：位于星空之上、相框之下 —— 相框不透明处会自然遮挡，形成"透过窗口看到"的效果
        RectTransform fx = NewStretch(viewRoot, "EffectsLayer");

        // 2.1 黑洞
        GameObject bhGo = new GameObject("BlackHole", typeof(RectTransform));
        bhRoot = bhGo.GetComponent<RectTransform>();
        bhRoot.SetParent(fx, false);
        bhRoot.anchorMin = bhRoot.anchorMax = BlackHoleCenter;
        bhRoot.pivot = new Vector2(0.5f, 0.5f);
        bhRoot.anchoredPosition = Vector2.zero;
        bhRoot.sizeDelta = new Vector2(360f, 360f);
        bhGroup = bhGo.AddComponent<CanvasGroup>();
        bhGroup.alpha = 0f; bhGroup.interactable = false; bhGroup.blocksRaycasts = false;

        GameObject diskGo = new GameObject("Disk", typeof(RectTransform), typeof(Image));
        bhDiskRt = diskGo.GetComponent<RectTransform>();
        bhDiskRt.SetParent(bhRoot, false);
        bhDiskRt.anchorMin = Vector2.zero; bhDiskRt.anchorMax = Vector2.one;
        bhDiskRt.offsetMin = Vector2.zero; bhDiskRt.offsetMax = Vector2.zero;
        diskGo.GetComponent<Image>().raycastTarget = false;

        GameObject coreGo = new GameObject("Core", typeof(RectTransform), typeof(Image));
        bhCoreRt = coreGo.GetComponent<RectTransform>();
        bhCoreRt.SetParent(bhRoot, false);
        bhCoreRt.anchorMin = bhCoreRt.anchorMax = new Vector2(0.5f, 0.5f);
        bhCoreRt.pivot = new Vector2(0.5f, 0.5f);
        bhCoreRt.anchoredPosition = Vector2.zero;
        bhCoreRt.sizeDelta = new Vector2(250f, 250f);
        coreGo.GetComponent<Image>().raycastTarget = false;

        bhRoot.gameObject.SetActive(false);

        // 2.2 九大行星槽位（依次解锁）
        for (int i = 0; i < LevelCount; i++) planetSlots[i] = BuildPlanetSlot(fx, i);

        // 3) 字母层（容器绕中心旋转，每关 +90°）
        GameObject lettersGo = new GameObject("LettersRoot", typeof(RectTransform), typeof(CanvasGroup));
        lettersRoot = lettersGo.GetComponent<RectTransform>();
        lettersRoot.SetParent(viewRoot, false);
        lettersRoot.anchorMin = lettersRoot.anchorMax = WindowCenter;
        lettersRoot.pivot = new Vector2(0.5f, 0.5f);
        lettersRoot.anchoredPosition = Vector2.zero;
        lettersRoot.sizeDelta = new Vector2(10f, 10f);
        lettersGroup = lettersGo.GetComponent<CanvasGroup>();
        lettersGroup.alpha = 1f; lettersGroup.interactable = false; lettersGroup.blocksRaycasts = false;

        // 3.5) 飞碟层：位于字母之上、相框之下 —— 飞碟从窗口外飞向屏幕，挡住字母显示
        ufoLayer = NewStretch(viewRoot, "UfoLayer");

        // 3.6) 导弹/爆炸层：位于飞碟之上、相框之下（第 2 关发射导弹打掉下落字母）
        fxLayer = NewStretch(viewRoot, "MissileFxLayer");

        // 4) 固定相框（窗口透明，其余不透明：压住越界的字母/行星/黑洞）
        GameObject frameGo = new GameObject("Frame", typeof(RectTransform), typeof(RawImage));
        RectTransform frameRt = frameGo.GetComponent<RectTransform>();
        frameRt.SetParent(worldRoot, false);
        frameRt.anchorMin = Vector2.zero; frameRt.anchorMax = Vector2.one;
        frameRt.offsetMin = Vector2.zero; frameRt.offsetMax = Vector2.zero;
        frameImg = frameGo.GetComponent<RawImage>();
        frameImg.raycastTarget = false;
        frameTex = LoadFrameTexture();
        frameImg.texture = frameTex;
        frameImg.color = Color.white;
        // 半透明驾驶舱边框：MR 模式替换用，加载失败则回退到不透明原图
        frameTexMr = Resources.Load<Texture2D>("cockpit_frame_mr");
        if (frameTexMr == null) frameTexMr = frameTex;

        // 4.5) 虚拟键盘：屏幕空间显示（始终水平可读），自动跟随倾斜后的八卦盘位置
        BuildKeyboard();

        // 4.6) 屏幕空间叠加层：通关横幅 / 行星名（不随驾驶室倾斜，始终水平可读）
        RectTransform overlay = NewStretch(stageRt, "OverlayBanner");
        bannerText = MakeText(overlay, "BannerText", "", 32, new Color(1f, 0.94f, 0.74f, 1f), TextAnchor.MiddleCenter,
            new Vector2(0.5f, 0.868f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1000f, 46f), true);
        bannerGroup = bannerText.gameObject.AddComponent<CanvasGroup>();
        bannerGroup.alpha = 0f; bannerGroup.interactable = false; bannerGroup.blocksRaycasts = false;

        revealText = MakeText(overlay, "RevealText", "", 24, new Color(0.68f, 0.95f, 1f, 1f), TextAnchor.MiddleCenter,
            new Vector2(0.5f, 0.834f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1000f, 36f), true);
        revealGroup = revealText.gameObject.AddComponent<CanvasGroup>();
        revealGroup.alpha = 0f; revealGroup.interactable = false; revealGroup.blocksRaycasts = false;

        // 情景句（第 3 关起，第 5 关起为长谜语）：读谜语推出行星名再打出来，文字忽隐忽现
        sentenceText = MakeText(overlay, "SentenceText", "", 26, new Color(0.85f, 0.92f, 1f, 1f), TextAnchor.MiddleCenter,
            new Vector2(0.5f, 0.872f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1720f, 120f), true);
        sentenceText.font = GetChineseFont();                         // 中文谜语专用字体
        sentenceText.lineSpacing = 1.15f;
        sentenceText.horizontalOverflow = HorizontalWrapMode.Wrap;   // 长谜语自动换行
        sentenceText.verticalOverflow = VerticalWrapMode.Overflow;
        sentenceGroup = sentenceText.gameObject.AddComponent<CanvasGroup>();
        sentenceGroup.alpha = 0f; sentenceGroup.interactable = false; sentenceGroup.blocksRaycasts = false;

        // 5) HUD（保持在屏幕坐标系，不随驾驶室倾斜）
        RectTransform hud = NewStretch(stageRt, "Hud");
        levelText = MakeText(hud, "LevelText", "", 34, new Color(0.95f, 0.98f, 1f, 1f), TextAnchor.UpperLeft,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(42f, -20f), new Vector2(700f, 46f), true);
        hintText = MakeText(hud, "HintText", "", 17, new Color(0.82f, 0.90f, 1f, 0.92f), TextAnchor.UpperLeft,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -66f), new Vector2(1700f, 26f), false);
        timerText = MakeText(hud, "TimerText", "", 34, new Color(0.95f, 0.98f, 1f, 1f), TextAnchor.UpperRight,
            new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-42f, -20f), new Vector2(460f, 46f), true);
    }

    PlanetSlot BuildPlanetSlot(Transform parent, int i)
    {
        PlanetSlot slot = new PlanetSlot();
        GameObject go = new GameObject("PlanetSlot_" + i, typeof(RectTransform));
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        float u = PlanetRowCenterX + (i - 4) * PlanetSpacingX;
        rt.anchorMin = rt.anchorMax = new Vector2(u, PlanetRowY);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(84f, 84f);
        slot.root = rt;
        slot.group = go.AddComponent<CanvasGroup>();
        slot.group.alpha = 0f; slot.group.interactable = false; slot.group.blocksRaycasts = false;

        GameObject imgGo = new GameObject("Planet", typeof(RectTransform), typeof(Image));
        RectTransform imgRt = imgGo.GetComponent<RectTransform>();
        imgRt.SetParent(rt, false);
        imgRt.anchorMin = Vector2.zero; imgRt.anchorMax = Vector2.one;
        imgRt.offsetMin = Vector2.zero; imgRt.offsetMax = Vector2.zero;
        Image img = imgGo.GetComponent<Image>();
        img.preserveAspect = true;
        img.raycastTarget = false;
        slot.image = img;

        Text lbl = MakeText(rt, "Label", SkyArt.PlanetNames[i], 12, new Color(0.86f, 0.93f, 1f, 0.95f), TextAnchor.MiddleCenter,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -47f), new Vector2(118f, 16f), true);
        slot.label = lbl;

        go.SetActive(false);
        return slot;
    }

    // ======================= 虚拟键盘（覆盖中央八卦盘）=======================

    void BuildKeyboard()
    {
        GameObject kbGo = new GameObject("VirtualKeyboard", typeof(RectTransform));
        keyboardRoot = kbGo.GetComponent<RectTransform>();
        keyboardRoot.SetParent(stageRt, false);
        // 屏幕空间居中锚点：每帧按世界倾斜角把键盘放到"倾斜后的八卦盘"位置（保持水平可读）
        keyboardRoot.anchorMin = keyboardRoot.anchorMax = new Vector2(0.5f, 0.5f);
        keyboardRoot.pivot = new Vector2(0.5f, 0.5f);
        keyboardRoot.anchoredPosition = Vector2.zero;

        int rows = KeyRows.Length;
        float keyW = KeyW * KeyScale, keyH = KeyH * KeyScale;
        float gapX = KeyGapX * KeyScale, gapY = KeyGapY * KeyScale;
        float rowW0 = KeyRows[0].Length * keyW + (KeyRows[0].Length - 1) * gapX;
        float panelW = rowW0 + 34f;
        float panelH = rows * keyH + (rows - 1) * gapY + 26f;
        keyboardRoot.sizeDelta = new Vector2(panelW, panelH);
        keyboardPanelW = panelW + 12f;
        keyboardPanelH = panelH + 12f;

        // 深色玻璃底板（八卦盘已抹除，键盘面板直接作为"虚拟屏幕"显示在控制台中央）
        GameObject panelGo = new GameObject("Panel", typeof(RectTransform), typeof(Image));
        RectTransform panelRt = panelGo.GetComponent<RectTransform>();
        panelRt.SetParent(keyboardRoot, false);
        panelRt.anchorMin = Vector2.zero; panelRt.anchorMax = Vector2.one;
        panelRt.offsetMin = new Vector2(-6f, -6f); panelRt.offsetMax = new Vector2(6f, 6f);
        Image panelImg = panelGo.GetComponent<Image>();
        panelImg.sprite = glassPanelSprite;
        panelImg.type = Image.Type.Sliced;
        panelImg.color = new Color(0.04f, 0.08f, 0.16f, 0.86f);
        panelImg.raycastTarget = false;

        for (int r = 0; r < rows; r++)
        {
            string row = KeyRows[r];
            float rw = row.Length * keyW + (row.Length - 1) * gapX;
            float y = (rows - 1) * 0.5f * (keyH + gapY) - r * (keyH + gapY);
            for (int c = 0; c < row.Length; c++)
            {
                char ch = row[c];
                int idx = ch - 'A';
                float x = -rw * 0.5f + keyW * 0.5f + c * (keyW + gapX);

                GameObject kGo = new GameObject("Key_" + ch, typeof(RectTransform));
                RectTransform kRt = kGo.GetComponent<RectTransform>();
                kRt.SetParent(keyboardRoot, false);
                kRt.anchorMin = kRt.anchorMax = new Vector2(0.5f, 0.5f);
                kRt.pivot = new Vector2(0.5f, 0.5f);
                kRt.anchoredPosition = new Vector2(x, y);
                kRt.sizeDelta = new Vector2(keyW, keyH);
                keyRts[idx] = kRt;

                // 点亮时的柔光（垫在按键后面）
                GameObject gGo = new GameObject("Glow", typeof(RectTransform), typeof(Image));
                RectTransform gRt = gGo.GetComponent<RectTransform>();
                gRt.SetParent(kRt, false);
                gRt.anchorMin = Vector2.zero; gRt.anchorMax = Vector2.one;
                float glowPad = 18f * KeyScale;
                gRt.offsetMin = new Vector2(-glowPad, -glowPad); gRt.offsetMax = new Vector2(glowPad, glowPad);
                Image gImg = gGo.GetComponent<Image>();
                gImg.sprite = glowSprite;
                gImg.color = new Color(0.45f, 1f, 0.85f, 0f);
                gImg.raycastTarget = false;
                keyGlow[idx] = gImg;

                // 玻璃按键
                GameObject bGo = new GameObject("Bg", typeof(RectTransform), typeof(Image));
                RectTransform bRt = bGo.GetComponent<RectTransform>();
                bRt.SetParent(kRt, false);
                bRt.anchorMin = Vector2.zero; bRt.anchorMax = Vector2.one;
                bRt.offsetMin = Vector2.zero; bRt.offsetMax = Vector2.zero;
                Image bImg = bGo.GetComponent<Image>();
                bImg.sprite = glassPanelSprite;
                bImg.type = Image.Type.Sliced;
                if (keyGlassMat != null) bImg.material = keyGlassMat;
                bImg.color = KeyIdleColor;
                bImg.raycastTarget = false;
                keyBg[idx] = bImg;

                // 键帽字母
                GameObject tGo = new GameObject("Label", typeof(RectTransform));
                RectTransform tRt = tGo.GetComponent<RectTransform>();
                tRt.SetParent(kRt, false);
                tRt.anchorMin = Vector2.zero; tRt.anchorMax = Vector2.one;
                tRt.offsetMin = Vector2.zero; tRt.offsetMax = Vector2.zero;
                Text t = tGo.AddComponent<Text>();
                t.font = GetFont();
                t.fontSize = Mathf.RoundToInt(20f * KeyScale);
                t.fontStyle = FontStyle.Bold;
                t.alignment = TextAnchor.MiddleCenter;
                t.text = ch.ToString();
                t.color = KeyLabelIdle;
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                t.verticalOverflow = VerticalWrapMode.Overflow;
                t.raycastTarget = false;
                Shadow sh = tGo.AddComponent<Shadow>();
                sh.effectColor = new Color(0f, 0f, 0f, 0.7f);
                sh.effectDistance = new Vector2(1f, -1f);
                keyLabel[idx] = t;
            }
        }
    }

#if ENABLE_PICO_XR_SDK
    // 手势打字：读取 PICO 双手瞄准射线，捏合瞬间（上升沿）把射线投到键盘平面，命中按键则打字。
    // 键盘是 ScreenSpaceOverlay UI（无世界坐标），所以用相机前方一个虚拟平面做射线求交，
    // 再把交点 WorldToScreenPoint 成屏幕像素，复用与鼠标点击相同的矩形命中判定。
    void UpdateHandTyping()
    {
        if (!HandTypingEnabled || state != State.Playing) return;
        if (Application.platform != RuntimePlatform.Android) return;
        Camera cam = Camera.main;
        if (cam == null || keyRts[0] == null) return;

        for (int hi = 0; hi < 2; hi++)
        {
            HandType hand = hi == 0 ? HandType.HandLeft : HandType.HandRight;
            HandAimState aim = new HandAimState();
            bool ok = false;
            try { ok = PXR_HandTracking.GetAimState(hand, ref aim); }
            catch (System.Exception) { ok = false; }

            bool computed = ok && ((ulong)aim.aimStatus & (ulong)HandAimStatus.AimComputed) != 0;
            if (!computed)
            {
                handPinchPrev[hi] = false;
                if (!handWarned && hi == 1)
                {
                    handWarned = true;
                    Debug.LogWarning("[星空打字] 手部瞄准数据无效（可能未戴头显/未开启手势/机型不支持），手势打字暂不可用");
                }
                continue;
            }

            bool pinching = ((ulong)aim.aimStatus & (ulong)HandAimStatus.AimIndexPinching) != 0;
            bool fired = pinching && !handPinchPrev[hi];   // 只在捏合的那一帧触发一次
            handPinchPrev[hi] = pinching;
            if (!fired) continue;

            // 射线起点 + 方向（PICO aimRayPose 的朝向 forward 即射线方向）
            // XR Origin 在本场景位于原点且无旋转，追踪空间≈世界空间，可直接用 SDK 的转换方法
            Vector3 origin = aim.aimRayPose.Position.ToVector3();
            Vector3 dir = (aim.aimRayPose.Orientation.ToQuat() * Vector3.forward).normalized;

            // 射线与"相机前方 HandFocusPlaneDist 米、垂直视线"的平面求交
            Vector3 camPos = cam.transform.position;
            Vector3 camFwd = cam.transform.forward;
            float denom = Vector3.Dot(dir, camFwd);
            if (denom < 0.05f) continue;   // 射线几乎平行于屏幕，忽略
            float t = (HandFocusPlaneDist - Vector3.Dot(origin - camPos, camFwd)) / denom;
            if (t < 0f || t > HandRayMaxDistance) continue;
            Vector3 hitWorld = origin + dir * t;
            Vector3 sp = cam.WorldToScreenPoint(hitWorld);
            Vector2 screen = new Vector2(sp.x, sp.y);

            for (int ki = 0; ki < 26; ki++)
            {
                if (keyRts[ki] == null) continue;
                if (RectTransformUtility.RectangleContainsScreenPoint(keyRts[ki], screen, null))
                {
                    char ch = (char)('A' + ki);
                    Debug.Log("[星空打字] 手势打字 " + hand + " → " + ch + " screen=" + screen);
                    TypeLetter(ch);
                    break;
                }
            }
        }
    }
#endif

    void ResetKeys()
    {
        for (int i = 0; i < 26; i++)
        {
            keyLit[i] = false; keyFlash[i] = 0f; keyPop[i] = 0f;
            if (keyBg[i] == null) continue;
            keyBg[i].color = KeyIdleColor;
            keyGlow[i].color = new Color(0.45f, 1f, 0.85f, 0f);
            keyLabel[i].color = KeyLabelIdle;
            keyRts[i].localScale = Vector3.one;
        }
    }

    void UpdateKeys(float dt)
    {
        float now = Time.time;
        int needIdx = -1;
        if (state == State.Playing && progress >= 0 && progress < word.Length) needIdx = word[progress] - 'A';
        float k = 1f - Mathf.Exp(-16f * dt);

        for (int i = 0; i < 26; i++)
        {
            if (keyBg[i] == null) continue;
            if (keyFlash[i] > 0f) keyFlash[i] = Mathf.Max(0f, keyFlash[i] - dt);
            if (keyPop[i] > 0f) keyPop[i] = Mathf.Max(0f, keyPop[i] - dt * 4.2f);

            Color target; float glow; Color labelTarget;
            if (keyFlash[i] > 0f)
            {
                target = KeyFlashColor;
                glow = keyFlash[i] / 0.35f;
                labelTarget = Color.white;
            }
            else if (keyLit[i])
            {
                target = KeyLitColor;
                glow = 0.85f;
                labelTarget = KeyLabelLit;
            }
            else if (i == needIdx)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(now * 5.5f);
                target = Color.Lerp(KeyIdleColor, new Color(0.80f, 0.92f, 1f, 0.74f), pulse * 0.7f);
                glow = 0.20f * pulse;
                labelTarget = KeyLabelIdle;
            }
            else
            {
                target = KeyIdleColor;
                glow = 0f;
                labelTarget = KeyLabelIdle;
            }

            keyBg[i].color = Color.Lerp(keyBg[i].color, target, k);
            Color gc = keyGlow[i].color;
            gc.a = Mathf.Lerp(gc.a, glow, k);
            keyGlow[i].color = gc;
            keyLabel[i].color = Color.Lerp(keyLabel[i].color, labelTarget, k);

            float s = 1f + 0.16f * keyPop[i];
            keyRts[i].localScale = new Vector3(s, s, 1f);
        }
    }

    void LoadTextures()
    {
        for (int i = 0; i < LevelCount; i++)
        {
            planetTextures[i] = SkyArt.MakePlanetTexture(i, 256);
            planetSlots[i].image.sprite = Sprite.Create(planetTextures[i],
                new Rect(0f, 0f, 256f, 256f), new Vector2(0.5f, 0.5f), 100f);
        }
        Texture2D coreTex = SkyArt.MakeBlackHoleCore(256);
        Texture2D diskTex = SkyArt.MakeBlackHoleDisk(512);
        bhCoreRt.GetComponent<Image>().sprite = Sprite.Create(coreTex, new Rect(0f, 0f, 256f, 256f), new Vector2(0.5f, 0.5f), 100f);
        bhDiskRt.GetComponent<Image>().sprite = Sprite.Create(diskTex, new Rect(0f, 0f, 512f, 512f), new Vector2(0.5f, 0.5f), 100f);
    }

    Texture2D GetSkyTexture(int lv)
    {
        if (skyTextures[lv] == null) skyTextures[lv] = SkyArt.MakeSkyScene(lv, 1024, 512);
        return skyTextures[lv];
    }

    // ======================= 关卡流程 =======================

    // 关卡玩法模式：第 2 关字母下落 + 导弹；第 3 关过山车 + 纵深飞行；第 4 关 3D 走廊迷宫 + 墙壁文字；其余关卡为经典波浪 + 3D 旋转
    static int ModeForLevel(int lv)
    {
        if (lv == 1) return ModeFalling;
        if (lv == 2) return ModeDepth;
        if (lv == 3) return ModeMaze;
        return ModeWave;
    }

    // 第 5 关起每关要依次打多个英文单词（含谜底行星名），词数随关卡递增：2→6
    // 每个词都与该关星球的谜语线索呼应，打字内容仍是英文
    static readonly string[][] LevelWordPools = {
        new[] { "JUPITER", "STORM", "GALILEO", "MOONS", "REDSPOT", "CLOUD" },   // 第 5 关 木星
        new[] { "SATURN", "RINGS", "ICE", "ROCK", "TITAN", "FLOAT" },            // 第 6 关 土星
        new[] { "URANUS", "SIDEWAYS", "HERSCHEL", "TILT", "COLD", "GIANT" },     // 第 7 关 天王星
        new[] { "NEPTUNE", "WINDS", "BLUE", "TRITON", "MATH", "REMOTE" },        // 第 8 关 海王星
        new[] { "PLUTO", "DWARF", "CHARON", "HEART", "ICY", "FROZEN" },          // 第 9 关 冥王星
    };
    static int WordCountForLevel(int lv)
    {
        if (lv < 4) return 1;                 // 前 4 关：单行星名，保持原样
        return Mathf.Min(6, 2 + (lv - 4));    // 第 5 关 2 个 → 第 9 关 6 个
    }
    static string[] WordsForLevel(int lv)
    {
        int n = WordCountForLevel(lv);
        string[] arr = new string[n];
        if (lv < 4) { arr[0] = SkyArt.PlanetNames[lv]; return arr; }
        string[] pool = LevelWordPools[lv - 4];
        for (int i = 0; i < n; i++) arr[i] = pool[i];
        return arr;
    }

    // 每关倒计时时长（秒）：前 4 关越靠后越紧；第 5 关起按要打的单词数给足时间
    static float LevelTimeLimit(int lv)
    {
        if (lv < 4) return Mathf.Max(26f, 46f - lv * 2.4f);
        return 15f + WordCountForLevel(lv) * 11f;   // 2 词=37s → 6 词=81s
    }

    // 关卡越靠后：字母移动速度越快（第 1 关 1.00x → 第 9 关约 1.96x）
    static float LevelSpeedK(int lv)
    {
        return 1f + lv * 0.12f;
    }

    // 关卡越靠后：窗口内可见的星空范围越小（视野放大：第 1 关 1.00x → 第 9 关约 1.76x，可见范围约 57%）
    static float SkyZoomForLevel(int lv)
    {
        return 1f + lv * 0.095f;
    }

    // 关卡越靠后：字母整体缩小（并抵消驾驶室推进带来的放大，屏幕上的净尺寸 1.00 → 约 0.66）
    static float LetterScaleForLevel(int lv)
    {
        float net = Mathf.Max(0.62f, 1f - lv * 0.042f);
        return net / (1f + lv * ClearPushStep);
    }

    void StartLevel(int lv)
    {
        level = lv;
        levelWords = WordsForLevel(lv);
        wordIndex = 0;
        word = levelWords[0];
        progress = 0;
        wrongFlash = 0f;
        letterShake = 0f;
        state = State.Playing;
        ResetKeys();
        ClearUfos();
        ClearMissiles();
        // 第 5 关起一进场就快速生成飞碟（第5关起明显增多的第一波）
        ufoTimer = lv >= 4 ? 0.35f + (float)rng.NextDouble() * 0.35f
                 : (lv >= 1 ? 0.9f + (float)rng.NextDouble() * 0.9f : float.MaxValue);

        skyImage.texture = GetSkyTexture(lv);
        skyZoomCur = SkyZoomForLevel(lv);

        lettersRoot.gameObject.SetActive(true);
        lettersRoot.localEulerAngles = new Vector3(0f, 0f, currentAngle);
        lettersRoot.anchoredPosition = Vector2.zero;
        // 关卡越靠后字母越小（同时抵消驾驶室推进的放大，保证屏幕上字母逐关变小）
        float ls = LetterScaleForLevel(lv);
        lettersRoot.localScale = new Vector3(ls, ls, 1f);
        lettersGroup.alpha = 1f;
        int mode = ModeForLevel(lv);
        // 第 4 关：先构建 3D 走廊迷宫（BuildMaze 内会 ClearMaze 重置迷宫状态），
        // 再 BuildLetters 初始化贴在墙壁上的字母数组，顺序不能颠倒。
        if (mode == ModeMaze)
            BuildMaze();
        BuildLetters(word);

        levelStartTime = Time.time;
        timeLeft = LevelTimeLimit(lv);
        if (timerText != null) timerText.color = new Color(0.95f, 0.98f, 1f, 1f);
        UpdateTimerText();
        bannerText.color = new Color(1f, 0.94f, 0.74f, 1f);
        revealText.color = new Color(0.68f, 0.95f, 1f, 1f);
        levelText.text = "LEVEL " + (lv + 1) + " / " + LevelCount;

        if (mode == ModeFalling)
            hintText.text = "FALLING LETTERS!   |   TYPE A LETTER TO FIRE A MISSILE AND SHOOT IT DOWN   |   BEAT THE CLOCK";
        else if (mode == ModeDepth)
            hintText.text = "ROLLERCOASTER RIDE!   |   LETTERS FLY INTO DEEP SPACE   |   BEAT THE CLOCK";
        else if (mode == ModeMaze)
            hintText.text = "DARK CAVE — 9 WINDING TURNS!   |   TYPE THE LETTERS ON THE WALLS   |   AT THE END, DIVE INTO THE BLACK HOLE — LETTERS SPRAY OUT";
        else if (mode == ModeOrbit)
            hintText.text = "RIDDLE: I AM THE RED PLANET!   |   MY LETTERS ARE SCRAMBLED ON THE ORBIT — FIND THEM AND TYPE MY NAME";
        else if (lv >= 1)
            hintText.text = "MOVE MOUSE TO LOOK AROUND   |   TYPE THE LETTERS   |   UFOs BLOCK THE LETTERS — WAIT OR TYPE THROUGH";
        else
            hintText.text = "MOVE MOUSE TO LOOK AROUND   |   TYPE THE LETTERS TO CLEAR THE LEVEL   |   BEAT THE CLOCK";

        UpdateWordHint();

        // 情景句：描述当前关卡对应星球的句子，文字忽隐忽现（正弦呼吸）
        // 第三关（地球）与第七关（天王星）各显示一句，其余关卡不显示
        string sceneSentence = SentenceForLevel(lv);
        if (!string.IsNullOrEmpty(sceneSentence))
        {
            sentenceText.text = sceneSentence;
            sentenceGroup.alpha = 1f;
            sentenceGroup.gameObject.SetActive(true);
        }
        else
        {
            sentenceGroup.alpha = 0f;
            sentenceGroup.gameObject.SetActive(false);
        }
    }

    // 多词关卡：在提示文字末尾显示"第 x / n 个单词"；单行星名关卡不显示
    void UpdateWordHint()
    {
        if (hintText == null || levelWords == null) return;
        if (levelWords.Length <= 1)
        {
            hintText.text = hintText.text.Split(new[] { "   |   WORDS " }, System.StringSplitOptions.None)[0];
            return;
        }
        string baseHint = hintText.text.Split(new[] { "   |   WORDS " }, System.StringSplitOptions.None)[0];
        hintText.text = baseHint + "   |   WORDS " + (wordIndex + 1) + "/" + levelWords.Length + " — " + word;
    }

    // 情景句（谜语式：不直接说出星球，需要动脑猜出谜底再打出行星名；文字忽隐忽现）
    // 中文显示（Resources/Fonts/NotoSansSC.otf）。第 3 关起每关一句，第 5 关起谜语更长、信息更多
    static string SentenceForLevel(int lv)
    {
        if (lv == 2) return "我不是以任何神明命名的行星——猜猜我是谁？";
        // 第 5 关（木星）：以最高神之名命名，太阳系最大，有大红斑风暴与众多卫星
        if (lv == 4) return "我以众神之王的名字命名，是太阳系里最大的行星。体内有一场刮了数百年的大红斑风暴，伽利略还发现四颗卫星围着我转。猜猜我的名字。";
        // 第 6 关（土星）：以农神命名，标志性的冰环，密度比水还低
        if (lv == 5) return "我以古老的农神之名命名，戴着一圈由冰和岩石组成的巨大光环。我轻得能浮在水面上。猜猜我的名字。";
        // 第 7 关（天王星）：土星之父，躺着自转
        if (lv == 6) return "在古老的神话里，我是土星的父亲。我躺着自转，像一根滚动的擀面杖——猜猜我是谁？";
        // 第 8 关（海王星）：海神之名，最远、最蓝、风暴最快，先算出来才被看见
        if (lv == 7) return "我以海神的名字命名，是最远的行星，一身深蓝，风速在太阳系里最快。人们先用数学算出我，才用望远镜看见我。猜猜我的名字。";
        // 第 9 关（冥王星）：冥王之名，曾被算作第九大行星后被降为矮行星，心形冰原
        if (lv == 8) return "我以冥界之神的名字命名，曾被称为第九大行星，后来被降级为矮行星。我遥远的冰封表面有一片心形平原。猜猜我的名字。";
        return "";
    }

    void BuildLetters(string w)
    {
        for (int i = lettersRoot.childCount - 1; i >= 0; i--)
            Destroy(lettersRoot.GetChild(i).gameObject);
        letterTexts.Clear();
        letterRts.Clear();
        mazeGlows.Clear();

        int n = w.Length;
        letterPops = new float[n];
        letterBasePos = new Vector2[n];
        letterBlocked = new bool[n];
        letterKilled = new bool[n];
        fallX = new float[n]; fallY = new float[n]; fallSpeed = new float[n];
        depthZ = new float[n]; depthX = new float[n]; depthY = new float[n];
        int mode = ModeForLevel(level);
        float mid = (n - 1) * 0.5f;

        // 重置第 4 关轨道解谜状态；解谜关先搭建轨道环/火星核心/干扰字母（在真字母之下绘制）
        orbitAngle = new float[0]; orbitAngVel = new float[0]; orbitCapture = new float[0];
        decoyAngle = new float[0]; decoySpeed = new float[0];
        decoyTexts.Clear(); decoyRts.Clear();
        orbitRingRt = null; orbitDecoyRingRt = null; orbitCoreRt = null; orbitCoreImg = null;
        // 第 4 关走廊迷宫：初始化每个字母的墙面位置、走廊相位与消散进度
        mazeWallSide = new float[n]; mazePhase = new float[n]; mazeVanish = new float[n];
        if (mode == ModeMaze)
        {
            for (int i = 0; i < n; i++)
            {
                // 左右墙交替，并沿走廊错开相位，形成远近层次
                mazeWallSide[i] = (i % 2 == 0) ? -1f : 1f;
                mazePhase[i] = Mathf.Repeat(i * 0.19f + 0.08f, 1f);
                mazeVanish[i] = 0f;
            }
        }
        if (mode == ModeOrbit)
        {
            BuildOrbitScene(n);
            orbitAngle = new float[n]; orbitAngVel = new float[n]; orbitCapture = new float[n];
            // 打乱字母在轨道上的位置，形成字谜（并确保不恰好是原单词顺序）
            int[] slots = new int[n];
            for (int i = 0; i < n; i++) slots[i] = i;
            for (int i = n - 1; i > 0; i--)
            {
                int j = rng.Next(0, i + 1);
                int tmp = slots[i]; slots[i] = slots[j]; slots[j] = tmp;
            }
            bool identity = true;
            for (int i = 0; i < n; i++) if (slots[i] != i) { identity = false; break; }
            if (identity && n > 1)
            {
                int t0 = slots[0];
                for (int i = 0; i < n - 1; i++) slots[i] = slots[i + 1];
                slots[n - 1] = t0;
            }
            for (int i = 0; i < n; i++)
            {
                orbitAngle[i] = 360f * slots[i] / n + 18f;
                orbitAngVel[i] = OrbitSpeed * LevelSpeedK(level) * (0.92f + 0.05f * i);
            }
        }

        for (int i = 0; i < n; i++)
        {
            Vector2 pos;
            int fs;
            if (mode == ModeFalling)
            {
                // 第 2 关：横向排开成列，从窗口顶部上方依次往下落
                fallX[i] = 40f + (i - mid) * 228f;
                float travel = FallTopY - FallBottomY;
                fallY[i] = FallTopY - travel * (0.12f + 0.76f * i / Mathf.Max(1, n - 1));
                fallSpeed[i] = (110f + (i % 4) * 13f) * LevelSpeedK(level);
                float sizeK = 0.80f + 0.26f * (0.5f + 0.5f * Mathf.Sin(i * 1.9f + 0.4f));
                fs = Mathf.RoundToInt(LetterFontSize * sizeK);
                pos = new Vector2(fallX[i], fallY[i]);
            }
            else if (mode == ModeDepth)
            {
                // 第 3 关：按透视分布在不同深度（i=0 在最前方最大），持续向深处飞去
                depthX[i] = (i - mid) * 118f;
                depthY[i] = (i - mid) * -16f + Mathf.Sin(i * 1.7f + 0.5f) * 30f;
                float span = DepthFar - DepthNear;
                depthZ[i] = DepthNear + Mathf.Repeat(i * span / n, span);
                float sizeK = 0.88f + 0.16f * (0.5f + 0.5f * Mathf.Sin(i * 1.5f + 0.3f));
                fs = Mathf.RoundToInt(LetterFontSize * sizeK);
                pos = new Vector2(DepthCenterX + depthX[i] * DepthFocal / depthZ[i],
                                  DepthCenterY + depthY[i] * DepthFocal / depthZ[i]);
            }
            else if (mode == ModeOrbit)
            {
                // 第 4 关：沿外圈椭圆轨道绕火星旋转（初始角度已打乱）
                float front;
                pos = OrbitPos(orbitAngle[i] * Mathf.Deg2Rad, OrbitRx, OrbitRy, out front);
                float sizeK = 0.92f + 0.14f * (0.5f + 0.5f * Mathf.Sin(i * 1.6f + 0.5f));
                fs = Mathf.RoundToInt(LetterFontSize * sizeK);
            }
            else if (mode == ModeMaze)
            {
                // 第 4 关：字母贴在弯曲通道左右墙壁上（初始位置，运行时由 UpdateLettersMaze 逐帧覆盖）
                float rel0 = mazePhase[i] - mazeTravel;
                if (rel0 < -0.03f) rel0 += 1f;
                float depth0 = MazeDepthScale(rel0);
                float nearK = Mathf.Clamp01(depth0 / MazeRingNear);
                float cx = MazeCenterX(rel0) * depth0 * 0.52f;
                pos = new Vector2(cx + mazeWallSide[i] * MazeWallX * (0.30f + 0.70f * nearK),
                                  Mathf.Lerp(96f, -104f, nearK) + mazeWallSide[i] * 10f);
                float sizeK = Mathf.Lerp(0.55f, 1.16f, nearK);
                fs = Mathf.RoundToInt(LetterFontSize * sizeK);
                letterBasePos[i] = pos;
            }
            else
            {
                // 经典波浪排布：左右蛇形摆动 + 上下起伏，字号大小交错（约 0.64x ~ 1.06x）
                float waveX = Mathf.Sin(i * 0.95f + 0.6f) * 26f;
                float waveY = Mathf.Cos(i * 0.80f + 0.3f) * 10f;
                float y = mid * LetterSpacing - i * LetterSpacing + waveY;
                float sizeK = 0.64f + 0.42f * (0.5f + 0.5f * Mathf.Sin(i * 1.35f + 0.9f));
                fs = Mathf.RoundToInt(LetterFontSize * sizeK);
                pos = new Vector2(waveX, y);
            }
            letterBasePos[i] = pos;

            Text t = MakeText(lettersRoot, "Letter_" + i, w[i].ToString(), fs, Color.white, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, new Vector2(170f, 130f), true);
            Shadow sh = t.GetComponent<Shadow>();
            if (sh != null) Destroy(sh);
            // 玻璃流体材质（字体图集 alpha 作为玻璃体，边缘描边 + 流动液体折射色）
            if (glassMat != null) t.material = glassMat;
            letterTexts.Add(t);
            letterRts.Add(t.rectTransform);
            // 第 4 关：每个墙壁文字挂一个发光光晕，打对时闪光后消散
            Image glowImg = null;
            if (mode == ModeMaze && glowSprite != null)
            {
                GameObject glowGo = new GameObject("WallGlow", typeof(RectTransform), typeof(Image));
                RectTransform glowRt = glowGo.GetComponent<RectTransform>();
                glowRt.SetParent(t.rectTransform, false);
                glowRt.anchorMin = Vector2.zero; glowRt.anchorMax = Vector2.one;
                glowRt.offsetMin = Vector2.zero; glowRt.offsetMax = Vector2.zero;
                glowImg = glowGo.GetComponent<Image>();
                glowImg.sprite = glowSprite;
                glowImg.color = new Color(0.5f, 1f, 0.85f, 0f);
                glowImg.raycastTarget = false;
            }
            mazeGlows.Add(glowImg);
        }
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (!updLogged) { updLogged = true; Debug.Log("[星空打字] Update tick — level=" + level + " state=" + state); }
        UpdateSkyPan(dt);
        UpdateViewSway(dt);
        UpdateTimer(dt);
        UpdateSentence(dt);
        if (ModeForLevel(level) == ModeMaze)
        {
            // 仅在游戏中更新走廊与墙壁文字；通关转场 ClearMaze 清空数组后不再访问
            if (state == State.Playing) { UpdateMaze(dt); UpdateLettersMaze(dt); }
        }
        else UpdateLetters(dt);
        UpdateMissiles(dt);
        UpdateKeys(dt);
        UpdateUfos(dt);
        UpdateEffects(dt);
        UpdateKeyboardPlacement();
#if ENABLE_PICO_XR_SDK
        UpdateHandTyping();
#endif
        HandleMrToggleKey();
        FlushPendingSpeech();
        HandleInput();
    }

    // M 键：切换 MR（透视）模式 / 普通虚拟星空模式。编辑器里也能切 UI 层，方便查看布局。
    void HandleMrToggleKey()
    {
        if (!Input.GetKeyDown(KeyCode.M)) return;
#if UNITY_ANDROID && !UNITY_EDITOR && ENABLE_PICO_XR_SDK
        mrMode = !mrMode;
        ApplyMrMode(mrMode);
#endif
    }

    void ApplyMrMode(bool on)
    {
        mrMode = on;
        // 透视开关：真机上打开摄像头画面作为背景
#if UNITY_ANDROID && !UNITY_EDITOR && ENABLE_PICO_XR_SDK
        PXR_Manager.EnableVideoSeeThrough = on;
#endif
        // 黑底 & 动态星空：MR 下隐藏，透出真实环境
        if (blackBackdrop != null) blackBackdrop.enabled = !on;
        if (skyImage != null) skyImage.enabled = !on;
        // 相框：MR 下换成半透明版，保留驾驶舱轮廓/推杆但能看到现实
        if (frameImg != null) frameImg.texture = on ? frameTexMr : frameTex;
        Debug.Log("[星空打字] " + (on ? "已切换 MR 透视模式：真实环境 + 半透明驾驶舱" : "已切回普通模式：虚拟星空"));
    }

    // ======================= 第 3 关：过山车晃动 =======================

    void UpdateViewSway(float dt)
    {
        float target = ((state == State.Playing && ModeForLevel(level) == ModeDepth) || diveWeight > 0f) ? 1f : 0f;
        float k = 1f - Mathf.Exp(-(target > swayWeight ? 2.6f : 4.5f) * dt);
        swayWeight = Mathf.Lerp(swayWeight, target, k);
        if (swayWeight < 0.0006f) swayWeight = 0f;
        if (viewRoot == null) return;
        if (swayWeight <= 0f)
        {
            viewRoot.localEulerAngles = Vector3.zero;
            viewRoot.anchoredPosition = Vector2.zero;
            viewRoot.localScale = Vector3.one;
            return;
        }
        // 过山车轨迹：左右摇摆 + 上下俯冲 + 轻微缩放（速度感），相框保持固定
        float t = Time.time;
        float amp = diveWeight > 0f ? 1.75f : 1f;    // 坠入黑洞时晃动更猛
        float roll = (Mathf.Sin(t * 1.55f) * 6.0f + Mathf.Sin(t * 2.9f + 0.7f) * 2.2f) * amp;
        float bobY = (Mathf.Sin(t * 2.25f) * 28f + Mathf.Sin(t * 3.6f + 0.4f) * 8f) * amp;
        float swayX = Mathf.Sin(t * 1.15f + 1.2f) * 24f * amp;
        float zoom = 1.04f + 0.02f * Mathf.Sin(t * 2.4f + 0.9f);
        float w = swayWeight;
        viewRoot.localEulerAngles = new Vector3(0f, 0f, roll * w);
        viewRoot.anchoredPosition = new Vector2(swayX * w, bobY * w);
        float sc = 1f + (zoom - 1f) * w;
        viewRoot.localScale = new Vector3(sc, sc, 1f);
    }

    // ======================= 倒计时 / 游戏结束 =======================

    void UpdateTimer(float dt)
    {
        if (state != State.Playing) return;
        timeLeft -= dt;
        if (timeLeft <= 0f)
        {
            timeLeft = 0f;
            UpdateTimerText();
            StartCoroutine(GameOverRoutine());
            return;
        }
        UpdateTimerText();
    }

    // 第三关情景句忽隐忽现：正弦呼吸（淡入→常显→淡出循环）
    void UpdateSentence(float dt)
    {
        if (sentenceGroup == null) return;
        if (state != State.Playing || !sentenceGroup.gameObject.activeSelf) return;
        float ph = 0.5f + 0.5f * Mathf.Sin(Time.time * 1.6f);
        sentenceGroup.alpha = Mathf.Lerp(0.12f, 1f, ph * ph);
    }

    void UpdateTimerText()
    {
        if (timerText == null) return;
        if (state == State.GameOver)
        {
            timerText.text = "TIME  0.0";
            timerText.color = new Color(1f, 0.36f, 0.32f, 1f);
            return;
        }
        if (state != State.Playing) return;
        timerText.text = "TIME  " + Mathf.Max(0f, timeLeft).ToString("0.0");
        if (timeLeft <= 10f)
        {
            float p = 0.5f + 0.5f * Mathf.Sin(Time.time * 9f);
            timerText.color = Color.Lerp(new Color(1f, 0.36f, 0.32f, 1f), new Color(1f, 0.86f, 0.42f, 1f), p);
        }
        else
        {
            timerText.color = new Color(0.95f, 0.98f, 1f, 1f);
        }
    }

    // 供自动测试调用：把剩余时间调到接近 0，触发自然超时流程
    void DebugTimeUp()
    {
        if (state == State.Playing) timeLeft = 0.05f;
    }

    IEnumerator GameOverRoutine()
    {
        if (state != State.Playing) yield break;
        state = State.GameOver;
        ClearUfos();
        ClearMaze();          // 失败时清掉走廊/黑洞（无论是否正在坠入）
        UpdateTimerText();
        PlayOneShot(ChimeSynth.FailClip, 0.75f);
        // 失败语音提示：“按 R 键，返回重新比赛”（Resources/voice_restart.mp3）
        if (voiceRestartClip == null && !voiceLoadTried)
        {
            voiceLoadTried = true;
            voiceRestartClip = Resources.Load<AudioClip>("voice_restart");
        }
        StartCoroutine(PlayVoiceAfter(0.75f, voiceRestartClip, 1f));
        StartCoroutine(FadeCanvas(lettersGroup, lettersGroup.alpha, 0.20f, 0.5f));

        bannerText.text = "TIME'S UP!";
        bannerText.color = new Color(1f, 0.42f, 0.36f, 1f);
        revealText.text = "GAME OVER  —  PRESS  R  TO RETRY";
        revealText.color = new Color(1f, 0.80f, 0.72f, 1f);
        bannerGroup.alpha = 0f;
        revealGroup.alpha = 0f;
        StartCoroutine(FadeCanvas(bannerGroup, 0f, 1f, 0.42f));
        StartCoroutine(FadeCanvas(revealGroup, 0f, 1f, 0.55f));
        Debug.Log("[星空打字] 时间到，游戏结束（第 " + (level + 1) + " 关，已输入 " + progress + "/" + word.Length + "）");
    }

    // 过关语音：安卓系统 TTS 播报中文（PICO/真机自带中文语音引擎）
    // 单例 TTS + 初始化回调 + 待播队列，避免"未就绪就 speak"导致丢音
    static AndroidJavaObject tts;
    static volatile bool ttsReady;
    static bool ttsTried;
    static readonly Queue<string> ttsPending = new Queue<string>();

    class TtsInitListener : AndroidJavaProxy
    {
        public TtsInitListener() : base("android.speech.tts.TextToSpeech$OnInitListener") { }
        public void onInit(int status)
        {
            if (status == 0)   // TextToSpeech.SUCCESS
            {
                try
                {
                    AndroidJavaObject locale = new AndroidJavaObject("java.util.Locale", "zh", "CN");
                    tts.Call<int>("setLanguage", locale);
                    tts.Call("setSpeechRate", 0.92f);
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning("[星空打字] TTS 设置中文失败：" + e.Message);
                }
                ttsReady = true;
            }
            else
                Debug.LogWarning("[星空打字] TTS 初始化失败，status=" + status);
        }
    }

    static void InitTts()
    {
        if (ttsTried) return;
        ttsTried = true;
        try
        {
            AndroidJavaClass unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            AndroidJavaObject activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
            tts = new AndroidJavaObject("android.speech.tts.TextToSpeech", activity, new TtsInitListener());
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[星空打字] TTS 创建失败：" + e.Message);
        }
    }

    static void DoSpeak(string text)
    {
        try
        {
            AndroidJavaObject map = new AndroidJavaObject("java.util.HashMap");
            tts.Call("speak", text, 0, map, "cockpit_clear");   // 0 = QUEUE_ADD，连续台词排队播
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[星空打字] TTS 播报失败：" + e.Message);
        }
    }

    void SpeakChinese(string text)
    {
        if (Application.platform != RuntimePlatform.Android || string.IsNullOrEmpty(text)) return;
        InitTts();
        if (tts == null) return;
        if (ttsReady) DoSpeak(text);
        else ttsPending.Enqueue(text);   // 等初始化完成后再播
    }

    // 在主循环里把待播队列倒出去（保证 speak 调用都在 Unity 主线程）
    void FlushPendingSpeech()
    {
        if (!ttsReady || tts == null) return;
        int guard = 0;
        while (ttsPending.Count > 0 && guard++ < 8)
            DoSpeak(ttsPending.Dequeue());
    }

    // 各关过关语音台词（含最终通关）
    static readonly string[] ClearVoiceLines = {
        "神仙，妖怪！",                       // 第 1 关
        "打雷啦，下雨啦，收衣服啦！",           // 第 2 关
        "大师兄，师傅不见了！",                 // 第 3 关
        "啦啦啦啦，我是黑猫警长！",             // 第 4 关
        "大师兄，二师兄不见了！",               // 第 5 关
        "妖怪，你往哪里跑！",                  // 第 6 关
        "大师兄，三师兄不见！",                 // 第 7 关
        "还有下一关，就可以挽救师傅了！",       // 第 8 关
        "恭喜你，全部通关！"                   // 第 9 关（最后）
    };

    // 预录中文过关语音：不依赖设备 TTS 引擎（PICO 常缺中文语音包导致无声）
    static readonly AudioClip[] clearVoiceClips = new AudioClip[9];
    static bool clearVoiceClipsLoaded;

    static void LoadClearVoiceClips()
    {
        if (clearVoiceClipsLoaded) return;
        clearVoiceClipsLoaded = true;
        for (int i = 0; i < clearVoiceClips.Length; i++)
            clearVoiceClips[i] = Resources.Load<AudioClip>("voice_clear_" + (i + 1));
    }

    void SpeakClearVoice(int lv)
    {
        if (lv < 0 || lv >= ClearVoiceLines.Length) return;
        LoadClearVoiceClips();
        if (clearVoiceClips[lv] != null)
        {
            PlayOneShot(clearVoiceClips[lv], 1.0f);
            Debug.Log("[星空打字] 播放过关语音：第 " + (lv + 1) + " 关 " + ClearVoiceLines[lv]);
            return;
        }
        // 兜底：预录音频缺失时退回系统 TTS
        SpeakChinese(ClearVoiceLines[lv]);
    }

    IEnumerator PlayVoiceAfter(float delay, AudioClip clip, float vol)
    {
        if (clip == null)
        {
            Debug.LogWarning("[星空打字] 未找到失败语音提示 Resources/voice_restart");
            yield break;
        }
        float t = 0f;
        while (t < delay)
        {
            t += Time.unscaledDeltaTime;
            yield return null;
        }
        if (state != State.GameOver) yield break;
        PlayOneShot(clip, vol);
        Debug.Log("[星空打字] 播放失败语音提示：" + clip.name + "（" + clip.length.ToString("0.00") + "s）");
    }

    // ======================= 第 2 关：导弹与爆炸 =======================

    void LaunchMissile(int idx)
    {
        if (fxLayer == null || missileSprite == null) return;
        if (idx < 0 || idx >= letterRts.Count || letterRts[idx] == null) return;
        float sw = stageRt.rect.width, sh = stageRt.rect.height;
        Missile m = new Missile();
        m.pos = new Vector2((0.52f - 0.5f) * sw + (float)(rng.NextDouble() * 2.0 - 1.0) * 26f, (0.365f - 0.5f) * sh);
        m.targetIndex = idx;
        m.speed = 1500f;
        m.trail = 0f;

        GameObject go = new GameObject("Missile", typeof(RectTransform), typeof(Image));
        m.rt = go.GetComponent<RectTransform>();
        m.rt.SetParent(fxLayer, false);
        m.rt.anchorMin = m.rt.anchorMax = new Vector2(0.5f, 0.5f);
        m.rt.pivot = new Vector2(0.5f, 0.5f);
        m.rt.sizeDelta = new Vector2(40f, 60f);
        m.rt.anchoredPosition = m.pos;
        m.img = go.GetComponent<Image>();
        m.img.sprite = missileSprite;
        m.img.preserveAspect = true;
        m.img.raycastTarget = false;
        missiles.Add(m);

        PlayOneShot(ChimeSynth.LaunchClip, 0.55f);
    }

    void SpawnExplosion(Vector2 pos)
    {
        if (fxLayer == null || explosionSprite == null) return;
        Explosion e = new Explosion();
        e.sizePx = 190f;
        e.dur = 0.46f;
        GameObject go = new GameObject("Explosion", typeof(RectTransform), typeof(Image));
        e.rt = go.GetComponent<RectTransform>();
        e.rt.SetParent(fxLayer, false);
        e.rt.anchorMin = e.rt.anchorMax = new Vector2(0.5f, 0.5f);
        e.rt.pivot = new Vector2(0.5f, 0.5f);
        e.rt.sizeDelta = new Vector2(e.sizePx, e.sizePx);
        e.rt.anchoredPosition = pos;
        e.rt.localScale = Vector3.one * 0.35f;
        e.img = go.GetComponent<Image>();
        e.img.sprite = explosionSprite;
        e.img.preserveAspect = true;
        e.img.raycastTarget = false;
        explosions.Add(e);
    }

    void ClearMissiles()
    {
        for (int i = 0; i < missiles.Count; i++)
            if (missiles[i].rt != null) Destroy(missiles[i].rt.gameObject);
        missiles.Clear();
        for (int i = 0; i < explosions.Count; i++)
            if (explosions[i].rt != null) Destroy(explosions[i].rt.gameObject);
        explosions.Clear();
        if (fxLayer != null)
        {
            for (int i = fxLayer.childCount - 1; i >= 0; i--)
                Destroy(fxLayer.GetChild(i).gameObject);
        }
    }

    void UpdateMissiles(float dt)
    {
        for (int k = missiles.Count - 1; k >= 0; k--)
        {
            Missile m = missiles[k];
            if (m.rt == null) { missiles.RemoveAt(k); continue; }
            int ti = m.targetIndex;
            bool hasTarget = ti >= 0 && ti < letterRts.Count && letterRts[ti] != null
                && !(ti < letterKilled.Length && letterKilled[ti]);
            Vector2 target = m.pos + new Vector2(0f, 220f);
            if (hasTarget)
            {
                Vector3 tp = stageRt.InverseTransformPoint(letterRts[ti].position);
                target = new Vector2(tp.x, tp.y);
            }
            Vector2 to = target - m.pos;
            float dist = to.magnitude;
            float step = m.speed * dt;
            if (hasTarget && dist <= step + 22f)
            {
                // 命中：爆炸并把字母打掉
                if (ti < letterKilled.Length) letterKilled[ti] = true;
                SpawnExplosion(target);
                PlayOneShot(ChimeSynth.BoomClip, 0.75f);
                Destroy(m.rt.gameObject);
                missiles.RemoveAt(k);
                continue;
            }
            Vector2 dir = dist > 0.001f ? to / dist : Vector2.up;
            m.pos += dir * step;
            m.rt.anchoredPosition = m.pos;
            float ang = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f; // 导弹贴图默认朝上
            m.rt.localEulerAngles = new Vector3(0f, 0f, ang);
            m.trail += dt;
            float sx = 1f + 0.06f * Mathf.Sin(m.trail * 38f);
            float sy = 1f + 0.08f * Mathf.Sin(m.trail * 31f + 1f);
            m.rt.localScale = new Vector3(sx, sy, 1f);
        }

        for (int k = explosions.Count - 1; k >= 0; k--)
        {
            Explosion e = explosions[k];
            if (e.rt == null) { explosions.RemoveAt(k); continue; }
            e.t += dt / e.dur;
            if (e.t >= 1f)
            {
                Destroy(e.rt.gameObject);
                explosions.RemoveAt(k);
                continue;
            }
            float sc = Mathf.Lerp(0.35f, 1.25f, EaseOutCubic(e.t));
            e.rt.localScale = new Vector3(sc, sc, 1f);
            e.rt.localEulerAngles = new Vector3(0f, 0f, e.t * 90f);
            e.img.color = new Color(1f, 1f, 1f, Mathf.Clamp01(1f - e.t));
        }
    }

    // 虚拟键盘始终水平显示，但位置/大小跟随倾斜后的八卦盘（世界层里的 0.505, 0.24 处）
    void UpdateKeyboardPlacement()
    {
        if (keyboardRoot == null || stageRt == null) return;
        float sw = stageRt.rect.width, sh = stageRt.rect.height;
        if (sw < 10f || sh < 10f) return;
        float rad = worldTilt * Mathf.Deg2Rad;
        float c = Mathf.Cos(rad), sn = Mathf.Sin(rad);
        // 舞台中心 → 八卦盘中心的局部偏移
        float ox = (KeyboardCenterX - 0.5f) * sw;
        float oy = (KeyboardCenterY - 0.5f) * sh;
        float s = worldTiltScale;
        Vector2 worldOffset = worldRoot != null ? worldRoot.anchoredPosition : Vector2.zero;
        float px = worldOffset.x + s * (ox * c - oy * sn);
        float py = worldOffset.y + s * (ox * sn + oy * c);
        float hw = keyboardPanelW * 0.5f * s;
        float hh = keyboardPanelH * 0.5f * s;
        // 顶部留出 HUD 文字条，底部/左右留少量边距
        float maxX = Mathf.Max(0f, sw * 0.5f - hw - 4f);
        float maxYBottom = Mathf.Max(0f, sh * 0.5f - hh - 4f);
        float maxYTop = Mathf.Max(0f, sh * 0.5f - hh - 92f);

        // 计算字母区域包围盒（舞台局部坐标，原点在舞台中心）
        // 第 2/3 关的字母都在窗口内运动，不会落到控制台键盘区域，因此不做避让（避免过山车晃动时键盘抖动）
        bool hasLetters = false;
        float lx0 = 0f, ly0 = 0f, lx1 = 0f, ly1 = 0f;
        if (ModeForLevel(level) == ModeWave && lettersRoot != null && lettersRoot.gameObject.activeInHierarchy && letterRts.Count > 0)
        {
            for (int i = 0; i < letterRts.Count; i++)
            {
                if (letterRts[i] == null) continue;
                Vector3 lp = stageRt.InverseTransformPoint(letterRts[i].position);
                float ex = 46f * worldTiltScale, ey = 46f * worldTiltScale;
                if (!hasLetters) { lx0 = lp.x - ex; lx1 = lp.x + ex; ly0 = lp.y - ey; ly1 = lp.y + ey; hasLetters = true; }
                else { lx0 = Mathf.Min(lx0, lp.x - ex); lx1 = Mathf.Max(lx1, lp.x + ex); ly0 = Mathf.Min(ly0, lp.y - ey); ly1 = Mathf.Max(ly1, lp.y + ey); }
            }
        }
        float lcx = (lx0 + lx1) * 0.5f, lcy = (ly0 + ly1) * 0.5f;
        float lhw = (lx1 - lx0) * 0.5f, lhy = (ly1 - ly0) * 0.5f;

        System.Func<float, float, bool> overlaps = (cx, cy) =>
            hasLetters && Mathf.Abs(cx - lcx) < hw + lhw && Mathf.Abs(cy - lcy) < hh + lhy;

        System.Func<float, float> clampX = v => Mathf.Clamp(v, -maxX, maxX);
        System.Func<float, float> clampY = v => Mathf.Clamp(v, -maxYBottom, maxYTop);

        py = clampY(py);
        px = clampX(px);
        if (overlaps(px, py))
        {
            // 先沿水平方向让开（朝远离字母中心的一侧），放不下再沿垂直方向让开
            float gap = 14f;
            float dirX = px >= lcx ? 1f : -1f;
            float candX = clampX(lcx + dirX * (hw + lhw + gap));
            if (!overlaps(candX, py))
            {
                px = candX;
            }
            else
            {
                float dirY = py >= lcy ? 1f : -1f;
                float candY = clampY(lcy + dirY * (hh + lhy + gap));
                if (!overlaps(px, candY))
                {
                    py = candY;
                }
                else if (!overlaps(candX, candY))
                {
                    px = candX; py = candY;
                }
                else
                {
                    px = candX; py = candY;
                }
            }
        }
        keyboardRoot.anchoredPosition = new Vector2(px, py);
        keyboardRoot.localScale = new Vector3(s, s, 1f);
        keyboardRoot.localEulerAngles = Vector3.zero;
        if (!kbLogged)
        {
            kbLogged = true;
            Debug.Log("[星空打字] 键盘定位 sw=" + sw + " sh=" + sh + " px=" + px + " py=" + py + " s=" + s +
                " 键盘中心屏幕(y-up)=" + (sw * 0.5f + px) + "," + (sh * 0.5f + py));
        }
    }
    bool kbLogged;
    bool updLogged;

    // 鼠标自由环顾：鼠标移动 1px ≈ 星空平移 1px，贴图双向无缝循环
    void UpdateSkyPan(float dt)
    {
        Vector3 mp = Input.mousePosition;
        if (!hasLastMouse) { lastMouse = mp; hasLastMouse = true; }
        float dx = mp.x - lastMouse.x;
        float dy = mp.y - lastMouse.y;
        lastMouse = mp;
        if (Mathf.Abs(dx) > 400f || Mathf.Abs(dy) > 400f) { dx = 0f; dy = 0f; } // 过滤失焦跳变

        float sf = canvas != null ? canvas.scaleFactor : 1f;
        if (sf < 0.001f) sf = 1f;
        float stageW = stageRt.rect.width * sf;
        float stageH = stageRt.rect.height * sf;
        if (stageW < 10f || stageH < 10f) return;

        // 关卡越靠后，窗口可见的星空范围越小（视野放大）
        float targetZoom = SkyZoomForLevel(level);
        skyZoomCur = Mathf.Lerp(skyZoomCur, targetZoom, 1f - Mathf.Exp(-4f * dt));
        float curW = UvW / skyZoomCur;
        float curH = UvH / skyZoomCur;
        panTarget.x += dx * curW / stageW;
        panTarget.y += dy * curH / stageH;
        float k = 1f - Mathf.Exp(-10f * dt);
        pan.x = Mathf.Lerp(pan.x, panTarget.x, k);
        pan.y = Mathf.Lerp(pan.y, panTarget.y, k);
        skyImage.uvRect = new Rect(pan.x, pan.y, curW, curH);
    }

    void UpdateLetters(float dt)
    {
        if (letterRts.Count == 0) return;
        if (state == State.GameOver) return;   // 游戏结束：字母定格（由 CanvasGroup 淡出变暗）
        float now = Time.time;
        float appear = now - levelStartTime;

        if (wrongFlash > 0f) wrongFlash = Mathf.Max(0f, wrongFlash - dt);
        if (letterShake > 0f)
        {
            letterShake = Mathf.Max(0f, letterShake - dt);
            lettersRoot.anchoredPosition = new Vector2(Mathf.Sin(letterShake * 55f) * 9f * letterShake, 0f);
        }
        else
        {
            lettersRoot.anchoredPosition = Vector2.zero;
        }

        int mode = ModeForLevel(level);
        if (mode == ModeFalling) { UpdateLettersFalling(dt, now, appear); return; }
        if (mode == ModeDepth) { UpdateLettersDepth(dt, now, appear); return; }
        if (mode == ModeOrbit) { UpdateLettersOrbit(dt, now, appear); return; }

        // 关卡越靠后，字母波浪起伏与 3D 翻转速度越快
        float sk = LevelSpeedK(level);
        float waveT = now * 2.1f * sk;
        // 3D 旋转：每关偏航摆幅与转速递增（关卡越靠后越"晃"）
        float yawAmp = Mathf.Min(74f, 32f + level * 5.5f);
        float yawSpd = (1.15f + level * 0.13f) + (sk - 1f) * 0.9f;
        for (int i = 0; i < letterRts.Count; i++)
        {
            float delay = i * 0.055f;
            float at = Mathf.Clamp01((appear - delay) / 0.24f);
            float scale = at <= 0f ? 0f : EaseOutBack(at);

            // 波浪：每个字母沿波形上下左右起伏，同时大小呼吸
            Vector2 basePos = i < letterBasePos.Length ? letterBasePos[i] : Vector2.zero;
            float wy = Mathf.Sin(waveT - i * 0.85f) * 10f;
            float wx = Mathf.Sin(waveT * 0.62f - i * 0.70f + 1.1f) * 7f;
            letterRts[i].anchoredPosition = basePos + new Vector2(wx, wy);
            scale *= 1f + 0.07f * Mathf.Sin(waveT * 0.9f + i * 1.05f);

            // 3D 旋转：绕 Y 轴左右翻转 + 绕 X 轴轻微俯仰，转过去时略缩小模拟透视
            float yaw = Mathf.Sin(now * yawSpd + i * 1.15f) * yawAmp;
            float pitch = Mathf.Sin(now * yawSpd * 0.78f + i * 0.7f + 0.5f) * 15f;
            float roll = Mathf.Sin(now * yawSpd * 0.6f + i * 0.45f) * 6f;
            letterRts[i].localRotation = Quaternion.Euler(pitch, yaw, roll);
            scale *= 0.84f + 0.16f * Mathf.Cos(yaw * Mathf.Deg2Rad);

            Color col;
            if (i < progress) col = new Color(0.42f, 1f, 0.80f, 1f);
            else if (i == progress) col = Color.white;
            else col = new Color(0.86f, 0.93f, 1f, 0.72f);

            if (state == State.Playing && i == progress)
            {
                scale *= 1f + 0.07f * Mathf.Sin(now * 6.5f);
                if (wrongFlash > 0f)
                {
                    float f = Mathf.Clamp01(wrongFlash / 0.35f * 1.4f);
                    col = Color.Lerp(col, new Color(1f, 0.28f, 0.28f, 1f), f);
                }
            }
            else if (i < progress)
            {
                scale *= 0.94f;
            }

            if (letterPops[i] > 0f)
            {
                letterPops[i] = Mathf.Max(0f, letterPops[i] - dt * 4.5f);
                scale *= 1f + 0.5f * letterPops[i];
            }

            // 被飞碟挡住：字母几乎隐身并抖动闪烁，飞碟飞过后恢复
            if (i < letterBlocked.Length && letterBlocked[i])
            {
                float flick = 0.10f + 0.06f * Mathf.Abs(Mathf.Sin(now * 26f + i));
                col.a *= flick;
            }

            col.a *= Mathf.Clamp01(at * 1.8f);
            letterRts[i].localScale = new Vector3(scale, scale, 1f);
            letterTexts[i].color = col;
        }
    }

    // 第 2 关：字母从窗口上方持续往下落，落到底部回到顶部并略微加速；被导弹命中后消失
    void UpdateLettersFalling(float dt, float now, float appear)
    {
        int n = letterRts.Count;
        float sk = LevelSpeedK(level);
        float rotT = now * sk;
        for (int i = 0; i < n; i++)
        {
            if (letterRts[i] == null) continue;
            if (i < letterKilled.Length && letterKilled[i])
            {
                letterTexts[i].color = new Color(0f, 0f, 0f, 0f);
                letterRts[i].localScale = Vector3.zero;
                continue;
            }

            // 下落（落到底部后从顶部重新出现，速度小幅递增）
            if (i < fallY.Length)
            {
                fallY[i] -= fallSpeed[i] * dt;
                if (fallY[i] < FallBottomY)
                {
                    fallY[i] = FallTopY + 24f;
                    fallSpeed[i] = Mathf.Min(FallMaxSpeed * sk, fallSpeed[i] * 1.05f);
                }
            }
            float x = (i < fallX.Length ? fallX[i] : 0f) + Mathf.Sin(rotT * 1.6f + i * 0.9f) * 10f;
            float y = i < fallY.Length ? fallY[i] : 0f;
            letterRts[i].anchoredPosition = new Vector2(x, y);

            float at = Mathf.Clamp01((appear - i * 0.05f) / 0.22f);
            float scale = at <= 0f ? 0f : EaseOutBack(at);
            float yaw = Mathf.Sin(rotT * 1.35f + i * 1.05f) * 26f;
            float pitch = Mathf.Sin(rotT * 1.08f + i * 0.6f) * 12f;
            float roll = Mathf.Sin(rotT * 0.75f + i * 0.5f) * 5f;
            letterRts[i].localRotation = Quaternion.Euler(pitch, yaw, roll);
            scale *= 0.86f + 0.14f * Mathf.Cos(yaw * Mathf.Deg2Rad);

            Color col;
            if (i < progress) col = new Color(0.42f, 1f, 0.80f, 1f);
            else if (i == progress) col = Color.white;
            else col = new Color(0.86f, 0.93f, 1f, 0.78f);

            if (state == State.Playing && i == progress)
            {
                scale *= 1f + 0.07f * Mathf.Sin(now * 6.5f);
                if (wrongFlash > 0f)
                {
                    float f = Mathf.Clamp01(wrongFlash / 0.35f * 1.4f);
                    col = Color.Lerp(col, new Color(1f, 0.28f, 0.28f, 1f), f);
                }
            }
            else if (i < progress)
            {
                scale *= 0.96f;
            }

            if (i < letterPops.Length && letterPops[i] > 0f)
            {
                letterPops[i] = Mathf.Max(0f, letterPops[i] - dt * 4.5f);
                scale *= 1f + 0.35f * letterPops[i];
            }

            // 被飞碟挡住：字母几乎隐身并抖动闪烁
            if (i < letterBlocked.Length && letterBlocked[i])
            {
                float flick = 0.10f + 0.06f * Mathf.Abs(Mathf.Sin(now * 26f + i));
                col.a *= flick;
            }

            // 进出窗口顶部/底部时淡入淡出
            float edge = Mathf.Clamp01((FallTopY - y) / 40f) * Mathf.Clamp01((y - FallBottomY) / 32f);
            col.a *= edge * Mathf.Clamp01(at * 1.8f);
            letterRts[i].localScale = new Vector3(scale, scale, 1f);
            letterTexts[i].color = col;
        }
    }

    // ======================= 第 4 关：轨道解谜 =======================

    // 椭圆轨道上的点（含倾角），front: 0 = 最远（轨道上方），1 = 最近（轨道下方）
    static Vector2 OrbitPos(float angleRad, float rx, float ry, out float front)
    {
        float ca = Mathf.Cos(angleRad), sa = Mathf.Sin(angleRad);
        float ex = rx * ca, ey = ry * sa;
        float tr = OrbitTiltDeg * Mathf.Deg2Rad;
        float ct = Mathf.Cos(tr), st = Mathf.Sin(tr);
        front = 0.5f - 0.5f * sa;
        return new Vector2(OrbitCenterX + ex * ct - ey * st, OrbitCenterY + ex * st + ey * ct);
    }

    RectTransform MakeOrbitRing(string name, float rx, float ry, float alpha)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(lettersRoot, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(rx * 2f / 0.93f, ry * 2f / 0.93f); // 贴图环半径在 0.93 处
        rt.anchoredPosition = new Vector2(OrbitCenterX, OrbitCenterY);
        rt.localEulerAngles = new Vector3(0f, 0f, OrbitTiltDeg);
        Image img = go.GetComponent<Image>();
        img.sprite = orbitRingSprite;
        img.color = new Color(0.62f, 0.90f, 1f, alpha);
        img.raycastTarget = false;
        return rt;
    }

    void BuildOrbitScene(int n)
    {
        // 外圈：真字母轨道；内圈：干扰字母轨道
        orbitRingRt = MakeOrbitRing("OrbitRingOuter", OrbitRx, OrbitRy, 0.80f);
        orbitDecoyRingRt = MakeOrbitRing("OrbitRingInner", DecoyRx, DecoyRy, 0.40f);

        // 中央行星光晕
        GameObject glowGo = new GameObject("OrbitCoreGlow", typeof(RectTransform), typeof(Image));
        RectTransform grt = glowGo.GetComponent<RectTransform>();
        grt.SetParent(lettersRoot, false);
        grt.anchorMin = grt.anchorMax = new Vector2(0.5f, 0.5f);
        grt.pivot = new Vector2(0.5f, 0.5f);
        grt.sizeDelta = new Vector2(340f, 340f);
        grt.anchoredPosition = new Vector2(OrbitCenterX, OrbitCenterY);
        Image gimg = glowGo.GetComponent<Image>();
        gimg.sprite = glowSprite;
        gimg.color = new Color(1f, 0.46f, 0.26f, 0.55f);
        gimg.raycastTarget = false;

        // 中央行星（火星全息球，缓慢自转）
        GameObject coreGo = new GameObject("OrbitCore", typeof(RectTransform), typeof(Image));
        orbitCoreRt = coreGo.GetComponent<RectTransform>();
        orbitCoreRt.SetParent(lettersRoot, false);
        orbitCoreRt.anchorMin = orbitCoreRt.anchorMax = new Vector2(0.5f, 0.5f);
        orbitCoreRt.pivot = new Vector2(0.5f, 0.5f);
        orbitCoreRt.sizeDelta = new Vector2(158f, 158f);
        orbitCoreRt.anchoredPosition = new Vector2(OrbitCenterX, OrbitCenterY);
        orbitCoreImg = coreGo.GetComponent<Image>();
        if (planetSlots != null && planetSlots.Length > 3 && planetSlots[3] != null)
            orbitCoreImg.sprite = planetSlots[3].image.sprite;
        orbitCoreImg.raycastTarget = false;

        // 内圈干扰字母（灰蓝半透明，反向旋转）
        int dn = OrbitDecoys.Length;
        decoyAngle = new float[dn]; decoySpeed = new float[dn];
        for (int k = 0; k < dn; k++)
        {
            decoyAngle[k] = 360f * k / dn + 25f;
            decoySpeed[k] = DecoySpeed * LevelSpeedK(level) * (0.90f + 0.12f * k);
            Text t = MakeText(lettersRoot, "Decoy_" + k, OrbitDecoys[k].ToString(),
                Mathf.RoundToInt(LetterFontSize * 0.74f), new Color(0.60f, 0.74f, 0.94f, 0.5f),
                TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(170f, 130f), true);
            Shadow sh = t.GetComponent<Shadow>();
            if (sh != null) Destroy(sh);
            if (glassMat != null) t.material = glassMat;
            decoyTexts.Add(t);
            decoyRts.Add(t.rectTransform);
        }
    }

    // 第 4 关：字母绕火星公转（近大远小 + 3D 翻转），打对的字母被吸进中央行星
    void UpdateLettersOrbit(float dt, float now, float appear)
    {
        float sk = LevelSpeedK(level);
        float rotT = now * sk;
        // 中央行星缓慢自转 + 呼吸缩放
        if (orbitCoreRt != null)
        {
            orbitCoreRt.localEulerAngles = new Vector3(0f, 0f, -now * 9f);
            float cs = 1f + 0.035f * Mathf.Sin(now * 1.8f);
            orbitCoreRt.localScale = new Vector3(cs, cs, 1f);
        }

        // 干扰字母：内圈反向旋转
        for (int k = 0; k < decoyRts.Count; k++)
        {
            if (decoyRts[k] == null) continue;
            float spd = k < decoySpeed.Length ? decoySpeed[k] : DecoySpeed;
            if (k < decoyAngle.Length) decoyAngle[k] += spd * Mathf.Rad2Deg * dt;
            float a = (k < decoyAngle.Length ? decoyAngle[k] : 0f) * Mathf.Deg2Rad;
            float front;
            Vector2 p = OrbitPos(a, DecoyRx, DecoyRy, out front);
            decoyRts[k].anchoredPosition = p;
            float sc = 0.72f + 0.22f * front;
            float yaw = Mathf.Cos(a) * 30f;
            decoyRts[k].localRotation = Quaternion.Euler(Mathf.Sin(a) * 10f, yaw, 0f);
            sc *= 0.86f + 0.14f * Mathf.Cos(yaw * Mathf.Deg2Rad);
            float at = Mathf.Clamp01((appear - 0.12f) / 0.25f);
            decoyRts[k].localScale = new Vector3(sc, sc, 1f) * (at <= 0f ? 0f : 1f);
            decoyTexts[k].color = new Color(0.60f, 0.74f, 0.94f, (0.30f + 0.34f * front) * at);
        }

        // 真字母：外圈公转
        int n = letterRts.Count;
        for (int i = 0; i < n; i++)
        {
            if (letterRts[i] == null) continue;
            float angVel = i < orbitAngVel.Length ? orbitAngVel[i] : OrbitSpeed;
            if (i < orbitAngle.Length) orbitAngle[i] += angVel * Mathf.Rad2Deg * dt;
            float a = (i < orbitAngle.Length ? orbitAngle[i] : 0f) * Mathf.Deg2Rad;
            float front;
            Vector2 p = OrbitPos(a, OrbitRx, OrbitRy, out front);
            float sc = 0.80f + 0.26f * front;

            float at = Mathf.Clamp01((appear - i * 0.05f) / 0.22f);
            float appearK = at <= 0f ? 0f : EaseOutBack(at);

            float yaw = Mathf.Cos(a) * 34f + Mathf.Sin(rotT * 1.25f + i * 0.9f) * 9f;
            float pitch = Mathf.Sin(rotT * 1.05f + i * 0.7f) * 10f;
            float roll = Mathf.Sin(rotT * 0.85f + i * 0.5f) * 4f;
            letterRts[i].localRotation = Quaternion.Euler(pitch, yaw, roll);
            sc *= 0.86f + 0.14f * Mathf.Cos(yaw * Mathf.Deg2Rad);

            Color col;
            if (i < progress) col = new Color(0.42f, 1f, 0.80f, 1f);
            else if (i == progress) col = Color.white;
            else col = new Color(0.86f, 0.93f, 1f, 0.86f);

            if (state == State.Playing && i == progress)
            {
                sc *= 1f + 0.06f * Mathf.Sin(now * 6.5f);
                if (wrongFlash > 0f)
                {
                    float f = Mathf.Clamp01(wrongFlash / 0.35f * 1.4f);
                    col = Color.Lerp(col, new Color(1f, 0.28f, 0.28f, 1f), f);
                }
            }

            if (i < letterPops.Length && letterPops[i] > 0f)
            {
                letterPops[i] = Mathf.Max(0f, letterPops[i] - dt * 4.5f);
                sc *= 1f + 0.32f * letterPops[i];
            }

            // 已打对：被吸进中央行星（缩小并淡出）
            if (i < progress)
            {
                float cap = 1f;
                if (i < orbitCapture.Length)
                {
                    orbitCapture[i] = Mathf.Min(1f, orbitCapture[i] + dt / 0.40f);
                    cap = orbitCapture[i];
                }
                float ce = cap * cap * (3f - 2f * cap);
                p = Vector2.Lerp(p, new Vector2(OrbitCenterX, OrbitCenterY), ce);
                sc *= Mathf.Lerp(1f, 0.12f, ce);
                col.a *= 1f - ce;
                if (cap >= 1f) col.a = 0f;
            }
            else if (i < letterBlocked.Length && letterBlocked[i])
            {
                // 被飞碟挡住：字母几乎隐身并闪烁
                float flick = 0.10f + 0.06f * Mathf.Abs(Mathf.Sin(now * 26f + i));
                col.a *= flick;
            }

            if (at <= 0f) col.a = 0f;
            float s = sc * appearK;
            letterRts[i].anchoredPosition = p;
            letterRts[i].localScale = new Vector3(s, s, 1f);
            letterTexts[i].color = col;
        }
    }

    // 第 3 关：字母从正前方（窗口中央，最大）向深空飞去，越来越小并向消失点汇聚
    void UpdateLettersDepth(float dt, float now, float appear)
    {
        int n = letterRts.Count;
        float span = DepthFar - DepthNear;
        float sk = LevelSpeedK(level);
        float rotT = now * sk;
        for (int i = 0; i < n; i++)
        {
            if (letterRts[i] == null) continue;
            if (i < depthZ.Length)
            {
                depthZ[i] += DepthSpeed * sk * dt;
                if (depthZ[i] > DepthFar) depthZ[i] -= span;
            }
            float z = i < depthZ.Length ? depthZ[i] : 1.5f;
            float kz = Mathf.Clamp01((z - DepthNear) / span);
            float sc = DepthFocal / z;

            // 透视投影：固定世界坐标 (X_i, Y_i) 随深度增加向窗口中心的消失点汇聚
            float wx = i < depthX.Length ? depthX[i] : 0f;
            float wy = i < depthY.Length ? depthY[i] : 0f;
            letterRts[i].anchoredPosition = new Vector2(
                DepthCenterX + wx * DepthFocal / z,
                DepthCenterY + wy * DepthFocal / z);

            float at = Mathf.Clamp01((appear - i * 0.04f) / 0.22f);
            float scale = (at <= 0f ? 0f : EaseOutBack(at)) * sc;
            float yaw = Mathf.Sin(rotT * 1.5f + i * 1.1f) * 24f;
            float pitch = Mathf.Sin(rotT * 1.15f + i * 0.7f + 0.4f) * 10f;
            float roll = Mathf.Sin(rotT * 0.9f + i * 0.5f) * 5f;
            letterRts[i].localRotation = Quaternion.Euler(pitch, yaw, roll);
            scale *= 0.86f + 0.14f * Mathf.Cos(yaw * Mathf.Deg2Rad);

            Color col;
            if (i < progress) col = new Color(0.42f, 1f, 0.80f, 1f);
            else if (i == progress) col = Color.white;
            else col = new Color(0.86f, 0.93f, 1f, 0.80f);

            if (state == State.Playing && i == progress)
            {
                scale *= 1f + 0.06f * Mathf.Sin(now * 6.5f);
                if (wrongFlash > 0f)
                {
                    float f = Mathf.Clamp01(wrongFlash / 0.35f * 1.4f);
                    col = Color.Lerp(col, new Color(1f, 0.28f, 0.28f, 1f), f);
                }
            }

            if (i < letterPops.Length && letterPops[i] > 0f)
            {
                letterPops[i] = Mathf.Max(0f, letterPops[i] - dt * 4.5f);
                scale *= 1f + 0.30f * letterPops[i];
            }

            if (i < letterBlocked.Length && letterBlocked[i])
            {
                float flick = 0.10f + 0.06f * Mathf.Abs(Mathf.Sin(now * 26f + i));
                col.a *= flick;
            }

            // 近端淡入、远端淡出（飞到深处消失后从正前方重新出现）
            float fade = Mathf.Clamp01(kz / 0.10f) * Mathf.Clamp01((1f - kz) / 0.16f);
            col.a *= fade * Mathf.Clamp01(at * 1.8f);
            letterRts[i].localScale = new Vector3(scale, scale, 1f);
            letterTexts[i].color = col;
        }
    }

    // ======================= 第 4 关：走进连续山洞通道 =======================
    // 窗口里是一整条连续的山洞通道内壁（没有一圈圈方框）：中心洞口透出外面天光，四周连续黑岩壁；
    // uvRect 缩放让岩壁持续向玩家涌来，uvRect 中心偏移做 9 段 S 形弯道；
    // 字母贴在左右两侧洞壁上，随行进从远到近移动，打字命中后发光放大并从墙上消散消失；
    // 走完一轮若仍有字母未被消灭，则回到入口重新再走一次通道（已消灭的字母不再出现）。

    // 通道中心线在前方相对深度 u(0近→1远) 处的横向偏移：9 段 S 形弯道。
    // 注意：必须用「相对玩家的深度」而非门框固定编号，否则各门框恰好落在正弦零点上，变成笔直通道。
    static float MazeCenterX(float u)
    {
        return Mathf.Sin(u * Mathf.PI * MazeTurns * 0.5f + 0.35f) * MazeBendAmp;
    }

    // 相对玩家深度 rel = 门框进度 - 行进进度（>0 在前方远处，<0 已越过玩家）；
    // 返回透视缩放 0(远)→1(近)，rel 越大越远越小。
    static float MazeDepthScale(float rel)
    {
        // rel 限制在 -0.05..1.05；近端最大 MazeRingNear，远端最小 MazeRingFar
        float k = Mathf.Clamp01(1f - (rel + 0.05f) / 1.05f);   // 近→1 远→0
        return Mathf.Lerp(MazeRingFar, MazeRingNear, k * k);
    }

    void BuildMaze()
    {
        ClearMaze();
        GameObject go = new GameObject("MazeCorridor", typeof(RectTransform));
        mazeRoot = go.GetComponent<RectTransform>();
        mazeRoot.SetParent(viewRoot, false);
        mazeRoot.anchorMin = Vector2.zero; mazeRoot.anchorMax = Vector2.one;
        mazeRoot.offsetMin = Vector2.zero; mazeRoot.offsetMax = Vector2.zero;
        mazeGroup = go.AddComponent<CanvasGroup>();
        mazeGroup.alpha = 1f; mazeGroup.interactable = false; mazeGroup.blocksRaycasts = false;
        if (lettersRoot != null)
        {
            int li = lettersRoot.GetSiblingIndex();
            if (mazeRoot.GetSiblingIndex() > li) mazeRoot.SetSiblingIndex(li);
        }

        // 0) 纯黑遮罩：铺满整个舞台，洞口之外一律全黑，绝不露出背后的星空/驾驶室背景
        GameObject darkGo = new GameObject("CaveDarkness", typeof(RectTransform), typeof(Image));
        RectTransform darkRt = darkGo.GetComponent<RectTransform>();
        darkRt.SetParent(mazeRoot, false);
        darkRt.anchorMin = Vector2.zero; darkRt.anchorMax = Vector2.one;
        darkRt.offsetMin = Vector2.zero; darkRt.offsetMax = Vector2.zero;
        Image darkImg = darkGo.GetComponent<Image>();
        darkImg.color = new Color(0.004f, 0.005f, 0.008f, 1f);
        darkImg.raycastTarget = false;

        // 0.1) 连续山洞通道内壁：一整张不透明贴图铺满窗口，中心洞口透出外面天光，
        //      四周是连续黑岩壁（不再用一圈圈方框门框）。行进靠 uvRect 缩放/偏移实现。
        if (caveTunnelTex != null)
        {
            GameObject tunGo = new GameObject("CaveTunnel", typeof(RectTransform), typeof(RawImage));
            RectTransform tunRt = tunGo.GetComponent<RectTransform>();
            tunRt.SetParent(mazeRoot, false);
            tunRt.anchorMin = tunRt.anchorMax = WindowCenter;
            tunRt.pivot = new Vector2(0.5f, 0.5f);
            tunRt.anchoredPosition = Vector2.zero;
            tunRt.sizeDelta = new Vector2(1500f, 900f);
            mazeTunnelRaw = tunGo.GetComponent<RawImage>();
            mazeTunnelRaw.texture = caveTunnelTex;
            mazeTunnelRaw.uvRect = new Rect(0f, 0f, 1f, 1f);
            mazeTunnelRaw.color = Color.white;
            mazeTunnelRaw.raycastTarget = false;
        }
        mazeTravel = 0f;
        mazeLoopCount = 0;
    }

    void UpdateMaze(float dt)
    {
        if (mazeRoot == null) return;
        float speed = MazeTravelSpeed * LevelSpeedK(level);
        mazeTravel += speed * dt;
        if (mazeTravel >= 1f)
        {
            // 走完一轮：若仍有字母未被消灭 → 不再循环，坠入通道尽头的黑洞（字母将从黑洞里喷出来）
            bool anyLeft = progress < word.Length;
            if (anyLeft && !mazeDiving)
            {
                mazeDiving = true;
                mazeSeq++;
                StartCoroutine(MazeDiveRoutine(mazeSeq));
            }
            mazeTravel = 1f;
        }

        // 连续山洞通道：uvRect 缩放 = 岩壁向玩家涌来（走进通道），
        // uvRect 中心左右/上下偏移 = 9 段 S 形弯曲。贴图径向岩层具自相似性，缩放循环不会跳变。
        if (mazeTunnelRaw != null)
        {
            float ph = Mathf.Repeat(mazeTravel * 2f, 1f);          // 一轮内连续涌来两次
            float uvW = Mathf.Lerp(1.0f, 0.52f, ph);                // 视野放大 → 通道壁向外扩张
            float bendX = Mathf.Sin(mazeTravel * Mathf.PI * MazeTurns + 0.35f) * 0.075f;
            float bendY = Mathf.Sin(mazeTravel * Mathf.PI * MazeTurns * 0.5f + 0.9f) * 0.045f;
            float ux = 0.5f - uvW * 0.5f + bendX;
            float uy = 0.5f - uvW * 0.5f + bendY;
            mazeTunnelRaw.uvRect = new Rect(ux, uy, uvW, uvW);
        }
    }

    // 第 4 关收尾：视觉坠入通道尽头的黑洞（过山车式下沉），随后字母从黑洞里喷出来
    IEnumerator MazeDiveRoutine(int seq)
    {
        // 1) 走廊淡出
        if (mazeGroup != null) yield return FadeCanvas(mazeGroup, mazeGroup.alpha, 0f, 0.5f);
        if (seq != mazeSeq) yield break;

        // 2) 黑洞迎面扑来：越来越大（坠入感）+ 过山车式视野晃动
        bhRoot.gameObject.SetActive(true);
        bhRoot.localScale = Vector3.one * 0.22f;
        bhGroup.alpha = 0f;
        StartCoroutine(TweenScale(bhRoot, 0.22f, 3.4f, 2.1f, true));
        StartCoroutine(FadeCanvas(bhGroup, 0f, 1f, 0.55f));
        diveWeight = 1f;
        Debug.Log("[星空打字] 坠入黑洞（过山车下沉）");
        yield return new WaitForSeconds(2.3f);
        if (seq != mazeSeq) yield break;

        // 3) 穿过事件视界：字母从黑洞中心喷出来
        diveWeight = 0f;
        bhRoot.gameObject.SetActive(false);
        bhGroup.alpha = 0f;
        mazeSprayT = 0.0001f;
        yield return SprayLettersRoutine(seq);
    }

    // 字母从黑洞中心喷涌而出：向四周炸开 + 上抛弧线，随后散开悬浮
    IEnumerator SprayLettersRoutine(int seq)
    {
        int n = letterRts.Count;
        Vector2 origin = new Vector2(0f, 10f);   // 黑洞中心（lettersRoot 局部）
        float t = 0f;
        while (t < 2.1f)
        {
            t += Time.deltaTime;
            if (seq != mazeSeq) yield break;
            for (int i = 0; i < n; i++)
            {
                if (letterRts[i] == null) continue;
                float delay = i * 0.07f + (float)rng.NextDouble() * 0.04f;
                float lt = Mathf.Clamp01((t - delay) / 0.95f);
                if (lt <= 0f)
                {
                    letterRts[i].anchoredPosition = origin;
                    letterRts[i].localScale = Vector3.zero;
                    letterRts[i].localEulerAngles = Vector3.zero;
                    continue;
                }
                // 炸开方向：均匀向外 + 随机半径
                float ang = (i / (float)Mathf.Max(1, n)) * Mathf.PI * 2f + (float)rng.NextDouble() * 0.5f;
                float rad = 130f + 190f * ((i * 0.618f) % 1f);
                Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                float k = EaseOutCubic(lt);
                float arc = Mathf.Sin(lt * Mathf.PI) * 150f;              // 上抛弧线
                letterRts[i].anchoredPosition = origin + dir * rad * k + new Vector2(0f, arc);
                float sc = Mathf.Lerp(0.1f, 1.05f, k);
                letterRts[i].localScale = new Vector3(sc, sc, 1f);
                letterRts[i].localEulerAngles = new Vector3(0f, Mathf.Lerp(200f * (i % 2 == 0 ? 1f : -1f), 0f, k), Mathf.Lerp(30f, 0f, k));
                letterTexts[i].color = new Color(0.86f, 0.95f, 1f, Mathf.Lerp(0.15f, 1f, k));
            }
            yield return null;
        }
        if (seq != mazeSeq) yield break;
        mazeSprayT = -1f;                 // 交回常规更新（悬停模式：不再贴墙）
        mazeTypingOpen = true;
        Debug.Log("[星空打字] 字母已从黑洞喷出，开始打字：" + word);
    }

    // 第 4 关：贴在弯曲通道墙壁上的文字（随行进由远到近）+ 打对后消散
    void UpdateLettersMaze(float dt)
    {
        if (letterRts.Count == 0) return;
        if (state == State.GameOver) return;
        if (mazeSprayT >= 0f) return;   // 字母正从黑洞喷出（由协程驱动位置）
        float now = Time.time;
        float appear = now - levelStartTime;
        float sk = LevelSpeedK(level);

        if (wrongFlash > 0f) wrongFlash = Mathf.Max(0f, wrongFlash - dt);

        // 用所有相关数组的最小长度作为上限，任何数组被清空都不会越界
        int count = letterRts.Count;
        if (mazeWallSide.Length < count) count = mazeWallSide.Length;
        if (mazePhase.Length < count) count = mazePhase.Length;
        if (mazeVanish.Length < count) count = mazeVanish.Length;

        for (int i = 0; i < count; i++)
        {
            if (letterRts[i] == null) continue;
            float side = mazeWallSide[i];
            float vanish = mazeVanish[i];
            if (vanish > 0f && vanish < 1f)
            {
                vanish = Mathf.Min(1f, vanish + dt / MazeVanishTime);
                mazeVanish[i] = vanish;
            }

            // 喷出后悬停模式：字母停留在黑洞喷出的位置，只做消散淡出与颜色更新
            if (mazeTypingOpen)
            {
                float vAlpha = 1f;
                if (vanish > 0f)
                {
                    float e = EaseOutCubic(Mathf.Clamp01(vanish));
                    vAlpha = 1f - e;
                    // 只在消散进行中推进位置/缩放；vanish 到 1 后停止，避免逐帧累加溢出
                    if (vanish < 1f)
                    {
                        Vector2 vp = letterRts[i].anchoredPosition;
                        letterRts[i].anchoredPosition = new Vector2(vp.x, vp.y + dt / MazeVanishTime * 54f);
                        // 按 vanish 绝对值计算缩放（喷出结束基准 1.05），不再逐帧累乘，杜绝 Infinity
                        float sc = 1.05f * (1f + e * 1.25f);
                        letterRts[i].localScale = new Vector3(sc, sc, 1f);
                    }
                }
                Color hoverCol;
                if (vanish > 0f) hoverCol = new Color(0.42f, 1f, 0.82f, vAlpha);
                else if (i < progress) hoverCol = new Color(0f, 0f, 0f, 0f);
                else if (i == progress) hoverCol = Color.white;
                else hoverCol = new Color(0.86f, 0.94f, 1f, 0.9f);
                letterTexts[i].color = hoverCol;
                if (i < mazeGlows.Count && mazeGlows[i] != null)
                {
                    float ga = vanish <= 0f ? 0f : Mathf.Sin(Mathf.Clamp01(vanish) * Mathf.PI) * 0.92f;
                    mazeGlows[i].color = new Color(0.55f, 1f, 0.86f, ga);
                }
                continue;
            }

            // 字母固定在通道的某个进度（mazePhase），随玩家行进从远到近；
            // 用相对深度 rel 判断是否已越过玩家，越过后循环到通道远端（下一弯道）
            float rel = mazePhase[i] - mazeTravel;
            if (rel < -0.03f) rel += 1f;
            float depth = MazeDepthScale(rel);                       // 近大远小
            float nearK = Mathf.Clamp01(depth / MazeRingNear);       // 1=近 0=远

            float at = Mathf.Clamp01((appear - i * 0.05f) / 0.22f);
            float appearScale = at <= 0f ? 0f : EaseOutBack(at);

            // 贴墙：横向跟随当前弯道中心线（相对深度）+ 左右墙面距离（近处更靠两侧）
            float cx = MazeCenterX(rel) * depth * 0.52f;
            float x = cx + side * MazeWallX * (0.30f + 0.70f * nearK);
            float y = Mathf.Lerp(96f, -104f, nearK) + side * 10f;
            y += Mathf.Sin(now * 1.8f * sk + i) * 7f;                // 墙上轻微浮动
            letterRts[i].anchoredPosition = new Vector2(x, y);

            // 3D 侧倾：贴左墙的字向右倾、贴右墙的字向左倾（面向走廊中央）
            float yaw = -side * (26f + 16f * nearK) + Mathf.Sin(now * 1.1f + i) * 4f;
            float roll = side * 4f + Mathf.Sin(now * 0.9f + i * 0.7f) * 3f;

            float baseScale = Mathf.Lerp(0.55f, 1.16f, nearK) * appearScale;
            // 消散：放大 + 淡出 + 上浮旋转
            float vScale = 1f, alpha = 1f, vYaw = 0f;
            if (vanish > 0f)
            {
                float e = EaseOutCubic(vanish);
                vScale = 1f + e * 1.25f;
                alpha = 1f - e;
                vYaw = e * 150f;
                Vector2 vp = letterRts[i].anchoredPosition;
                letterRts[i].anchoredPosition = new Vector2(vp.x, vp.y + e * 54f);
            }
            letterRts[i].localScale = new Vector3(baseScale * vScale, baseScale * vScale, 1f);
            letterRts[i].localEulerAngles = new Vector3(0f, yaw + vYaw, roll);

            Color col;
            if (vanish > 0f)
                col = new Color(0.42f, 1f, 0.82f, alpha);           // 消散中：青绿发光淡出
            else if (i < progress)
                col = new Color(0f, 0f, 0f, 0f);                     // 已打掉（理论上已被消散覆盖）
            else if (i == progress)
                col = new Color(1f, 1f, 1f, Mathf.Lerp(0.55f, 1f, nearK)); // 当前待输入：高亮
            else
                col = new Color(0.82f, 0.94f, 1f, Mathf.Lerp(0.35f, 0.85f, nearK)); // 远处更淡
            letterTexts[i].color = col;

            // 消散光晕：命中瞬间亮起，随后随文字一起淡出
            if (i < mazeGlows.Count && mazeGlows[i] != null)
            {
                float ga;
                if (vanish <= 0f) ga = 0f;
                else ga = Mathf.Sin(Mathf.Clamp01(vanish) * Mathf.PI) * 0.92f;
                mazeGlows[i].color = new Color(0.55f, 1f, 0.86f, ga);
            }
        }
    }

    void ClearMaze()
    {
        if (mazeRoot != null) { Destroy(mazeRoot.gameObject); mazeRoot = null; }
        mazeWallSide = new float[0]; mazePhase = new float[0]; mazeVanish = new float[0];
        mazeGlows.Clear();
        mazeTunnelRaw = null;
        mazeTravel = 0f; mazeLoopCount = 0;
        mazeGroup = null;
        mazeDiving = false; mazeTypingOpen = false; mazeSprayT = -1f; diveWeight = 0f;
        mazeSeq++;                          // 让运行中的黑洞协程失效
        if (bhRoot != null)
        {
            bhRoot.gameObject.SetActive(false);
            bhGroup.alpha = 0f;
            bhRoot.localScale = Vector3.one;
        }
    }

    // ======================= 飞碟（后期关卡阻挡字母）=======================

    void ClearUfos()
    {
        for (int i = 0; i < ufos.Count; i++)
        {
            if (ufos[i].rt != null) Destroy(ufos[i].rt.gameObject);
        }
        ufos.Clear();
        for (int i = 0; i < letterBlocked.Length; i++) letterBlocked[i] = false;
    }

    // 关卡越高：间隔越短、飞得越快、同时出现的越多（第 1 关没有飞碟）
    float UfoInterval(int lv)
    {
        if (lv <= 0) return float.MaxValue;
        // 第 5 关起明显加快生成（提前一波来袭）
        if (lv >= 4) return Mathf.Max(0.85f, 2.4f - (lv - 4) * 0.24f);
        return Mathf.Max(1.25f, 4.6f - (lv - 1) * 0.42f);
    }

    float UfoDuration(int lv)
    {
        return Mathf.Max(1.7f, 3.1f - lv * 0.12f);
    }

    int UfoMaxAlive(int lv)
    {
        if (lv <= 0) return 0;
        if (lv <= 3) return 1;                          // 第 1~4 关：最多 1 个
        // 第 5 关起明显增多：第5关4个，之后每关 +1（第9关8个）
        return Mathf.Min(8, 4 + (lv - 4));
    }

    void SpawnUfo(bool forced = false)
    {
        if (ufoLayer == null || ufoSprite == null) return;
        Ufo u = new Ufo();
        float sw = stageRt.rect.width, sh = stageRt.rect.height;
        if (sw < 10f || sh < 10f) return;

        float ang = (float)(rng.NextDouble() * Mathf.PI * 2f);
        float dirX = Mathf.Cos(ang), dirY = Mathf.Sin(ang) * 0.72f;
        float tx = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.035f;
        float ty = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.05f;
        Vector2 tgt = new Vector2(WindowCenter.x + tx, WindowCenter.y + ty);
        float dist = 0.60f;

        if (forced)
        {
            // 测试用：直接瞄准当前待输入的字母，保证飞碟会从它正前方掠过
            int idx = Mathf.Clamp(progress, 0, Mathf.Max(0, letterRts.Count - 1));
            if (letterRts.Count > 0 && letterRts[idx] != null)
            {
                Vector3 lp = stageRt.InverseTransformPoint(letterRts[idx].position);
                tgt = new Vector2(lp.x / sw + 0.5f, lp.y / sh + 0.5f);
            }
            dist = 0.16f;
        }
        u.start = new Vector2(tgt.x + dirX * dist, tgt.y + dirY * dist * 0.85f);
        u.target = tgt;
        u.perp = new Vector2(-dirY, dirX).normalized;
        u.t = 0f;
        u.dur = forced ? 1.0f : UfoDuration(level) * (0.88f + (float)rng.NextDouble() * 0.24f);
        u.sizePx = 150f;
        u.scaleFrom = 0.30f;
        u.scaleTo = 1.42f + level * 0.025f;
        u.wobble = 10f + (float)rng.NextDouble() * 10f;
        u.phase = (float)(rng.NextDouble() * Mathf.PI * 2f);

        GameObject go = new GameObject("Ufo", typeof(RectTransform), typeof(Image));
        u.rt = go.GetComponent<RectTransform>();
        u.rt.SetParent(ufoLayer, false);
        u.rt.anchorMin = u.rt.anchorMax = new Vector2(0.5f, 0.5f);
        u.rt.pivot = new Vector2(0.5f, 0.5f);
        u.rt.sizeDelta = new Vector2(u.sizePx, u.sizePx);
        u.img = go.GetComponent<Image>();
        u.img.sprite = ufoSprite;
        u.img.preserveAspect = true;
        u.img.raycastTarget = false;
        u.img.color = new Color(1f, 1f, 1f, 0f);
        ufos.Add(u);
    }

    // 供自动测试调用：立即在字母附近生成一个飞碟
    void DebugSpawnUfo()
    {
        SpawnUfo(true);
    }

    void UpdateUfos(float dt)
    {
        if (ufoLayer == null) return;

        // 生成节奏（仅 Playing 状态）
        if (state == State.Playing && level >= 1)
        {
            ufoTimer -= dt;
            if (ufoTimer <= 0f && ufos.Count < UfoMaxAlive(level))
            {
                SpawnUfo();
                ufoTimer = UfoInterval(level) * (0.78f + (float)rng.NextDouble() * 0.44f);
            }
        }

        float sw = stageRt.rect.width, sh = stageRt.rect.height;
        if (sw < 10f || sh < 10f) return;
        float worldScale = worldRoot != null ? worldRoot.lossyScale.x : 1f;
        float now = Time.time;

        // 先清空遮挡标记，再由飞碟重新标记
        for (int i = 0; i < letterBlocked.Length; i++) letterBlocked[i] = false;

        for (int k = ufos.Count - 1; k >= 0; k--)
        {
            Ufo u = ufos[k];
            if (u.rt == null) { ufos.RemoveAt(k); continue; }
            u.t += dt / u.dur;
            if (u.t >= 1f)
            {
                Destroy(u.rt.gameObject);
                ufos.RemoveAt(k);
                continue;
            }

            float e = Mathf.SmoothStep(0f, 1f, u.t);
            Vector2 p = Vector2.Lerp(u.start, u.target, e);
            p += u.perp * Mathf.Sin(u.t * Mathf.PI * 2.4f + u.phase) * 0.022f;
            p.x += Mathf.Sin(now * 7f + u.phase) * 0.004f;
            p.y += Mathf.Cos(now * 5.3f + u.phase) * 0.004f;
            u.rt.anchoredPosition = new Vector2((p.x - 0.5f) * sw, (p.y - 0.5f) * sh);

            // 飞向屏幕：由小变大（越近越大越快）
            float sc = Mathf.Lerp(u.scaleFrom, u.scaleTo, Mathf.Pow(u.t, 1.55f));
            u.rt.localScale = new Vector3(sc, sc, 1f);
            float tilt = Mathf.Sin(u.t * Mathf.PI * 3f + u.phase) * u.wobble + Mathf.Sin(now * 3.1f + u.phase) * 4f;
            u.rt.localRotation = Quaternion.Euler(0f, 0f, tilt);

            float a = Mathf.Clamp01(u.t / 0.14f) * Mathf.Clamp01((1f - u.t) / 0.16f);
            u.img.color = new Color(1f, 1f, 1f, a);

            // 遮挡判定：飞碟范围内的字母被"挡住显示"
            Vector3 up = u.rt.position;
            float radius = u.sizePx * sc * 0.46f * worldScale;
            for (int i = 0; i < letterRts.Count && i < letterBlocked.Length; i++)
            {
                if (letterRts[i] == null) continue;
                Vector3 lp = letterRts[i].position;
                float dx = lp.x - up.x, dy = lp.y - up.y;
                if (dx * dx + dy * dy < radius * radius) letterBlocked[i] = true;
            }
        }
    }

    void UpdateEffects(float dt)
    {
        if (bhRoot.gameObject.activeSelf)
        {
            bhDiskRt.Rotate(0f, 0f, -55f * dt, Space.Self);
            float p = 1f + 0.04f * Mathf.Sin(Time.time * 3f);
            bhCoreRt.localScale = new Vector3(p, p, 1f);
        }
        if (highlightPulse && highlightIndex >= 0 && highlightIndex < LevelCount)
        {
            float p = 1f + 0.08f * Mathf.Sin(Time.time * 7f);
            planetSlots[highlightIndex].root.localScale = new Vector3(p, p, 1f);
        }
    }

    void HandleInput()
    {
        if (state == State.Finished || state == State.GameOver)
        {
            if (Input.GetKeyDown(KeyCode.R) || Input.GetKeyDown(KeyCode.Return)) RestartGame();
            return;
        }
        if (state != State.Playing) return;

        // 触屏/鼠标点击虚拟键盘 → 输入对应字母（触屏设备无需外接键盘）
        if (Input.GetMouseButtonDown(0) ||
            (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began))
        {
            Vector2 pos = Input.mousePosition;
            if (Input.touchCount > 0) pos = Input.GetTouch(0).position;
            Debug.Log("[星空打字] 点击屏幕 pos=" + pos);
            for (int ki = 0; ki < 26; ki++)
            {
                if (keyRts[ki] == null) continue;
                if (RectTransformUtility.RectangleContainsScreenPoint(keyRts[ki], pos, null))
                {
                    TypeLetter((char)('A' + ki));
                    return;
                }
            }
        }

        string s = Input.inputString;
        if (string.IsNullOrEmpty(s)) return;
        for (int i = 0; i < s.Length; i++)
        {
            char ch = s[i];
            if (ch == '\b') { UndoLast(); continue; }
            if (ch >= 'a' && ch <= 'z') ch = (char)(ch - 32);
            if (ch < 'A' || ch > 'Z') continue;
            TypeLetter(ch);
            if (state != State.Playing) break;
        }
    }

    void TypeLetter(char ch)
    {
        if (state != State.Playing || progress >= word.Length) return;
        // 坠入/喷出过程中不能打字；字母喷出落位后 mazeTypingOpen=true 恢复输入
        // （mazeDiving 保持 true 防止走廊重复触发坠入，故须叠加 typingOpen 判断）
        if (ModeForLevel(level) == ModeMaze && mazeDiving && !mazeTypingOpen) return;
        int ki = ch - 'A';
        if (ch == word[progress])
        {
            int idx = progress;
            if (ki >= 0 && ki < 26) { keyLit[ki] = true; keyFlash[ki] = 0f; keyPop[ki] = 1f; }
            PlayKeyTick(true);
            letterPops[idx] = 1f;
            // 第 2 关：打对字母立即从窗口下沿发射一枚追踪导弹，命中后爆炸把字母打掉
            if (ModeForLevel(level) == ModeFalling) LaunchMissile(idx);
            // 第 4 关：打对字母 → 墙壁上的文字发光放大并从墙上消散消失
            if (ModeForLevel(level) == ModeMaze && idx < mazeVanish.Length) mazeVanish[idx] = 0.0001f;
            progress++;
            if (progress >= word.Length)
            {
                // 第 5 关起一关多词：还有下一个词则切换继续打，全部打完才通关
                if (levelWords != null && wordIndex + 1 < levelWords.Length)
                {
                    StartCoroutine(AdvanceWord());
                }
                else
                    StartCoroutine(ClearRoutine());
            }
        }
        else
        {
            if (ki >= 0 && ki < 26) { keyFlash[ki] = 0.35f; keyPop[ki] = 0.6f; }
            PlayKeyTick(false);
            wrongFlash = 0.35f;
            letterShake = 0.25f;
        }
    }

    void UndoLast()
    {
        if (progress > 0) progress--;
        // 按键点亮状态按"已打对的前缀"重算
        for (int i = 0; i < 26; i++) keyLit[i] = false;
        for (int i = 0; i < progress && i < word.Length; i++)
        {
            int ki = word[i] - 'A';
            if (ki >= 0 && ki < 26) keyLit[ki] = true;
        }
    }

    // ======================= 通关 / 转场动画 =======================

    static float EaseOutBack(float t)
    {
        t = Mathf.Clamp01(t);
        const float c1 = 1.70158f, c3 = c1 + 1f;
        float u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }

    static float EaseOutCubic(float t)
    {
        t = Mathf.Clamp01(t);
        float u = 1f - t;
        return 1f - u * u * u;
    }

    IEnumerator FadeCanvas(CanvasGroup g, float from, float to, float dur)
    {
        float t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            if (g != null) g.alpha = Mathf.Lerp(from, to, Mathf.Clamp01(t / dur));
            yield return null;
        }
        if (g != null) g.alpha = to;
    }

    IEnumerator TweenScale(RectTransform rt, float from, float to, float dur, bool backOut)
    {
        float t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / dur);
            float e = backOut ? EaseOutBack(k) : EaseOutCubic(k);
            float s = Mathf.LerpUnclamped(from, to, e);
            if (rt != null) rt.localScale = new Vector3(s, s, 1f);
            yield return null;
        }
        if (rt != null) rt.localScale = new Vector3(to, to, 1f);
    }

    IEnumerator FadeSky(float from, float to, float dur)
    {
        float t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            Color c = skyImage.color;
            c.a = Mathf.Lerp(from, to, Mathf.Clamp01(t / dur));
            skyImage.color = c;
            yield return null;
        }
        Color c2 = skyImage.color;
        c2.a = to;
        skyImage.color = c2;
    }

    IEnumerator PopInSlot(PlanetSlot slot, float dur)
    {
        float t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / dur);
            float s;
            if (k < 0.6f) s = Mathf.Lerp(0.1f, 1.22f, EaseOutCubic(k / 0.6f));
            else s = Mathf.Lerp(1.22f, 1f, (k - 0.6f) / 0.4f);
            slot.root.localScale = new Vector3(s, s, 1f);
            slot.group.alpha = Mathf.Clamp01(k * 3f);
            yield return null;
        }
        slot.root.localScale = Vector3.one;
        slot.group.alpha = 1f;
    }

    // 驾驶室整体变换：不做倾斜，只做"向前推进"——以窗口中心为基准放大（窗口稳稳留在原位、
    // 驾驶室整体向窗口靠近一点），每次通关累加一点并保持到下一关通关
    void SetWorldPush(float forward)
    {
        worldForward = forward;
        worldTilt = 0f;
        if (worldRoot == null) return;
        float s = 1f + forward;
        worldTiltScale = s;
        worldRoot.localEulerAngles = Vector3.zero;
        worldRoot.localScale = new Vector3(s, s, 1f);
        // 让窗口中心（WindowCenter）在放大后仍停在原位置：整体下移抵消放大带来的上移
        float winOffY = (WindowCenter.y - 0.5f) * stageRt.rect.height;
        worldRoot.anchoredPosition = new Vector2(0f, -winOffY * (s - 1f));
    }

    IEnumerator TweenWorldPush(float from, float to, float dur, bool easeOut)
    {
        float t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / dur);
            float e = easeOut ? EaseOutCubic(k) : Mathf.SmoothStep(0f, 1f, k);
            SetWorldPush(Mathf.Lerp(from, to, e));
            yield return null;
        }
        SetWorldPush(to);
    }

    // 第 5 关起：一个单词打完后，切到下一个单词继续打（不触发通关）
    IEnumerator AdvanceWord()
    {
        state = State.Transition;
        ClearUfos();
        ClearMissiles();
        // 打完的词闪一下绿光再淡出
        lettersGroup.alpha = 1f;
        yield return new WaitForSeconds(0.18f);
        yield return FadeCanvas(lettersGroup, 1f, 0f, 0.16f);

        wordIndex++;
        word = levelWords[wordIndex];
        progress = 0;
        wrongFlash = 0f;
        letterShake = 0f;
        ResetKeys();
        lettersRoot.localEulerAngles = new Vector3(0f, 0f, currentAngle);
        lettersRoot.anchoredPosition = Vector2.zero;
        float ls = LetterScaleForLevel(level);
        lettersRoot.localScale = new Vector3(ls, ls, 1f);
        BuildLetters(word);
        lettersGroup.alpha = 1f;
        ufoTimer = 0.5f + (float)rng.NextDouble() * 0.5f;
        UpdateWordHint();
        state = State.Playing;
        Debug.Log("[星空打字] 第 " + (level + 1) + " 关，切换到第 " + (wordIndex + 1) + "/" + levelWords.Length + " 个单词：" + word);
    }

    IEnumerator ClearRoutine()
    {
        state = State.Transition;
        int lv = level;
        ClearUfos();
        ClearMaze();
        if (timerText != null) timerText.text = "";

        // 第 2 关：等最后一枚导弹命中、把最后一个字母打掉后再进入通关动画
        if (ModeForLevel(lv) == ModeFalling)
        {
            float mw = 0f;
            while (missiles.Count > 0 && mw < 0.8f) { mw += Time.deltaTime; yield return null; }
        }

        // 1) 字母淡出
        yield return FadeCanvas(lettersGroup, 1f, 0f, 0.22f);
        lettersRoot.gameObject.SetActive(false);

        // 2) 驾驶室向前推进一点点：每次通关累加，一直保持到下一关通关才继续推进
        float targetPush = (lv + 1) * ClearPushStep;
        StartCoroutine(TweenWorldPush(worldForward, targetPush, 0.55f, true));
        // 过关不再播放原合成音乐，只播中文语音
        SpeakClearVoice(lv);

        // 3) 准备通关文字
        bannerText.text = "LEVEL " + (lv + 1) + " CLEAR!";
        revealText.text = SkyArt.PlanetNames[lv];
        bannerGroup.alpha = 0f;
        revealGroup.alpha = 0f;

        // 4) 黑洞登场（弹入 + 淡入，吸积盘持续旋转）
        bhRoot.gameObject.SetActive(true);
        bhRoot.localScale = Vector3.one * 0.25f;
        bhGroup.alpha = 0f;
        StartCoroutine(TweenScale(bhRoot, 0.25f, 1f, 0.55f, true));
        StartCoroutine(FadeCanvas(bhGroup, 0f, 1f, 0.45f));
        StartCoroutine(FadeCanvas(bannerGroup, 0f, 1f, 0.40f));
        StartCoroutine(FadeCanvas(revealGroup, 0f, 1f, 0.40f));

        // 5) 依次解锁当前行星（水→金→地→火→木→土→天→海→冥）
        PlanetSlot slot = planetSlots[lv];
        if (slot != null)
        {
            slot.group.alpha = 0f;
            slot.root.localScale = Vector3.one * 0.1f;
            slot.root.gameObject.SetActive(true);
            highlightIndex = lv;
            highlightPulse = false;
            StartCoroutine(PopInSlot(slot, 0.55f));
        }

        float w = 0f;
        while (w < 0.60f) { w += Time.deltaTime; yield return null; }
        highlightPulse = true;
        float w2 = 0f;
        while (w2 < 2.20f) { w2 += Time.deltaTime; yield return null; }
        highlightPulse = false;
        if (highlightIndex >= 0 && highlightIndex < LevelCount)
            planetSlots[highlightIndex].root.localScale = Vector3.one;
        highlightIndex = -1;

        // 6) 黑洞与文字淡出
        StartCoroutine(FadeCanvas(bhGroup, bhGroup.alpha, 0f, 0.50f));
        StartCoroutine(FadeCanvas(bannerGroup, bannerGroup.alpha, 0f, 0.40f));
        StartCoroutine(FadeCanvas(revealGroup, revealGroup.alpha, 0f, 0.40f));
        yield return new WaitForSeconds(0.50f);
        bhRoot.gameObject.SetActive(false);

        // 7) 最后一关：推进回到原位（方便展示全部九大行星）→ 全部通关横幅
        if (lv >= LevelCount - 1)
        {
            yield return TweenWorldPush(worldForward, 0f, 0.55f, false);
            state = State.Finished;
            bannerText.text = "ALL 9 PLANETS COLLECTED!";
            revealText.text = "PRESS  R  TO PLAY AGAIN";
            bannerGroup.alpha = 0f;
            revealGroup.alpha = 0f;
            StartCoroutine(FadeCanvas(bannerGroup, 0f, 1f, 0.5f));
            StartCoroutine(FadeCanvas(revealGroup, 0f, 1f, 0.5f));
            Debug.Log("[星空打字] 九关全部通关！");
            yield break;
        }

        // 8) 进入下一关：驾驶室保持当前倾斜角，星空换画面 + 字母旋转 90°
        StartCoroutine(TransitionRoutine(lv + 1));
    }

    IEnumerator TransitionRoutine(int next)
    {
        float prevAngle = currentAngle;
        // 特殊关卡（第 2 关下落 / 第 3 关纵深）字母按屏幕方向显示，不叠加旋转；
        // 从特殊关卡回到经典关卡时从 90° 重新开始逐关 +90°
        float nextAngle;
        if (ModeForLevel(next) != ModeWave) nextAngle = 0f;
        else if (ModeForLevel(level) != ModeWave) nextAngle = 90f;
        else nextAngle = prevAngle + 90f;

        // 星空淡出到黑（驾驶室保持倾斜，不再回正）
        yield return FadeSky(skyImage.color.a, 0f, 0.35f);

        // 黑屏期间生成/切换下一关星空画面
        skyImage.texture = GetSkyTexture(next);

        // 字母容器整体旋转 90°（此时字母已隐藏）
        float t = 0f, dur = 0.55f;
        while (t < dur)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / dur);
            currentAngle = Mathf.Lerp(prevAngle, nextAngle, Mathf.SmoothStep(0f, 1f, k));
            lettersRoot.localEulerAngles = new Vector3(0f, 0f, currentAngle);
            yield return null;
        }
        currentAngle = nextAngle;
        lettersRoot.localEulerAngles = new Vector3(0f, 0f, currentAngle);

        // 星空淡入并开始下一关
        StartCoroutine(FadeSky(0f, 1f, 0.50f));
        StartLevel(next);
        Debug.Log("[星空打字] 进入第 " + (next + 1) + " 关，单词=" + Words[next] + "，旋转=" + Mathf.RoundToInt(currentAngle) + "°");
    }

    void RestartGame()
    {
        StopAllCoroutines();
        if (audioSource != null) audioSource.Stop();
        bhRoot.gameObject.SetActive(false);
        bhGroup.alpha = 0f;
        highlightIndex = -1;
        highlightPulse = false;

        for (int i = 0; i < LevelCount; i++)
        {
            planetSlots[i].root.gameObject.SetActive(false);
            planetSlots[i].root.localScale = Vector3.one;
            planetSlots[i].group.alpha = 0f;
        }
        bannerGroup.alpha = 0f;
        revealGroup.alpha = 0f;
        bannerText.text = "";
        revealText.text = "";

        currentAngle = 0f;
        SetWorldPush(0f);
        swayWeight = 0f;
        if (viewRoot != null)
        {
            viewRoot.localEulerAngles = Vector3.zero;
            viewRoot.anchoredPosition = Vector2.zero;
            viewRoot.localScale = Vector3.one;
        }
        ResetKeys();
        ClearUfos();
        ClearMissiles();
        ufoTimer = float.MaxValue;
        timeLeft = 0f;
        pan = Vector2.zero;
        panTarget = Vector2.zero;
        skyZoomCur = 1f;
        skyImage.color = Color.white;
        skyImage.uvRect = new Rect(0f, 0f, UvW, UvH);
        skyImage.texture = GetSkyTexture(0);
        StartLevel(0);
    }
}
