// PortVersion.cs — 移植版本号唯一来源 (Android 与 WebGL 两个构建脚本共用)
// 改动释放时只改这里; PortBuild(Android) 的 "1.92" / PortBuildWebGL 的 WebGL 产物版本都取它。
#if UNITY_EDITOR
public static class PortVersion
{
    public const string Name = "1.92";
}
#endif
