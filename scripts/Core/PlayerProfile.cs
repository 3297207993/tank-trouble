namespace TankTrouble;

/// <summary>
/// 本机玩家的名字。原项目放在 ClientViewManager.clientName 静态字段里：
/// 客户端在加入界面填写，房主没填时使用当前语言下的默认名（“房主 / Host”）。
/// </summary>
public static class PlayerProfile
{
    /// <summary>玩家填写的名字；为空时由 <see cref="EffectiveName"/> 回退到本地化的默认房主名。</summary>
    public static string ClientName { get; set; } = string.Empty;

    /// <summary>实际显示和上报给服务器的名字（已截断到 64 字节 UTF-8）。</summary>
    public static string EffectiveName
    {
        get
        {
            string name = string.IsNullOrWhiteSpace(ClientName)
                ? Localization.Get("player.defaultHostName")
                : ClientName.Trim();
            return TextUtil.ClampName(name);
        }
    }
}
