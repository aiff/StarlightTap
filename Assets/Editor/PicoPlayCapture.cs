using UnityEditor;
using UnityEngine;
using System.IO;

// 自动化截图：检测触发文件 -> 进 Play -> 截屏 -> 退出 Play。
[InitializeOnLoad]
public static class PicoPlayCapture
{
    // 工程根目录下的 .workbuddy 目录（自动创建）
    static string WorkDir { get { return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), ".workbuddy"); } }
    static string Trigger { get { return System.IO.Path.Combine(WorkDir, "play_capture_trigger.txt"); } }
    static string Shot { get { return System.IO.Path.Combine(WorkDir, "play_capture.png"); } }
    const string KPhase = "PicoCap.Phase";
    const string KT0 = "PicoCap.T0";

    static double nextPoll;

    static PicoPlayCapture()
    {
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
    }

    static void Tick()
    {
        double now = EditorApplication.timeSinceStartup;
        if (now < nextPoll) return;
        nextPoll = now + 0.3;

        int phase = SessionState.GetInt(KPhase, 0);

        string resetTrigger = System.IO.Path.Combine(WorkDir, "cap_reset_trigger.txt");
        if (File.Exists(resetTrigger))
        {
            File.Delete(resetTrigger);
            if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
            SessionState.SetInt(KPhase, 0);
            return;
        }

        string refreshTrigger = System.IO.Path.Combine(WorkDir, "refresh_trigger.txt");
        if (File.Exists(refreshTrigger))
        {
            File.Delete(refreshTrigger);
            UnityEditor.AssetDatabase.Refresh();
            return;
        }

        // APK 打包触发（编辑器内执行，命令行批处理走 -executeMethod ApkBuildScript.Build）
        string buildTrigger = System.IO.Path.Combine(WorkDir, "build_apk_trigger.txt");
        if (File.Exists(buildTrigger))
        {
            File.Delete(buildTrigger);
            if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
            ApkBuildScript.BuildFromTrigger();
            return;
        }

        if (phase == 0)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!File.Exists(Trigger)) return;
            File.Delete(Trigger);
            SessionState.SetInt(KPhase, 1);
            EditorApplication.isPlaying = true;
            return;
        }

        if (phase == 1)
        {
            if (!EditorApplication.isPlaying) return;
            var cams = Object.FindObjectsOfType<Camera>();
            Camera best = null;
            foreach (var c in cams)
            {
                if (c == null || !c.CompareTag("MainCamera")) continue;
                if (best == null || c.depth > best.depth) best = c;
            }
            if (best != null)
            {
                best.clearFlags = CameraClearFlags.Skybox;
#if !UNITY_6000_0_OR_NEWER
                // Unity 6 移除了 legacy VR 模块（com.unity.modules.vr）与 Camera.stereoTargetEye。
                best.stereoTargetEye = StereoTargetEyeMask.None;
#endif
            }
            if (!Directory.Exists(WorkDir)) Directory.CreateDirectory(WorkDir);
            SessionState.SetFloat(KT0, (float)now);
            SessionState.SetInt(KPhase, 2);
            return;
        }

        if (phase == 2)
        {
            if (!EditorApplication.isPlaying) { SessionState.SetInt(KPhase, 0); return; }
            float t0 = SessionState.GetFloat(KT0, 0f);
            if (now - t0 < 5.0) return;
            if (File.Exists(Shot)) File.Delete(Shot);
            ScreenCapture.CaptureScreenshot(Shot, 2);
            SessionState.SetInt(KPhase, 3);
            SessionState.SetFloat(KT0, (float)now);
            return;
        }

        if (phase == 3)
        {
            float t0 = SessionState.GetFloat(KT0, 0f);
            if (now - t0 < 5.0) return;
            EditorApplication.isPlaying = false;
            SessionState.SetInt(KPhase, 0);
        }
    }
}
