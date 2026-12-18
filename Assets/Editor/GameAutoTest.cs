#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// 自动化玩法回归测试（仅编辑器内、仅当工程根目录 .workbuddy/autotest_trigger.txt 存在时启动）：
// 进入 Play → 逐关模拟打字通关 → 在各阶段截图到 .workbuddy/autotest/ → 退出 Play。
// 覆盖：初始画面、打字进度、通关黑洞/行星解锁、第 2 关下落字母+导弹+飞碟遮挡、
//       第 3 关过山车晃动+纵深飞行、第 4 关黑洞通道(9弯道)+墙壁文字消散、第 7 关天王星情景句、
//       后续关卡旋转与推进、最终通关横幅、重开、倒计时归零 Game Over 与重开。
[InitializeOnLoad]
public static class GameAutoTest
{
    static string WorkDir { get { return Path.Combine(Path.GetDirectoryName(Application.dataPath), ".workbuddy"); } }
    static string Trigger { get { return Path.Combine(WorkDir, "autotest_trigger.txt"); } }
    static string DoneFile { get { return Path.Combine(WorkDir, "autotest_done.txt"); } }
    static string ShotDir { get { return Path.Combine(WorkDir, "autotest"); } }

    const string KPhase = "GameAutoTest.Phase";
    const string KT0 = "GameAutoTest.T0";
    const string KIdx = "GameAutoTest.Idx";

    static double nextPoll;

    static GameAutoTest()
    {
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
    }

    static double Now { get { return EditorApplication.timeSinceStartup; } }
    static double T0 { get { return SessionState.GetFloat(KT0, 0f); } set { SessionState.SetFloat(KT0, (float)value); } }
    static int Phase { get { return SessionState.GetInt(KPhase, 0); } set { SessionState.SetInt(KPhase, value); } }

    static void Shot(string name)
    {
        if (!Directory.Exists(ShotDir)) Directory.CreateDirectory(ShotDir);
        ScreenCapture.CaptureScreenshot(Path.Combine(ShotDir, name), 1);
        Debug.Log("[自动测试] 截图 " + name);
    }

    static CockpitTypingGame Game
    {
        get { return UnityEngine.Object.FindObjectOfType<CockpitTypingGame>(); }
    }

    static object GetField(object o, string name)
    {
        FieldInfo f = o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        return f != null ? f.GetValue(o) : null;
    }

    static string StateStr(CockpitTypingGame g) { return GetField(g, "state").ToString(); }
    static int Level(CockpitTypingGame g) { return (int)GetField(g, "level"); }
    static string Word(CockpitTypingGame g) { return (string)GetField(g, "word"); }

    static void Call(CockpitTypingGame g, string method)
    {
        MethodInfo m = g.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic);
        if (m != null) m.Invoke(g, null);
    }

    static void TypeChar(CockpitTypingGame g, char c)
    {
        MethodInfo m = g.GetType().GetMethod("TypeLetter", BindingFlags.Instance | BindingFlags.NonPublic);
        if (m != null) m.Invoke(g, new object[] { c });
    }

    // 从当前已输入进度开始，把剩余字母全部打出
    static void TypeWholeWord(CockpitTypingGame g)
    {
        string w = Word(g);
        if (string.IsNullOrEmpty(w)) return;
        int done = (int)(GetField(g, "progress") ?? 0);
        for (int i = done; i < w.Length; i++) TypeChar(g, w[i]);
    }

    static void ResetTest()
    {
        Phase = 0;
        T0 = 0;
        SessionState.SetInt(KIdx, 0);
        try { if (File.Exists(DoneFile)) File.Delete(DoneFile); } catch { }
    }

    static void Tick()
    {
        double now = Now;
        if (now < nextPoll) return;
        nextPoll = now + 0.05;

        if (Phase == 0)
        {
            if (!File.Exists(Trigger)) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                // 先退出残留的 Play，下一帧再启动测试（避免在旧 Play 会话上叠加）
                EditorApplication.isPlaying = false;
                return;
            }
            File.Delete(Trigger);
            ResetTest();
            Phase = 1;
            T0 = now;
            EditorApplication.isPlaying = true;
            Debug.Log("[自动测试] 进入 Play");
            return;
        }

        if (Phase == 1)
        {
            if (!EditorApplication.isPlaying)
            {
                if (now - T0 > 8)
                {
                    Debug.LogError("[自动测试] 进入 Play 超时");
                    ResetTest();
                }
                return;
            }
            CockpitTypingGame g = Game;
            if (g == null) return;
            if (now - T0 < 1.8) return;
            Shot("01_start.png");
            T0 = now;
            Phase = 2;
            return;
        }

        if (Phase == 2)
        {
            CockpitTypingGame g = Game;
            if (g == null) return;
            if (now - T0 < 0.9) return;
            string w = Word(g);
            if (string.IsNullOrEmpty(w)) return;
            // 打前 3 个字母，截图"打字进行中"
            int n = Mathf.Min(3, w.Length);
            for (int i = 0; i < n; i++) TypeChar(g, w[i]);
            Shot("02_typing.png");
            T0 = now;
            Phase = 3;
            return;
        }

        if (Phase == 3)
        {
            CockpitTypingGame g = Game;
            if (g == null) return;
            if (now - T0 < 0.8) return;
            // 打完剩余字母 → 触发通关
            TypeWholeWord(g);
            T0 = now;
            Phase = 4;
            return;
        }

        if (Phase == 4)
        {
            // 通关动画：黑洞 + 第一颗行星（等待约 1.6s 后截图）
            if (now - T0 < 1.6) return;
            Shot("03_clear_blackhole_planet1.png");
            SessionState.SetInt(KIdx, 0);
            T0 = now;
            Phase = 5;
            return;
        }

        if (Phase == 5)
        {
            // 等待进入第 2 关（下落字母），进入后再等字母出现动画结束
            CockpitTypingGame g = Game;
            if (g == null) return;
            if (StateStr(g) == "Playing" && Level(g) == 1)
            {
                if (SessionState.GetInt(KIdx, 0) == 0)
                {
                    SessionState.SetInt(KIdx, 1);
                    T0 = now;
                    return;
                }
                if (now - T0 > 1.1)
                {
                    Shot("04_level2_falling.png");
                    SessionState.SetInt(KIdx, 0);
                    T0 = now;
                    Phase = 12;
                }
            }
            else if (now - T0 > 15)
            {
                Debug.LogError("[自动测试] 等待第 2 关超时 state=" + StateStr(g) + " level=" + Level(g));
                Finish();
            }
            return;
        }

        if (Phase == 12)
        {
            // 等截图写盘后，强制生成一个飞碟飞向字母，验证"飞碟阻挡字母显示"
            if (now - T0 < 0.45) return;
            CockpitTypingGame g = Game;
            if (g == null) return;
            Call(g, "DebugSpawnUfo");
            T0 = now;
            Phase = 13;
            return;
        }

        if (Phase == 13)
        {
            if (now - T0 < 0.78) return;
            Shot("04b_ufo_block.png");
            T0 = now;
            Phase = 14;
            return;
        }

        if (Phase == 14)
        {
            if (now - T0 < 0.55) return;
            // 打第 1 个字母 → 发射导弹（截导弹飞行画面）
            CockpitTypingGame g = Game;
            if (g == null) return;
            string w = Word(g);
            if (!string.IsNullOrEmpty(w)) TypeChar(g, w[0]);
            T0 = now;
            Phase = 15;
            return;
        }

        if (Phase == 15)
        {
            if (now - T0 < 0.12) return;
            Shot("04c_level2_missile.png");
            T0 = now;
            Phase = 16;
            return;
        }

        if (Phase == 16)
        {
            if (now - T0 < 0.26) return;
            Shot("04d_level2_boom.png");
            T0 = now;
            Phase = 17;
            return;
        }

        if (Phase == 17)
        {
            if (now - T0 < 0.55) return;
            SessionState.SetInt(KIdx, 0);
            T0 = now;
            Phase = 6;
            return;
        }

        if (Phase == 6)
        {
            // 依次打通第 2~9 关，每关字母出现后截图再打字
            CockpitTypingGame g = Game;
            if (g == null) return;
            string st = StateStr(g);
            int lv = Level(g);

            if (st == "Finished")
            {
                Phase = 8;
                T0 = now;
                return;
            }
            if (st == "Playing")
            {
                int sub = SessionState.GetInt(KIdx, 0);
                if (sub == 0)
                {
                    SessionState.SetInt(KIdx, 1);
                    T0 = now;
                    return;
                }
                if (sub == 1)
                {
                    if (now - T0 < 1.1) return;
                    if (lv == 2)
                    {
                        Shot("05_level3_rollercoaster_a.png");
                        SessionState.SetInt(KIdx, 3);
                        T0 = now;
                        return;
                    }
                    if (lv == 3)
                    {
                        Shot("06_level4_maze_corridor.png");
                        SessionState.SetInt(KIdx, 3);
                        T0 = now;
                        return;
                    }
                    if (lv == 6)
                    {
                        SessionState.SetInt(KIdx, 5);
                        T0 = now;
                        return;
                    }
                    if (lv == 8)
                    {
                        Shot("07_level9_rot180.png");
                        SessionState.SetInt(KIdx, 2);
                        T0 = now;
                        return;
                    }
                }
                else if (sub == 5)
                {
                    // 第七关：等待情景句呼吸到较亮时刻，截图验证描述天王星的那句话
                    if (now - T0 < 0.9) return;
                    Shot("06d_level7_uranus_sentence.png");
                    SessionState.SetInt(KIdx, 2);
                    T0 = now;
                    return;
                }
                else if (sub == 3)
                {
                    if (now - T0 < 0.55) return;
                    if (lv == 3)
                    {
                        Shot("06b_level4_maze_moving.png");
                        // 打前 2 个字母 → 截"墙壁文字消散"画面
                        string w = Word(g);
                        int done = (int)(GetField(g, "progress") ?? 0);
                        for (int i = done; i < Mathf.Min(done + 2, w.Length); i++) TypeChar(g, w[i]);
                        SessionState.SetInt(KIdx, 4);
                        T0 = now;
                        return;
                    }
                    Shot("05b_level3_rollercoaster_b.png");
                    SessionState.SetInt(KIdx, 2);
                    T0 = now;
                    return;
                }
                else if (sub == 4)
                {
                    if (now - T0 < 0.25) return;
                    Shot("06c_level4_maze_vanish.png");
                    SessionState.SetInt(KIdx, 2);
                    T0 = now;
                    return;
                }
                else if (sub == 2)
                {
                    if (now - T0 < 0.45) return;
                }
                TypeWholeWord(g);
                SessionState.SetInt(KIdx, 0);
                T0 = now;
                Phase = 7;
            }
            return;
        }

        if (Phase == 7)
        {
            // 等待本次通关动画走完、进入下一关或通关完成
            CockpitTypingGame g = Game;
            if (g == null) return;
            string st = StateStr(g);
            if (st == "Playing" || st == "Finished") { Phase = 6; return; }
            if (now - T0 > 15)
            {
                Debug.LogError("[自动测试] 等待转场超时 state=" + st + " level=" + Level(g));
                Finish();
            }
            return;
        }

        if (Phase == 8)
        {
            // 通关后等待横幅出现，然后截图（截图异步写盘，等一会儿再重开）
            if (now - T0 < 1.2) return;
            Shot("08_finished_banner.png");
            T0 = now;
            Phase = 11;
            return;
        }

        if (Phase == 11)
        {
            if (now - T0 < 0.6) return;
            CockpitTypingGame g = Game;
            if (g != null) Call(g, "RestartGame");
            T0 = now;
            Phase = 9;
            return;
        }

        if (Phase == 9)
        {
            if (now - T0 < 1.6) return;
            Shot("09_restarted.png");
            T0 = now;
            Phase = 10;
            return;
        }

        if (Phase == 10)
        {
            // 重开后再验证倒计时归零 → 游戏结束
            if (now - T0 < 0.8) return;
            CockpitTypingGame g = Game;
            if (g != null) Call(g, "DebugTimeUp");
            T0 = now;
            Phase = 18;
            return;
        }

        if (Phase == 18)
        {
            if (now - T0 < 1.5) return;
            Shot("10_gameover.png");
            T0 = now;
            Phase = 19;
            return;
        }

        if (Phase == 19)
        {
            if (now - T0 < 0.6) return;
            CockpitTypingGame g = Game;
            if (g != null) Call(g, "RestartGame");
            T0 = now;
            Phase = 20;
            return;
        }

        if (Phase == 20)
        {
            if (now - T0 < 1.4) return;
            Shot("11_restarted_after_gameover.png");
            T0 = now;
            Phase = 21;
            return;
        }

        if (Phase == 21)
        {
            if (now - T0 < 0.8) return;
            Finish();
        }
    }

    static void Finish()
    {
        if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
        ResetTest();
        try
        {
            if (!Directory.Exists(WorkDir)) Directory.CreateDirectory(WorkDir);
            File.WriteAllText(DoneFile, DateTime.Now.ToString("HH:mm:ss"));
        }
        catch { }
        Debug.Log("[自动测试] 完成");
    }
}
#endif
