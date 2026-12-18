# StarlightTap · 星际打字舱

一款面向 PICO VR 头显的沉浸式太空打字游戏。玩家坐在中式雕花驾驶舱内，透过舷窗凝望程序化生成的银河星空，在限时内敲完不断出现的字母，闯过 9 个难度递进的关卡。

> PICO Space Program 2026 参赛作品

## 玩法亮点

- **9 个递进关卡**：从单字母 → 星球描述句 → 中文谜语；第 5 关起一关需连打多个英文单词，难度逐关升级。
- **沉浸式驾驶舱**：雕花舷窗、浑天仪、舵轮、推杆，程序化星空与银河，营造太空航行氛围。
- **混合现实（MR）模式**：按 `M` 键在纯虚拟星空与 MR 透视间切换。开启 VST 后驾驶舱化为半透明边框悬浮于真实房间，键盘、字母、飞碟浮现在现实画面之上。
- **手势打字**：接入 PICO 手部追踪（`PXR_HandTracking`），拇指与食指捏合即可隔空敲击虚拟按键；键盘与实体输入并存。
- **过关语音**：每关配有中文剧情台词语音（预录音频，不依赖设备语音包），串起一段趣味剧情。
- **视觉反馈**：飞碟群、字母黑洞过山车、立体迷宫关卡、按键高亮与粒子效果。

## 操作

| 操作 | 方式 |
|---|---|
| 打字 | 实体键盘 / 鼠标或手柄点击虚拟键盘 / PICO 手势捏合 |
| 切换 MR 模式 | `M` 键 |

## 技术栈

- Unity 2022.3.62f3c3
- PICO Unity SDK（`com.bytedance.pico.xr`，OpenXR 全沉浸赛道）
- C#、uGUI、程序化美术与音频

## 工程结构

| 路径 | 说明 |
|---|---|
| `Assets/Scripts/CockpitTypingGame.cs` | 主游戏逻辑：关卡、打字、UI、MR、手势、语音 |
| `Assets/Scripts/SkyArt.cs` | 行星与星空程序化美术 |
| `Assets/Scripts/ChimeSynth.cs` | 音效合成 |
| `Assets/Resources/` | 星空/行星贴图、驾驶舱相框、中文字体、过关语音 mp3 |
| `Assets/Editor/ApkBuildScript.cs` | APK 批处理构建入口 |
| `Assets/Scenes/SampleScene.unity` | 主场景 |

## 构建

在 Unity 2022.3 中打开工程，切换 Android 平台，执行 `ApkBuildScript.Build`；或使用命令行：

```
Unity.exe -batchmode -quit -projectPath <此目录> -buildTarget Android -executeMethod ApkBuildScript.Build -logFile <日志路径>
```

产物为 `Myvr_PICO.apk`。本作品使用 Unity 2022 旧版本，需手动将 Release APK 上传至 VibeLab。

## 设备要求

MR 透视与手势打字需支持手部/彩色透视的机型（PICO 4 / 4 Pro 等）。
