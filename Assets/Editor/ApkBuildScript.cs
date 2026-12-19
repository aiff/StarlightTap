using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using System.IO;
using System;

// PICO 真机 APK 一键打包脚本。
// 命令行：Unity.exe -batchmode -quit -projectPath <proj> -buildTarget Android -executeMethod ApkBuildScript.Build
// 编辑器：放触发文件 build_apk_trigger.txt（经 PicoPlayCapture 轮询，见下方 BuildFromTrigger）。
public static class ApkBuildScript
{
    // 工程根目录（自动取当前工程，不再写死旧路径）
    static string WorkRoot { get { return Path.GetDirectoryName(Application.dataPath).Replace('\\', '/'); } }
    static string LogPath { get { return WorkRoot + "/.workbuddy/apk_build_log.txt"; } }
    static string ApkPath { get { return WorkRoot + "/Myvr_PICO.apk"; } }
    const string Scene = "Assets/Scenes/SampleScene.unity";

    static StreamWriter _log;

    static void L(string s)
    {
        try
        {
            if (_log == null)
            {
                string dir = Path.GetDirectoryName(LogPath);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                _log = new StreamWriter(LogPath, false, System.Text.Encoding.UTF8);
            }
            _log.WriteLine(DateTime.Now.ToString("HH:mm:ss") + " " + s);
            _log.Flush();
        }
        catch { }
        Debug.Log("[APK构建] " + s);
    }

    static void CloseLog()
    {
        if (_log != null) { _log.Flush(); _log.Close(); _log = null; }
    }

    // 供命令行 -executeMethod 调用
    public static void Build()
    {
        try { BuildInternal(); }
        catch (Exception e) { L("EXCEPTION: " + e); }
        finally { CloseLog(); }
    }

    // 供编辑器触发文件调用（不 CloseLog，避免与轮询冲突）
    public static void BuildFromTrigger()
    {
        try { BuildInternal(); }
        catch (Exception e) { L("EXCEPTION: " + e); }
        finally { CloseLog(); }
    }

    // 把 Assets/Shaders 下的自定义着色器全部写入 ProjectSettings/GraphicsSettings 的 Always Included Shaders。
    // 原因：这些着色器只在运行时用 Shader.Find 查找、没有任何材质资源引用它们，
    // Unity 打包时会把它们当"未使用"剥离，导致 APK 里找不到 → 星空天空盒不生效、黑洞材质退化。
    static void EnsureCustomShadersIncluded()
    {
        try
        {
            var objs = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            if (objs == null || objs.Length == 0) { L("【警告】未能加载 GraphicsSettings.asset，跳过 Always Included 处理"); return; }
            var so = new SerializedObject(objs[0]);
            var arr = so.FindProperty("m_AlwaysIncludedShaders");
            if (arr == null || !arr.isArray) { L("【警告】找不到 m_AlwaysIncludedShaders 属性"); return; }

            int added = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Shader", new[] { "Assets/Shaders", "Assets/Resources/Shaders" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                Shader sh = AssetDatabase.LoadAssetAtPath<Shader>(path);
                if (sh == null) continue;
                bool found = false;
                for (int i = 0; i < arr.arraySize; i++)
                    if (arr.GetArrayElementAtIndex(i).objectReferenceValue == sh) { found = true; break; }
                if (!found)
                {
                    arr.InsertArrayElementAtIndex(arr.arraySize);
                    arr.GetArrayElementAtIndex(arr.arraySize - 1).objectReferenceValue = sh;
                    L("加入 Always Included Shaders: " + sh.name + " (" + path + ")");
                    added++;
                }
            }
            if (added > 0)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssets();
                L("Always Included Shaders 新增 " + added + " 个，总计 " + arr.arraySize + " 个");
            }
            else L("Always Included Shaders 已包含全部自定义着色器（共 " + arr.arraySize + " 个）");
        }
        catch (Exception e)
        {
            L("【警告】EnsureCustomShadersIncluded 异常: " + e.Message);
        }
    }

    static void BuildInternal()
    {
        L("========== 开始 APK 打包 ==========");

        // 0) Android 构建支持自检
        string ap = EditorApplication.applicationPath;
        string edData = Path.Combine(Path.GetDirectoryName(ap), "Data");
        string androidPlayer = Path.Combine(edData, "PlaybackEngines/AndroidPlayer");
        bool hasAndroid = Directory.Exists(androidPlayer);
        L("编辑器路径: " + ap);
        L("Android 构建模块: " + (hasAndroid ? "已安装 (" + androidPlayer + ")" : "【缺失】" + androidPlayer));
        if (!hasAndroid)
        {
            L("结果=失败：未安装 Android Build Support，无法打包。请先安装该模块。");
            return;
        }

        // 0b) NDK/JDK 路径：用 Unity 官方 API 设置 NDK 路径（junction 实体在 C 盘，默认路径在 D 盘）
        string ndkDir = Path.Combine(androidPlayer, "NDK");
        L("NDK 目录(junction): " + (File.Exists(Path.Combine(ndkDir, "ndk-build.cmd")) ? "OK " + ndkDir : "【无效】" + ndkDir));
        // 第一次打包曾遗留错误的 EditorPrefs（AndroidNdkRoot_IsInstalledWithUnity=false + 自定义路径），清掉
        EditorPrefs.DeleteKey("AndroidNdkRoot");
        EditorPrefs.DeleteKey("AndroidNdkRoot_IsInstalledWithUnity");
        // 用反射设置 Unity 2022.3 的 NDK 根路径 API（避免编译期强依赖）
        try
        {
            var t = System.Type.GetType("UnityEditor.Android.AndroidExternalToolsSettings, UnityEditor.Android.Extensions");
            if (t == null) t = System.Type.GetType("UnityEditor.Android.AndroidExternalToolsSettings, UnityEditor");
            if (t != null)
            {
                var p = t.GetProperty("ndkRootPath", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                var pAuto = t.GetProperty("useNdkInstalledWithUnity", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                L("找到 AndroidExternalToolsSettings: " + t.FullName + " ndkRootPath=" + (p != null));
                if (pAuto != null) pAuto.SetValue(null, false, null);
                if (p != null) { p.SetValue(null, ndkDir, null); L("已设 ndkRootPath=" + ndkDir); }
            }
            else L("未找到 AndroidExternalToolsSettings 类型");
        }
        catch (System.Exception e) { L("设置 NDK API 异常: " + e.Message); }
        string builtinJdk = Path.Combine(androidPlayer, "OpenJDK");
        L("JDK: " + (Directory.Exists(builtinJdk) ? "OK " + builtinJdk : "【缺失】"));

        // 1) 配置 PlayerSettings
        PlayerSettings.companyName = "MyVR";
        PlayerSettings.productName = "Myvr";
        PlayerSettings.bundleVersion = "0.1";
        PlayerSettings.Android.bundleVersionCode = 1;
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.myvr.cockpit");
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
        // Unity 6 / PICO VibeLab 要求 targetSdk 为 35 或 36（Unity 6000.x 默认导出 36）。
        // 用 Auto 让编辑器按自带 SDK 选最高版本，避免在 Unity 6 上被降到 33。
        PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
        // PICO SDK 强制要求 IL2CPP + ARM64（Mono 会被 PXR 验证拒绝）
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;   // PICO 为 ARM64
        // 降低 IL2CPP 编译期内存/代码量，规避 clang++ OOM（小代码生成 + 高剥离）
        PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.Android, Il2CppCodeGeneration.OptimizeSize);
        PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android, ManagedStrippingLevel.High);
        PlayerSettings.Android.useCustomKeystore = false;                          // 用默认 debug 签名，可直接装真机
        PlayerSettings.defaultScreenWidth = 1920;
        PlayerSettings.defaultScreenHeight = 1080;
        // 画面/UI 都是按 1920x1080 横屏设计的；不锁横屏时模拟器的 2D 面板按竖屏给窗口，
        // 竖屏下水平视野被砍一半、UI 被挤成一团，和 Unity Play 横屏效果完全不一样。
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
        // 关键修复：Vulkan 在很多手机/模拟器上有驱动 bug，会导致整个画面黑屏。
        // 强制用 OpenGL ES 3（兼容性最好），确保任何设备都能渲染出画面。
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
        L("已配置: 包名=com.myvr.cockpit 版本=0.1(1) ARM64 MinSDK29 TargetSDK=Auto(Unity6默认36) OpenGLES3 debug签名");

        // 2) 构建场景列表（当前场景列表为空，必须补上主场景）
        if (!File.Exists(Path.Combine(Directory.GetCurrentDirectory(), Scene)))
        {
            L("警告: 找不到场景文件 " + Scene + "，尝试用当前打开场景");
        }
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Scene, true) };
        L("构建场景: " + Scene);

        // 3) 确认 XR 启动开启（真机必须）
        L("XR 设置: Android build target 的 Initialize XR on Startup 应保持开启（真机需要）");

        // 4) 切换平台（若命令行未指定 -buildTarget Android）
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
        {
            L("切换构建目标: " + EditorUserBuildSettings.activeBuildTarget + " -> Android（可能耗时数分钟）");
            bool ok = EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            L("切换结果: " + ok);
        }
        else L("当前已是 Android 构建目标");

        // 4.5) 自定义着色器必须加进 Always Included Shaders，否则会在打包时被剥离：
        //      运行时 Shader.Find("Custom/StarrySkybox") 返回 null → 真机天空盒丢失（黑屏背景）；
        //      Shader.Find("Custom/GaussianGlassSphere") 返回 null → 黑洞退回纯黑平面材质。
        EnsureCustomShadersIncluded();

        // 5) 执行构建
        if (File.Exists(ApkPath)) File.Delete(ApkPath);
        var options = new BuildPlayerOptions
        {
            scenes = new[] { Scene },
            locationPathName = ApkPath,
            target = BuildTarget.Android,
            options = BuildOptions.None
        };
        L("开始 BuildPipeline.BuildPlayer -> " + ApkPath);
        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary sum = report.summary;
        L("构建结果: " + sum.result + " | 耗时=" + sum.totalTime + " | 大小=" + (sum.totalSize / 1024 / 1024) + "MB" + " | 错误=" + sum.totalErrors + " 警告=" + sum.totalWarnings);
        if (sum.result == BuildResult.Succeeded && File.Exists(ApkPath))
        {
            var fi = new FileInfo(ApkPath);
            L("成功: APK 已生成 " + ApkPath + " (" + (fi.Length / 1024 / 1024) + "MB)");
        }
        else
        {
            L("结果=失败：见上方错误或 Unity Editor.log");
        }
        L("========== 打包结束 ==========");
    }
}
