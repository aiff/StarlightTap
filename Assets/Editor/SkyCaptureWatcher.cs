using UnityEditor;
using UnityEngine;
using System.IO;

// v3: 用主相机 RenderTexture 渲染，固定 1344x756，不受 Game 视图布局影响。
// 兼容编辑/播放两种状态，完成后自动退出 Play。一次标记只截一张。
[InitializeOnLoad]
public static class SkyCaptureWatcher
{
    const string FlagFile = "capture_now.txt";
    const string OutFile = "screenshot_cockpit.png";
    const int W = 1344, H = 756;
    static int stage = 0;   // 0空闲 1已进入/确认Play等待稳定 2已截图等待写盘 3准备退出
    static double tStage;

    static SkyCaptureWatcher()
    {
        EditorApplication.update -= Check;
        EditorApplication.update += Check;
    }

    static void SetStage(int s)
    {
        stage = s;
        tStage = EditorApplication.timeSinceStartup;
    }

    static void Check()
    {
        double now = EditorApplication.timeSinceStartup;
        double elapsed = now - tStage;

        if (stage == 0)
        {
            if (!File.Exists(FlagFile)) return;
            File.Delete(FlagFile);
            if (!EditorApplication.isPlaying) EditorApplication.isPlaying = true;
            SetStage(1);
            Debug.Log("[截图] 标记已接收，开始截图流程");
            return;
        }

        if (stage == 1 && elapsed > 3.5)
        {
            Capture();
            SetStage(2);
            return;
        }

        if (stage == 2 && elapsed > 1.0)
        {
            Debug.Log("[截图] 完成: " + Path.GetFullPath(OutFile));
            if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
            SetStage(0);
            return;
        }
    }

    static void Capture()
    {
        Camera cam = Camera.main;
        if (cam == null)
        {
            foreach (var c in Object.FindObjectsOfType<Camera>())
                if (c.enabled && c.gameObject.activeInHierarchy) { cam = c; break; }
        }
        if (cam == null)
        {
            Debug.LogError("[截图] 找不到相机，放弃");
            return;
        }

        var rt = new RenderTexture(W, H, 24);
        var oldTarget = cam.targetTexture;
        cam.targetTexture = rt;
        cam.Render();
        cam.targetTexture = oldTarget;

        RenderTexture.active = rt;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
        tex.Apply();
        RenderTexture.active = null;

        File.WriteAllBytes(Path.GetFullPath(OutFile), tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        Object.DestroyImmediate(rt);
        Debug.Log("[截图] 已渲染写盘: " + Path.GetFullPath(OutFile));
    }
}
