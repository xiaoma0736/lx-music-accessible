namespace LXMusicAccessible.Core.MusicApi;

/// <summary>
/// 音源卡密/授权状态识别。Core 与服务层共用同一套判定，避免“同一条错误在脚本快路径算成功、
/// 在引擎路径算授权失败”的不一致。
/// </summary>
public static class ScriptLicenseDetector
{
    private static readonly string[] Markers =
    [
        "卡密", "购买", "鉴权", "授权", "激活", "续费", "充值",
        "额度已用完", "额度不足", "未开通", "已过期", "过期时间",
        "license", "vip", "未授权", "密钥格式", "key 失效", "key失效",
        "权限不足"
    ];

    /// <summary>服务端业务码是否明确表示未购买/卡密无效。</summary>
    public static bool IsLicenseFailureCode(int code) => code is 401 or 403;

    /// <summary>文案是否属于卡密/授权类提示。</summary>
    public static bool IsLicenseFailure(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return false;
        foreach (var marker in Markers)
            if (message.IndexOf(marker, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }
}
