namespace STranslate.Plugin.Translate.DoubaoWeb;

public class Settings
{
    /// <summary>
    /// 豆包网页端登录态 Cookie（来自 www.doubao.com）
    /// </summary>
    public string Cookie { get; set; } = string.Empty;

    /// <summary>
    /// 豆包内置翻译引擎：1 = 豆包翻译，0 = 豆包·火山翻译，3 = 豆包·微软翻译
    /// </summary>
    public string Engine { get; set; } = DoubaoWebProtocol.EngineDoubao;

    /// <summary>
    /// 多行文本拆分策略：blank_line = 按空行分段（默认），line = 逐行拆分
    /// </summary>
    public string SplitMode { get; set; } = DoubaoWebProtocol.SplitModeBlankLine;

    /// <summary>
    /// 源语言为自动检测且服务端检测到原文与目标语种相同时，保留原文不改写
    /// </summary>
    public bool KeepOriginalOnSameLanguage { get; set; } = true;

    /// <summary>
    /// 持久化的 18 位数字设备标识（对应豆包 tea_uuid / web_id）
    /// </summary>
    public string TeaUuid { get; set; } = string.Empty;

    /// <summary>
    /// 瞬时故障（连接失败 / 超时 / 429 / 5xx / 豆包繁忙）最大重试次数
    /// </summary>
    public int? MaxRetries { get; set; } = 2;

    public int RetryDelayMilliseconds { get; set; } = 1000;
}
