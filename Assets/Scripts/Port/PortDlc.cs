using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using UnityEngine;
using UnityEngine.Networking;

namespace StacklandsPort
{
    /// <summary>
    /// DLC 修复(A 方案, v0.30 起不再使用 Harmony):
    /// 原版 RuntimeSokBundle.Load 在 Android 上按 platform 分支拼出空路径, 必然失败;
    /// 原版 DLC 是否安装又只看 Steam。Harmony detour 在 IL2CPP 上会触发栈溢出(v0.23/v0.28 崩溃),
    /// 所以改成「零 patch」的数据注入: 自己把两个 DLC bundle 加载进来, 直接写进
    /// WorldManager.GameDataLoader 的公开列表, 再重跑一次它的 InitializeLoadedData。
    /// 运行时不需要改动任何原版方法的机器码。
    /// </summary>
    public static class PortDlc
    {
        const string Tag = "[PortDlc] ";
        internal static string Dlcdir => Path.Combine(Application.persistentDataPath, "dlc");

        static readonly List<AssetBundle> _keepAlive = new List<AssetBundle>();
        // v1.92: WebGL 版 DLC bundle(StreamingAssets/dlc_webgl/*)下载后整包留在内存, 用 LoadFromMemory 打开
        static readonly Dictionary<string, byte[]> _memBundles = new Dictionary<string, byte[]>();
        static bool _prepared;
        static bool _injected;
        static bool _prepareTried;
        static bool _loggedMissingLoader;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            try
            {
                PortLog.Marker("Run");
                PortLog.Write(Tag + "v0.30 DLC 走数据注入(无 Harmony)");
                var go = new GameObject("[PortDlc]");
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.AddComponent<Runner>();
            }
            catch (Exception e)
            {
                PortLog.Write(Tag + "boot failed: " + e);
            }
        }

        internal sealed class Runner : MonoBehaviour
        {
            IEnumerator Start()
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                // v1.92: WebGL 没有 File/APK/zip 路线 —— StreamingAssets/dlc_webgl/ 是 HTTP 资源, 先下载
                if (!_prepareTried)
                {
                    _prepareTried = true;
                    yield return PrepareFilesWebGL();
                }
#endif
                // 等 WorldManager 起来(它会在 Awake 里 new GameDataLoader)
                for (int i = 0; i < 600; i++)
                {
                    if (!_prepareTried)
                    {
                        _prepareTried = true;
                        try { PrepareFiles(); _prepared = true; }
                        catch (Exception e) { PortLog.Write(Tag + "PrepareFiles 失败: " + e); }
                    }

                    if (_injected) yield break;

                    WorldManager wm = null;
                    try { wm = WorldManager.instance; } catch { }
                    if (wm != null && wm.GameDataLoader != null)
                    {
                        bool ok = false;
                        try { ok = Inject(wm); }
                        catch (Exception e) { PortLog.Write(Tag + "注入失败: " + e); }
                        if (ok) { _injected = true; yield break; }
                    }
                    else if (!_loggedMissingLoader)
                    {
                        _loggedMissingLoader = true;
                        PortLog.Write(Tag + "还没拿到 WorldManager/GameDataLoader, 继续等");
                    }
                    yield return null;
                }
                PortLog.Write(Tag + "超时未注入 DLC");
            }
        }

        /// <summary>
        /// Android 上 StreamingAssets 在 APK(zip) 里, 用 ZipArchive 直接取出两个 DLC 包。
        /// </summary>
        static void PrepareFiles()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            // WebGL 走 PrepareFilesWebGL (UnityWebRequest), 这里没有可用的本地文件系统/zip
#else
            Directory.CreateDirectory(Dlcdir);
            string apk = Application.dataPath;
            try
            {
                using (var zip = ZipFile.OpenRead(apk))
                {
                    foreach (var name in new[] { "cities_dlc", "spirits_dlc" })
                    {
                        var entry = zip.GetEntry("assets/dlc/" + name);
                        if (entry == null)
                        {
                            PortLog.Write(Tag + "APK 内缺 assets/dlc/" + name);
                            continue;
                        }
                        string to = Path.Combine(Dlcdir, name);
                        long local = File.Exists(to) ? new FileInfo(to).Length : -1;
                        if (local == entry.Length)
                        {
                            PortLog.Write(Tag + "already ready " + name + " " + local);
                            continue;
                        }
                        using (var src = entry.Open())
                        using (var dst = File.Create(to))
                            src.CopyTo(dst);
                        PortLog.Write(Tag + "extracted " + name + " " + new FileInfo(to).Length + "B -> " + Dlcdir);
                    }
                }
            }
            catch (Exception e)
            {
                PortLog.Write(Tag + "APK 解包失败 " + apk + " : " + e);
            }
#endif
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        /// <summary>
        /// WebGL: 构建时 PortBuildWebGL 把 DLC 用 BuildTarget.WebGL 重打后放进 StreamingAssets/dlc_webgl/,
        /// 这里用 UnityWebRequest 拉下来放内存 (AssetBundle.LoadFromMemory)。
        /// </summary>
        static IEnumerator PrepareFilesWebGL()
        {
            int loaded = 0;
            string baseUrl = Application.streamingAssetsPath.TrimEnd('/') + "/dlc_webgl/";
            string[] names = { "cities_dlc", "spirits_dlc" };
            // v1.92: WebGL 开了 Gzip + decompressionFallback, Unity 可能给 StreamingAssets 文件追加
            // ".unityweb" / ".gz" 后缀 —— 逐个候选 URL 尝试, 并校验魔数, 避免后缀差异导致 DLC 静默失效
            string[] suffixes = { "", ".unityweb", ".gz" };
            for (int i = 0; i < names.Length; i++)
            {
                string name = names[i];
                bool got = false;
                for (int s = 0; s < suffixes.Length && !got; s++)
                {
                    string url = baseUrl + name + suffixes[s];
                    using (var req = UnityWebRequest.Get(url))
                    {
                        req.timeout = 180;
                        yield return req.SendWebRequest();
#if UNITY_2020_2_OR_NEWER
                        bool ok = req.result == UnityWebRequest.Result.Success;
#else
                        bool ok = !req.isNetworkError && !req.isHttpError;
#endif
                        if (!ok)
                        {
                            PortLog.Write(Tag + "WebGL 读 DLC 失败 " + name + suffixes[s] + " : " + req.error);
                            continue;
                        }
                        var bytes = req.downloadHandler != null ? req.downloadHandler.data : null;
                        if (bytes == null || bytes.Length < 1024)
                        {
                            PortLog.Write(Tag + "WebGL DLC 数据为空 " + name + suffixes[s] + " len=" + (bytes == null ? -1 : bytes.Length));
                            continue;
                        }
                        bytes = NormalizeBundleBytes(bytes, name, suffixes[s]);
                        if (bytes == null) continue;
                        _memBundles[name] = bytes;
                        loaded++;
                        got = true;
                        PortLog.Write(Tag + "WebGL DLC 已下载 " + name + " " + bytes.Length + "B url=" + url);
                    }
                }
                if (!got) PortLog.Write(Tag + "WebGL DLC 全部候选均失败: " + name);
            }
            _prepared = loaded > 0;
            PortLog.Write(Tag + "WebGL DLC 准备完成 loaded=" + loaded + "/" + names.Length);
        }

        /// <summary>把下载到的字节规整为 AssetBundle 原始字节: 已是 UnityFS 直接用; gzip 则解压; 其它返回 null。</summary>
        static byte[] NormalizeBundleBytes(byte[] bytes, string name, string suffix)
        {
            if (IsUnityFs(bytes)) return bytes;
            if (bytes.Length > 2 && bytes[0] == 0x1f && bytes[1] == 0x8b)
            {
                try
                {
                    using (var input = new MemoryStream(bytes))
                    using (var gz = new GZipStream(input, CompressionMode.Decompress))
                    using (var output = new MemoryStream())
                    {
                        gz.CopyTo(output);
                        var raw = output.ToArray();
                        if (IsUnityFs(raw)) return raw;
                        PortLog.Write(Tag + "WebGL DLC 解压后仍非 UnityFS " + name + suffix + " len=" + raw.Length);
                        return null;
                    }
                }
                catch (Exception e)
                {
                    PortLog.Write(Tag + "WebGL DLC gzip 解压失败 " + name + suffix + " : " + e.Message);
                    return null;
                }
            }
            PortLog.Write(Tag + "WebGL DLC 魔数不符 " + name + suffix + " 前8字节=" +
                          BitConverter.ToString(bytes, 0, Math.Min(8, bytes.Length)));
            return null;
        }

        static bool IsUnityFs(byte[] b)
        {
            // "UnityFS\0"
            return b != null && b.Length >= 8 &&
                   b[0] == (byte)'U' && b[1] == (byte)'n' && b[2] == (byte)'i' && b[3] == (byte)'t' &&
                   b[4] == (byte)'y' && b[5] == (byte)'F' && b[6] == (byte)'S';
        }
#endif

        static bool Inject(WorldManager wm)
        {
            var loader = wm.GameDataLoader;
            if (loader == null) return false;
            if (loader.SpiritDlcLoaded && loader.CitiesDlcLoaded)
            {
                PortLog.Write(Tag + "原版已自行加载 DLC, 不需要注入");
                return true;
            }
            if (!_prepared)
            {
                PortLog.Write(Tag + "bundle 还没准备好");
                return false;
            }

            int spiritsCards = LoadInto(loader, "spirits_dlc", CardUpdateType.Spirit);
            int citiesCards = LoadInto(loader, "cities_dlc", CardUpdateType.Cities);
            if (spiritsCards < 0 && citiesCards < 0)
            {
                PortLog.Write(Tag + "两个 DLC 包都没加载成功, 本次不注入");
                return false;
            }

            if (spiritsCards >= 0)
            {
                loader.SpiritDlcLoaded = true;
                PortLog.Write(Tag + "SpiritDlcLoaded=true cards=" + spiritsCards);
            }
            if (citiesCards >= 0)
            {
                loader.CitiesDlcLoaded = true;
                PortLog.Write(Tag + "CitiesDlcLoaded=true cards=" + citiesCards);
            }

            try
            {
                // v0.38: 之前直接重跑 InitializeLoadedData 会把「已经在字典里的基础卡」再注册一遍,
                // 刷出 2202 条 Duplicate card id 并且字典里出现两份(性能/查找都受害)。
                // 先把名字带 card 的字典清空, 让这次重跑从零重建(基础卡只从列表来一次)。
                ClearCardContainers(loader);
                var mi = typeof(GameDataLoader).GetMethod("InitializeLoadedData",
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (mi == null) PortLog.Write(Tag + "InitializeLoadedData 没找到, 只做列表追加");
                else { mi.Invoke(loader, null); PortLog.Write(Tag + "InitializeLoadedData 重跑完成"); }
            }
            catch (Exception e)
            {
                PortLog.Write(Tag + "InitializeLoadedData 重跑失败: " + e);
            }
            return true;
        }


        static readonly string[] IdCandidates = { "CardId", "cardId", "Id", "id" };

        /// <summary>
        /// v0.35: 反编译出的 CardData 桩没有 CardId 属性(运行时才有), 用反射取 id;
        /// 取不到就退回 prefab 名, 至少不会重复插入同名卡。
        /// </summary>
        static string CardIdOf(CardData cd)
        {
            try
            {
                var t = cd.GetType();
                for (int i = 0; i < IdCandidates.Length; i++)
                {
                    var pi = t.GetProperty(IdCandidates[i],
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (pi != null && pi.GetValue(cd, null) is string sp && !string.IsNullOrEmpty(sp)) return sp;
                    var fi = t.GetField(IdCandidates[i],
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (fi != null && fi.GetValue(cd) is string sf && !string.IsNullOrEmpty(sf)) return sf;
                }
            }
            catch { }
            return cd.gameObject.name;
        }


        /// <summary>
        /// 只清名字里含 card 的字典/集合, 不确定的容器一律不动。
        /// </summary>
        static void ClearCardContainers(GameDataLoader loader)
        {
            try
            {
                var t = loader.GetType();
                var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                foreach (var f in t.GetFields(flags))
                {
                    if (!f.Name.ToLowerInvariant().Contains("card")) continue;
                    object v = null;
                    try { v = f.GetValue(loader); } catch { continue; }
                    if (v is System.Collections.IDictionary dict)
                    {
                        int before = dict.Count;
                        dict.Clear();
                        PortLog.Write(Tag + "cleared dict " + f.Name + " (" + before + " -> 0)");
                    }
                    else if (v is System.Collections.IList list && f.Name.ToLowerInvariant().Contains("prefab"))
                    {
                        // prefab 列表不清: 里面是我们刚追加的 DLC 卡 + 基础卡, 清掉就没卡了
                        continue;
                    }
                }
            }
            catch (Exception e) { PortLog.Write(Tag + "清容器失败: " + e.Message); }
        }

        static int LoadInto(GameDataLoader loader, string name, CardUpdateType type)
        {
            AssetBundle bundle = null;
#if UNITY_WEBGL && !UNITY_EDITOR
            byte[] mem;
            if (!_memBundles.TryGetValue(name, out mem) || mem == null || mem.Length == 0)
            {
                PortLog.Write(Tag + "缺内存 DLC bundle " + name);
                return -1;
            }
            try { bundle = AssetBundle.LoadFromMemory(mem); }
            catch (Exception e) { PortLog.Write(Tag + "LoadFromMemory 抛错 " + name + " : " + e); }
            if (bundle == null)
            {
                PortLog.Write(Tag + "bundle 打不开(memory) " + name);
                return -1;
            }
#else
            string path = Path.Combine(Dlcdir, name);
            if (!File.Exists(path))
            {
                PortLog.Write(Tag + "缺 bundle " + path);
                return -1;
            }
            try { bundle = AssetBundle.LoadFromFile(path); }
            catch (Exception e) { PortLog.Write(Tag + "LoadFromFile 抛错 " + name + " : " + e); }
            if (bundle == null)
            {
                PortLog.Write(Tag + "bundle 打不开 " + path);
                return -1;
            }
#endif
            _keepAlive.Add(bundle);

            var gos = bundle.LoadAllAssets<GameObject>();
            int cards = 0, skipped = 0;
            var existing = new HashSet<string>();
            for (int i = 0; i < loader.CardDataPrefabs.Count; i++)
            {
                var c = loader.CardDataPrefabs[i];
                if (c != null) existing.Add(CardIdOf(c));
            }
            for (int i = 0; i < gos.Length; i++)
            {
                var cd = gos[i] != null ? gos[i].GetComponent<CardData>() : null;
                if (cd == null) continue;
                // v0.34: 原版 GameDataLoader 里已有同名卡(存档/基础包/重复注入)时不再插第二份,
                // 否则会刷 "Duplicate card id" 并让同一 id 出现两个 prefab。
                // 同一个 CardId 会有 Blueprint_X / Structure_X 两个不同 prefab 名, 必须按 id 去重
                if (!existing.Add(CardIdOf(cd))) { skipped++; continue; }
                cd.CardUpdateType = type;
                loader.CardDataPrefabs.Add(cd);
                cards++;
            }
            loader.SetCardBags.AddRange(bundle.LoadAllAssets<SetCardBagData>());
            loader.BoosterpackDatas.AddRange(bundle.LoadAllAssets<BoosterpackData>());
            PortLog.Write(Tag + "loaded " + name + " go=" + gos.Length + " cards=" + cards + " skipped_dup=" + skipped);
            return cards;
        }
    }
}
