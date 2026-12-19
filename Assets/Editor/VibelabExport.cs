using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class VibelabExport
{
    /// <summary>
    /// 导出 Android Gradle 工程到 D:/vibelab-export/StarlightTap（不在 Unity 工程内）
    /// Android 目标 + locationPathName 为目录 → Unity 导出 Gradle 工程
    /// 用法: Unity.exe -batchmode -quit -projectPath ... -executeMethod VibelabExport.Run
    /// </summary>
    public static void Run()
    {
        // 确保只有 arm64 + IL2CPP（官方要求）
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;

        // Android 图形 API 只留 OpenGLES3（D3D11 是 Windows 专用，会导致导出失败）
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { UnityEngine.Rendering.GraphicsDeviceType.OpenGLES3 });

        // 显式注册本机 JDK/SDK/NDK（模块未完整注册时手动指定）
        string player = @"D:\15.7.4\Editor\Data\PlaybackEngines\AndroidPlayer";
        if (System.IO.Directory.Exists(player + @"\SDK"))
        {
            EditorPrefs.SetString("AndroidSdkRoot", player + @"\SDK");
            EditorPrefs.SetString("AndroidSdkPath", player + @"\SDK");
            EditorPrefs.SetString("AndroidSdkRootDir", player + @"\SDK");
            Debug.Log("[VibelabExport] SDK 注册: " + player + @"\SDK");
        }
        // 反射强制设置 AndroidExternalToolsSettings 静态属性（检测器真正读取的地方）
        try
        {
            var dll = player + @"\UnityEditor.Android.Extensions.dll";
            if (System.IO.File.Exists(dll))
            {
                var asm = System.Reflection.Assembly.LoadFrom(dll);
                var t = asm.GetType("UnityEditor.Android.Extensions.AndroidExternalToolsSettings");
                if (t != null)
                {
                    if (System.IO.Directory.Exists(player + @"\OpenJDK")) t.GetProperty("jdkRootPath")?.SetValue(null, player + @"\OpenJDK");
                    if (System.IO.Directory.Exists(player + @"\SDK")) t.GetProperty("sdkRootPath")?.SetValue(null, player + @"\SDK");
                    if (System.IO.Directory.Exists(player + @"\NDK")) t.GetProperty("ndkRootPath")?.SetValue(null, player + @"\NDK");
                    if (System.IO.Directory.Exists(player + @"\NDK")) t.GetProperty("ndkRootPath")?.SetValue(null, player + @"\NDK");
                    Debug.Log("[VibelabExport] 静态属性已设置");
                }
                else Debug.LogWarning("[VibelabExport] 类型未找到");
            }
        }
        catch (System.Exception e) { Debug.LogWarning("[VibelabExport] 反射失败: " + e.Message); }
        if (System.IO.Directory.Exists(player + @"\OpenJDK"))
        {
            EditorPrefs.SetString("JdkOverride", player + @"\OpenJDK");
            Debug.Log("[VibelabExport] JDK 注册: " + player + @"\OpenJDK");
        }

        string exportPath = @"D:\vibelab-export\StarlightTap";
        // Unity 6 要求目标路径不存在（它自己创建目录并导出 Gradle 工程）
        if (System.IO.Directory.Exists(exportPath))
        {
            Debug.Log("[VibelabExport] 清空旧导出目录: " + exportPath);
            System.IO.Directory.Delete(exportPath, true);
        }
        else if (System.IO.File.Exists(exportPath))
        {
            Debug.Log("[VibelabExport] 删除旧 APK 文件: " + exportPath);
            System.IO.File.Delete(exportPath);
        }

        // Export Project 由 Unity GUI 的 Build Settings 勾选框控制（无头 API 在 Unity 6 已变更）

        var options = new BuildPlayerOptions
        {
            scenes = GetEnabledScenes(),
            locationPathName = exportPath,
            target = BuildTarget.Android,
            options = BuildOptions.None
        };

        var report = BuildPipeline.BuildPlayer(options);
        if (report.summary.result == BuildResult.Succeeded)
            Debug.Log("[VibelabExport] 导出成功: " + exportPath);
        else
            Debug.LogError("[VibelabExport] 导出失败: " + report.summary.result + " " + report.summary.totalErrors + " errors");

        EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
    }

    static string[] GetEnabledScenes()
    {
        var scenes = new System.Collections.Generic.List<string>();
        foreach (var s in EditorBuildSettings.scenes)
            if (s.enabled && System.IO.File.Exists(s.path))
                scenes.Add(s.path);
        return scenes.ToArray();
    }
}
