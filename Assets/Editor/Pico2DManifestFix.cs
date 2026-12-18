using System.IO;
using System.Xml;
using UnityEditor.Android;

// 2D 模式专用：PICO SDK 的 PXR_BuildProcessor 会无条件往 AndroidManifest 注入
//   <meta-data android:name="pvr.app.type" android:value="vr"/>
// 导致 PICO 系统把我们的应用当成 VR/XR 应用启动（app_type=xr，走 PXR 合成通道 → 黑屏）。
// 本处理器在 PICO 之后运行（callbackOrder=100），把 VR 标记删掉，让应用以普通安卓 2D 应用运行。
public class Pico2DManifestFix : IPostGenerateGradleAndroidProject
{
    // PICO 的 PlatformManifestRewrite=9999、PXR_Manifest=10000，必须在它们之后跑
    public int callbackOrder { get { return 10001; } }

    public void OnPostGenerateGradleAndroidProject(string path)
    {
        string manifestPath = Path.Combine(path, "src/main/AndroidManifest.xml");
        if (!File.Exists(manifestPath)) return;

        XmlDocument doc = new XmlDocument();
        doc.Load(manifestPath);

        XmlNodeList list = doc.SelectNodes("/manifest/application/meta-data");
        bool changed = false;
        if (list != null)
        {
            foreach (XmlNode n in list)
            {
                XmlAttribute nameAttr = n.Attributes != null ? n.Attributes["android:name"] : null;
                if (nameAttr == null) continue;
                string name = nameAttr.Value;
                if (name == "pvr.app.type" || name == "use.pxr.sdk" || name == "pxr.sdk.generation")
                {
                    n.ParentNode.RemoveChild(n);
                    changed = true;
                }
            }
        }
        if (changed)
        {
            doc.Save(manifestPath);
            UnityEngine.Debug.Log("[Pico2DManifestFix] 已移除 VR 标记 (pvr.app.type 等)，应用按普通安卓 2D 应用运行");
        }
    }
}
