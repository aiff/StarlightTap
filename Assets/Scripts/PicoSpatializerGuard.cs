using UnityEngine;

// PICO 空间音频守卫：场景里 SDK 自带的 3D 音效演示（Context + 空间化包装 + 播放
// ambisonic 片段的 AudioSource）在非安卓平台会 DllNotFoundException（PicoSpatializer.dll
// 只存在于安卓包）并伴随 ambisonic decoder 警告。场景 YAML 已将这四个组件 m_Enabled: 0，
// 编辑器零异常；安卓构建时本守卫在 AfterSceneLoad 重新启用，保证包内功能完整。
public static class PicoSpatializerGuard
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void SyncSpatializerState()
    {
        if (Application.platform == RuntimePlatform.Android)
        {
            var ctx = Object.FindObjectOfType<PXR_Audio_Spatializer_Context>();
            if (ctx != null) ctx.enabled = true;

            var listener = Object.FindObjectOfType<PXR_Audio_Spatializer_AudioListener>();
            if (listener != null) listener.enabled = true;

            // 重新启用被空间化包装的 AudioSource（场景 YAML 里禁用了，避免编辑器异常）
            foreach (var src in Object.FindObjectsByType<PXR_Audio_Spatializer_AudioSource>(
                         FindObjectsSortMode.None))
            {
                src.enabled = true;
                if (src.TryGetComponent<AudioSource>(out var audio) && !audio.enabled)
                    audio.enabled = true;
            }
            Debug.Log("[守卫] 安卓平台：已重新启用 PICO 空间音频组件");
            return;
        }

        // 非安卓：防御性禁用运行时可能被动态添加的空间化组件
        var comp = Object.FindObjectOfType<PXR_Audio_Spatializer_Context>();
        if (comp != null && comp.enabled)
        {
            comp.enabled = false;
            Debug.Log("[守卫] 已禁用 PICO 空间音频上下文（当前平台无 PicoSpatializer.dll）");
        }

        // 隐藏 SDK 自带的 3D 音效演示球：一个默认白材质的球，正好悬在 XR 相机正前方 1m，
        // 在 Game 视图里就是屏幕正中间那个纯白实心圆（不是黑洞，也不是光子环）。
        foreach (var sphere in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
        {
            if (sphere != null && sphere.gameObject.name == "SoundSphere")
            {
                sphere.gameObject.SetActive(false);
                Debug.Log("[守卫] 已隐藏 SDK 演示球 SoundSphere（屏幕中央的白色圆球）");
            }
        }

        // 重新启用 TrackedPoseDriver（场景 YAML 里禁用了，编辑器里它会用无设备的 XR 输入
        // 每帧重置相机姿态，覆盖鼠标视角旋转；真机需要它做头显追踪）
        if (Application.platform == RuntimePlatform.Android)
        {
            var tpd = Object.FindObjectOfType<UnityEngine.InputSystem.XR.TrackedPoseDriver>();
            if (tpd != null && !tpd.enabled) { tpd.enabled = true; Debug.Log("[守卫] 安卓：已启用 TrackedPoseDriver"); }
        }
        return;
    }
}
