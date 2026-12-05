// PortFrameDump.cs — 直接把"真机这一帧的画面"存成 PNG，并附每张卡的状态表
//
// 为什么需要它: 之前所有判断都建立在"自己造一张 RT 再用 5x5 采样点读数"上,
// 采样一旦落在卡沿外就会得出"卡没画"的错误结论(v1.59→v1.60 就踩过)。
// 这里不做任何采样推断, 只把相机真实渲染的那一帧读回来存盘, 同时在**同一帧**
// 打出每张卡的 Visuals 开关 / renderer.enabled / 材质槽 / 颜色 / 屏幕坐标,
// 让"看起来没渲染"这件事可以直接对着像素和状态定案。
//
// 产物: <persistentDataPath>/dump_00.png .. dump_07.png (最近 8 帧, 自动轮转)
//       <persistentDataPath>/stacklands_port.log 里的 [FrameDump] 段
#if UNITY_EDITOR || UNITY_ANDROID
using System.Collections;
using System.IO;
using UnityEngine;
using StacklandsPort;

public class PortFrameDump : MonoBehaviour
{
    const int Keep = 8;
    static PortFrameDump _inst;
    int _slot;
    RenderTexture _rt;
    Texture2D _tex;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (_inst != null) return;
        // v1.67: 卡渲染缺陷已定位并修复, 取证用的抓帧默认关闭(每 6s 读回半分辨率全屏, 有实打实的开销)。
        // 需要取证时在 persistentDataPath 放一个空文件 port_dump_on, 下次启动即开。
        if (!File.Exists(Path.Combine(Application.persistentDataPath, "port_dump_on"))) return;
        var go = new GameObject("PortFrameDump");
        DontDestroyOnLoad(go);
        _inst = go.AddComponent<PortFrameDump>();
    }

    IEnumerator Start()
    {
        CardUvHook.Track = true;      // v1.68: 只有开抓帧时才统计 OnWillRenderObject 次数
        yield return new WaitForSecondsRealtime(12f);
        while (true)
        {
            yield return new WaitForSecondsRealtime(6f);
            yield return StartCoroutine(Grab());
        }
    }

    IEnumerator Grab()
    {
        var wm = WorldManager.instance;
        if (wm == null || wm.AllCards == null || wm.AllCards.Count == 0) yield break;
        var cam = Camera.main;
        if (cam == null) yield break;

        yield return new WaitForEndOfFrame();

        int w = Mathf.Max(2, Screen.width / 2), h = Mathf.Max(2, Screen.height / 2);
        if (_rt == null || _rt.width != w || _rt.height != h)
        {
            if (_rt != null) { _rt.Release(); Destroy(_rt); }
            _rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            _rt.Create();
        }
        if (_tex == null || _tex.width != w || _tex.height != h)
            _tex = new Texture2D(w, h, TextureFormat.RGBA32, false);

        var old = cam.targetTexture;
        try
        {
            cam.targetTexture = _rt;
            cam.Render();
        }
        catch (System.Exception e) { PortLog.Write("[FrameDump] Render 异常 " + e.GetType().Name + " " + e.Message); }
        finally { cam.targetTexture = old; }

        var prev = RenderTexture.active;
        RenderTexture.active = _rt;
        _tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        _tex.Apply();
        RenderTexture.active = prev;

        byte[] png = _tex.EncodeToPNG();
        string dir = Application.persistentDataPath;
        string path = Path.Combine(dir, "dump_" + _slot.ToString("D2") + ".png");
        File.WriteAllBytes(path, png);
        _slot = (_slot + 1) % Keep;

        // ---- 同一帧的卡状态表 ----
        var cards = wm.AllCards;
        PortLog.Write("[FrameDump] slot=" + path.Substring(path.Length - 11) + " " + w + "x" + h +
                      " cards=" + cards.Count + " cam=" + cam.pixelWidth + "x" + cam.pixelHeight +
                      " playing=" + (wm.PhysicsTimeScale > 0f));
        for (int i = 0; i < cards.Count; i++)
        {
            var c = cards[i];
            if (c == null) continue;
            string mats = "";
            var cr = c.CardRenderer;
            if (cr != null && cr.sharedMaterials != null)
            {
                var ms = cr.sharedMaterials;
                for (int k = 0; k < ms.Length && k < 4; k++)
                    mats += k + ":" + (ms[k] == null ? "null" : (ms[k].shader == null ? "shader-null" : ms[k].shader.name)) + " ";
            }
            var pb = new MaterialPropertyBlock();
            string col = "";
            if (cr != null)
            {
                cr.GetPropertyBlock(pb, 2);
                var cc = pb.GetVector("_Color");
                col = "C2=" + Mathf.RoundToInt(cc.x * 255) + "," + Mathf.RoundToInt(cc.y * 255) + "," + Mathf.RoundToInt(cc.z * 255) +
                      " a=" + cc.w.ToString("F2") + " dmg=" + pb.GetFloat("_Damaged").ToString("F2");
            }
            Vector3 sp = cam.WorldToScreenPoint(c.transform.position);
            var planes = GeometryUtility.CalculateFrustumPlanes(cam);
            bool inF = cr != null && GeometryUtility.TestPlanesAABB(planes, cr.bounds);
            string bnd = cr == null ? "-" : (cr.bounds.size.x.ToString("F2") + "x" + cr.bounds.size.y.ToString("F2") + "x" + cr.bounds.size.z.ToString("F2"));
            Vector3 ls3 = cr == null ? Vector3.zero : cr.transform.lossyScale;
            string lsc = ls3.x.ToString("F3") + "," + ls3.y.ToString("F3") + "," + ls3.z.ToString("F3");
            var e = c.transform.eulerAngles;
            string eul = e.x.ToString("F1") + "," + e.y.ToString("F1") + "," + e.z.ToString("F1");
            var rls = c.transform.lossyScale;
            string rsc = rls.x.ToString("F2") + "," + rls.y.ToString("F2") + "," + rls.z.ToString("F2");
            string vis = "-";
            if (c.Visuals != null)
            {
                var vs = c.Visuals.localScale; var ve = c.Visuals.localEulerAngles;
                vis = "visLs=" + vs.x.ToString("F3") + "," + vs.y.ToString("F3") + "," + vs.z.ToString("F3") +
                      " visRot=" + ve.x.ToString("F1") + "," + ve.y.ToString("F1") + "," + ve.z.ToString("F1") +
                      " visAct=" + c.Visuals.gameObject.activeInHierarchy;
            }
            PortLog.Write("[FrameDump] 卡" + i + " " + (c.CardData != null ? c.CardData.Name : "?") +
                          " pos=" + c.transform.position.x.ToString("F2") + "," + c.transform.position.y.ToString("F3") + "," + c.transform.position.z.ToString("F2") +
                          " scl=" + c.transform.localScale.x.ToString("F2") +
                          " vis=" + (c.Visuals != null && c.Visuals.gameObject.activeSelf) +
                          " rdr=" + (cr != null && cr.enabled) +
                          " pst=" + (c.Parent != null ? c.Parent.CardData.Name : "-") +
                          " wrk=" + c.IsWorking + " eq=" + c.IsEquipped + " inv=" + c.ShowInventory +
                          " scr=" + Mathf.RoundToInt(sp.x) + "," + Mathf.RoundToInt(sp.y) +
                          " view=" + sp.z.ToString("F2") + " isvis=" + (cr != null && cr.isVisible) +
                          " inF=" + inF + " wr=" + CardUvHook.CallsOf(c.GetInstanceID()) +
                          " bnd=" + bnd + " lsc=" + lsc + " eul=" + eul + " rsc=" + rsc + " " + vis +
                          " | " + mats + "| " + col);
        }
        CardUvHook.ResetCalls();
    }
}
#endif
