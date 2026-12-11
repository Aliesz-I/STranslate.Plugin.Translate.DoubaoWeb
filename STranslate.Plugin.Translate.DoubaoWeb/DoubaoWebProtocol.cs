using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace STranslate.Plugin.Translate.DoubaoWeb;

internal enum DoubaoErrorKind
{
    Auth,
    RateLimit,
    Rejected,
    InvalidResponse
}

internal sealed class DoubaoApiException : Exception
{
    public DoubaoApiException(
        DoubaoErrorKind kind,
        string message,
        string? errorCode = null,
        bool requiresRelaunch = false,
        Exception? innerException = null)
        : base(message, innerException)
    {
        Kind = kind;
        ErrorCode = errorCode;
        RequiresRelaunch = requiresRelaunch;
    }

    public DoubaoErrorKind Kind { get; }

    public string? ErrorCode { get; }

    public bool RequiresRelaunch { get; }
}

internal sealed record TextSegmentation(
    IReadOnlyList<string> Tokens,
    IReadOnlyList<int> TranslatableTokenIndices)
{
    public IReadOnlyList<string> Segments =>
        TranslatableTokenIndices.Select(i => Tokens[i]).ToList();

    public string Reassemble(IReadOnlyList<string?> translations)
    {
        if (TranslatableTokenIndices.Count == 0)
            return string.Concat(Tokens);

        var sb = new StringBuilder();
        var segPos = 0;

        for (var i = 0; i < Tokens.Count; i++)
        {
            if (segPos < TranslatableTokenIndices.Count && TranslatableTokenIndices[segPos] == i)
            {
                var translated = segPos < translations.Count ? translations[segPos] : null;
                if (translated is not null)
                    sb.Append(translated);
                segPos++;
            }
            else
            {
                // 流式未全部完成前，避免末尾多出孤立空行；但已产出分段之间的分隔符完整保留
                var hasCompletedBefore = segPos > 0 && HasAnyCompletedBefore(translations, segPos);
                var hasCompletedAfter = segPos < TranslatableTokenIndices.Count && HasAnyCompletedFrom(translations, segPos);
                var isLeading = segPos == 0 && HasAnyCompletedFrom(translations, 0);
                var isTrailing = segPos == TranslatableTokenIndices.Count && AllCompleted(translations, TranslatableTokenIndices.Count);

                if (isLeading || isTrailing || (hasCompletedBefore && hasCompletedAfter))
                    sb.Append(Tokens[i]);
            }
        }

        return sb.ToString();
    }

    private static bool HasAnyCompletedBefore(IReadOnlyList<string?> translations, int exclusiveEnd)
    {
        var limit = Math.Min(exclusiveEnd, translations.Count);
        for (var i = 0; i < limit; i++)
        {
            if (translations[i] is not null)
                return true;
        }
        return false;
    }

    private static bool HasAnyCompletedFrom(IReadOnlyList<string?> translations, int start)
    {
        for (var i = start; i < translations.Count; i++)
        {
            if (translations[i] is not null)
                return true;
        }
        return false;
    }

    private static bool AllCompleted(IReadOnlyList<string?> translations, int count)
    {
        if (translations.Count < count)
            return false;

        for (var i = 0; i < count; i++)
        {
            if (translations[i] is null)
                return false;
        }
        return true;
    }
}

internal static partial class DoubaoWebProtocol
{
    internal const string WebsiteUrl = "https://www.doubao.com";
    internal const string LaunchUrl = "https://www.doubao.com/alice/user/launch";
    internal const string StreamArticleTranslateUrl = "https://www.doubao.com/samantha/plugin/stream_article_translate";
    internal const string PluginTranslateUrl = "https://www.doubao.com/samantha/plugin/translate";
    internal const string ExtensionOrigin = "chrome-extension://dbjibobgilijgolhjdcbdebjhejelffo";

    internal const string EngineDoubao = "1";
    internal const string EngineVolcengine = "0";
    internal const string EngineMicrosoft = "3";

    internal const string SplitModeBlankLine = "blank_line";
    internal const string SplitModeLine = "line";

    internal const int StreamBatchMaxItems = 10;
    internal const int PluginBatchMaxItems = 50;
    internal const int MaxTextLengthPerRequest = 200_000;
    internal const int MaxStreamBackfillAttempts = 2;

    internal static readonly string[] QueryParamOrder =
    [
        "language",
        "browser_language",
        "device_platform",
        "aid",
        "real_aid",
        "pkg_type",
        "device_id",
        "tea_uuid",
        "web_id",
        "is_new_user",
        "region",
        "sys_region",
        "use-olympus-account",
        "samantha_web",
        "version",
        "version_code",
        "pc_version",
        "web_tab_id"
    ];

    private static readonly HashSet<string> LoginErrorCodes = new(StringComparer.Ordinal)
    {
        "710012000",
        "710012001",
        "710022013"
    };

    private static readonly HashSet<string> RelaunchErrorCodes = new(StringComparer.Ordinal)
    {
        "710012000",
        "710012001"
    };

    private static readonly HashSet<string> BusyErrorCodes = new(StringComparer.Ordinal)
    {
        "710012007",
        "676010003"
    };

    private static readonly HashSet<string> RejectedErrorCodes = new(StringComparer.Ordinal)
    {
        "710022002",
        "710022004"
    };

    private static readonly HashSet<string> AuthCookieNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "sessionid",
        "sessionid_ss",
        "sid_tt",
        "sid_guard",
        "uid_tt",
        "passport_auth_status"
    };

    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false
    };

    [GeneratedRegex(@"\r?\n[ \t]*\r?\n+", RegexOptions.Compiled)]
    private static partial Regex BlankLineSeparatorRegex();

    [GeneratedRegex(@"\r?\n", RegexOptions.Compiled)]
    private static partial Regex LineSeparatorRegex();

    internal static string NormalizeEngine(string? engine) => engine?.Trim() switch
    {
        EngineVolcengine => EngineVolcengine,
        EngineMicrosoft => EngineMicrosoft,
        _ => EngineDoubao
    };

    internal static string NormalizeSplitMode(string? mode) => mode?.Trim() switch
    {
        SplitModeLine => SplitModeLine,
        _ => SplitModeBlankLine
    };

    /// <summary>
    /// 清理用户粘贴的 Cookie 文本：兼容整段 "Cookie: a=1; b=2" 请求头、多行粘贴和多余空白。
    /// </summary>
    internal static string NormalizeCookie(string? rawCookie)
    {
        if (string.IsNullOrWhiteSpace(rawCookie))
            return string.Empty;

        var text = rawCookie.Trim();

        if (text.StartsWith("cookie:", StringComparison.OrdinalIgnoreCase))
            text = text["cookie:".Length..].Trim();

        var lines = text
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n', StringSplitOptions.RemoveEmptyEntries);

        var pairs = new List<string>();
        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (line.Length == 0)
                continue;

            if (line.StartsWith("cookie:", StringComparison.OrdinalIgnoreCase))
                line = line["cookie:".Length..].Trim();

            foreach (var part in line.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var cleaned = StripControlChars(part).Trim();
                if (cleaned.Length == 0)
                    continue;

                var eqIdx = cleaned.IndexOf('=');
                if (eqIdx <= 0)
                    continue;

                var key = cleaned[..eqIdx].Trim();
                var val = cleaned[(eqIdx + 1)..].Trim();
                if (key.Length == 0)
                    continue;

                pairs.Add($"{key}={val}");
            }
        }

        return string.Join("; ", pairs);
    }

    internal static bool HasLikelyAuthCookie(string? rawCookie)
    {
        var normalized = NormalizeCookie(rawCookie);
        if (normalized.Length == 0)
            return false;

        foreach (var part in normalized.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var eqIdx = part.IndexOf('=');
            if (eqIdx <= 0)
                continue;

            var name = part[..eqIdx].Trim();
            var value = part[(eqIdx + 1)..].Trim();
            if (value.Length > 0 && AuthCookieNames.Contains(name))
                return true;
        }

        return false;
    }

    internal static bool IsValidTeaUuid(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length != 18)
            return false;

        foreach (var ch in value)
        {
            if (ch < '0' || ch > '9')
                return false;
        }

        return true;
    }

    internal static string BuildQueryString(IReadOnlyDictionary<string, string> parameters)
    {
        var parts = new List<string>(QueryParamOrder.Length);
        foreach (var key in QueryParamOrder)
        {
            parameters.TryGetValue(key, out var val);
            parts.Add($"{Uri.EscapeDataString(key)}={Uri.EscapeDataString(val ?? string.Empty)}");
        }
        return string.Join("&", parts);
    }

    /// <summary>
    /// 仅当源语言为自动且目标语言在流式接口支持范围内时走 SSE 流式接口；
    /// 手动指定源语言时改走 /samantha/plugin/translate，确保 source_lang 参数真实生效。
    /// </summary>
    internal static bool ShouldUseStreamRoute(LangEnum sourceLang, LangEnum targetLang, out string streamTarget)
    {
        if (sourceLang != LangEnum.Auto)
        {
            streamTarget = string.Empty;
            return false;
        }

        return TryGetStreamTargetLanguage(targetLang, out streamTarget);
    }

    internal static bool TryGetStreamTargetLanguage(LangEnum langEnum, out string code)
    {
        code = langEnum switch
        {
            LangEnum.ChineseSimplified => "zh",
            LangEnum.ChineseTraditional => "zh-Hant",
            LangEnum.English => "en",
            LangEnum.Japanese => "ja",
            LangEnum.Korean => "ko",
            LangEnum.French => "fr",
            LangEnum.German => "de",
            LangEnum.Spanish => "es",
            LangEnum.PortuguesePortugal => "pt",
            LangEnum.PortugueseBrazil => "pt",
            LangEnum.Russian => "ru",
            LangEnum.Italian => "it",
            LangEnum.Arabic => "ar",
            LangEnum.Thai => "th",
            LangEnum.Vietnamese => "vi",
            LangEnum.Indonesian => "id",
            LangEnum.Malay => "ms",
            LangEnum.Turkish => "tr",
            LangEnum.Dutch => "nl",
            LangEnum.Polish => "pl",
            _ => string.Empty
        };

        return code.Length > 0;
    }

    /// <summary>
    /// /samantha/plugin/translate 接口的完整语言数字枚举（覆盖 STranslate 全部 33 个 LangEnum）。
    /// </summary>
    internal static bool TryGetPluginLanguageId(LangEnum langEnum, out int languageId)
    {
        languageId = langEnum switch
        {
            LangEnum.Auto => 0,
            LangEnum.ChineseSimplified => 185,
            LangEnum.ChineseTraditional => 1002,
            LangEnum.Cantonese => 3002,
            LangEnum.English => 38,
            LangEnum.Japanese => 75,
            LangEnum.Korean => 85,
            LangEnum.French => 48,
            LangEnum.Spanish => 40,
            LangEnum.Russian => 137,
            LangEnum.German => 33,
            LangEnum.Italian => 73,
            LangEnum.Turkish => 167,
            LangEnum.PortuguesePortugal => 132,
            LangEnum.PortugueseBrazil => 132,
            LangEnum.Vietnamese => 177,
            LangEnum.Indonesian => 66,
            LangEnum.Thai => 161,
            LangEnum.Malay => 109,
            LangEnum.Arabic => 8,
            LangEnum.Hindi => 58,
            LangEnum.MongolianCyrillic => 106,
            LangEnum.MongolianTraditional => 106,
            LangEnum.Khmer => 83,
            LangEnum.NorwegianBokmal => 113,
            LangEnum.NorwegianNynorsk => 118,
            LangEnum.Persian => 43,
            LangEnum.Swedish => 156,
            LangEnum.Polish => 130,
            LangEnum.Dutch => 117,
            LangEnum.Ukrainian => 173,
            LangEnum.Uzbek => 175,
            LangEnum.Uyghur => 172,
            _ => -1
        };

        return languageId >= 0;
    }

    internal static TextSegmentation SegmentText(string text, string? splitMode)
    {
        if (string.IsNullOrEmpty(text))
            return new TextSegmentation([], []);

        var regex = NormalizeSplitMode(splitMode) == SplitModeLine
            ? LineSeparatorRegex()
            : BlankLineSeparatorRegex();

        var tokens = new List<string>();
        var translatableIndices = new List<int>();
        var pos = 0;

        foreach (Match match in regex.Matches(text))
        {
            if (match.Index > pos)
            {
                var segment = text[pos..match.Index];
                if (!string.IsNullOrWhiteSpace(segment))
                    translatableIndices.Add(tokens.Count);
                tokens.Add(segment);
            }

            tokens.Add(match.Value);
            pos = match.Index + match.Length;
        }

        if (pos < text.Length)
        {
            var tail = text[pos..];
            if (!string.IsNullOrWhiteSpace(tail))
                translatableIndices.Add(tokens.Count);
            tokens.Add(tail);
        }

        return new TextSegmentation(tokens, translatableIndices);
    }

    internal static List<List<int>> CreateBatches(IReadOnlyList<string> segments, int maxItems, int maxChars = MaxTextLengthPerRequest)
    {
        var batches = new List<List<int>>();
        var current = new List<int>();
        var currentChars = 0;

        for (var i = 0; i < segments.Count; i++)
        {
            var len = segments[i].Length;
            if (current.Count > 0 && (current.Count >= maxItems || currentChars + len > maxChars))
            {
                batches.Add(current);
                current = [];
                currentChars = 0;
            }

            current.Add(i);
            currentChars += len;
        }

        if (current.Count > 0)
            batches.Add(current);

        return batches;
    }

    internal static string CreateStreamTranslateRequestJson(
        IReadOnlyList<string> rawTexts,
        string targetLang,
        string engine)
    {
        var payload = new Dictionary<string, object>
        {
            ["raw_text"] = rawTexts,
            ["target_lang"] = targetLang,
            ["translate_service"] = NormalizeEngine(engine)
        };

        return JsonSerializer.Serialize(payload, JsonOptions);
    }

    internal static string CreatePluginTranslateRequestJson(
        IReadOnlyList<string> rawTexts,
        int sourceLangId,
        int targetLangId,
        string engine)
    {
        var normalizedEngine = NormalizeEngine(engine);
        var payload = new Dictionary<string, object>
        {
            ["raw_text"] = rawTexts,
            ["target_lang"] = targetLangId,
            ["source_lang"] = sourceLangId
        };

        // 与 CometixTranslate 一致：火山翻译（"0"）在 /samantha/plugin/translate 上不发送 translate_service 字段
        if (normalizedEngine != EngineVolcengine)
            payload["translate_service"] = normalizedEngine;

        return JsonSerializer.Serialize(payload, JsonOptions);
    }

    internal static List<string> ParsePluginTranslateResponse(string responseJson, int expectedCount)
    {
        var root = ParseJsonObject(responseJson);
        EnsureZeroCode(root);

        if (root["data"] is not JsonObject data ||
            data["items"] is not JsonArray items ||
            items.Count < expectedCount)
        {
            throw new DoubaoApiException(
                DoubaoErrorKind.InvalidResponse,
                "Provider returned an invalid translation response.");
        }

        var results = new List<string>(expectedCount);
        for (var i = 0; i < expectedCount; i++)
        {
            if (items[i] is not JsonObject item || item["res"] is not JsonValue resVal || !resVal.TryGetValue(out string? res))
            {
                throw new DoubaoApiException(
                    DoubaoErrorKind.InvalidResponse,
                    "Provider returned an invalid translation item.");
            }

            results.Add(res);
        }

        return results;
    }

    internal static DoubaoApiException CreateApiError(string? code)
    {
        var normalized = string.IsNullOrWhiteSpace(code) ? null : code.Trim();

        if (normalized is not null && LoginErrorCodes.Contains(normalized))
        {
            return new DoubaoApiException(
                DoubaoErrorKind.Auth,
                $"Doubao login is required (code {normalized}).",
                normalized,
                requiresRelaunch: RelaunchErrorCodes.Contains(normalized));
        }

        if (normalized is not null && BusyErrorCodes.Contains(normalized))
        {
            return new DoubaoApiException(
                DoubaoErrorKind.RateLimit,
                $"Doubao service is busy (code {normalized}).",
                normalized);
        }

        if (normalized is not null && RejectedErrorCodes.Contains(normalized))
        {
            return new DoubaoApiException(
                DoubaoErrorKind.Rejected,
                $"Doubao rejected the translation request (code {normalized}).",
                normalized);
        }

        return new DoubaoApiException(
            DoubaoErrorKind.InvalidResponse,
            normalized is null
                ? "Doubao returned an invalid translation response."
                : $"Doubao rejected the request (code {normalized}).",
            normalized);
    }

    internal static bool IsTransientFailure(Exception ex, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return false;

        if (ex is DoubaoApiException apiEx)
            return apiEx.Kind == DoubaoErrorKind.RateLimit;

        if (ex is TaskCanceledException or TimeoutException)
            return true;

        if (ex is HttpRequestException httpEx)
        {
            if (httpEx.StatusCode is null)
                return true;

            var code = (int)httpEx.StatusCode.Value;
            return code == 429 || code >= 500;
        }

        return false;
    }

    internal static string FormatErrorMessage(Exception ex, IPluginContext context, string? cookie) =>
        FormatErrorMessage(ex, context.GetTranslation, cookie);

    internal static string FormatErrorMessage(Exception ex, Func<string, string?>? getTranslation, string? cookie)
    {
        string message;

        if (ex is DoubaoApiException apiEx)
        {
            message = apiEx.Kind switch
            {
                DoubaoErrorKind.Auth => GetLocalized(
                    getTranslation,
                    "STranslate_Plugin_Translate_DoubaoWeb_Error_LoginRequired",
                    "豆包登录已失效或未登录，请重新登录获取或更新 Cookie"),
                DoubaoErrorKind.RateLimit => GetLocalized(
                    getTranslation,
                    "STranslate_Plugin_Translate_DoubaoWeb_Error_Busy",
                    "豆包服务繁忙或触发限流，请稍后重试"),
                DoubaoErrorKind.Rejected => string.Format(
                    GetLocalized(
                        getTranslation,
                        "STranslate_Plugin_Translate_DoubaoWeb_Error_Rejected",
                        "豆包拒绝了本次翻译请求（错误码：{0}）"),
                    apiEx.ErrorCode ?? "unknown"),
                _ => apiEx.ErrorCode is not null
                    ? string.Format(
                        GetLocalized(
                            getTranslation,
                            "STranslate_Plugin_Translate_DoubaoWeb_Error_RemoteCode",
                            "豆包返回异常响应（错误码：{0}）"),
                        apiEx.ErrorCode)
                    : GetLocalized(
                        getTranslation,
                        "STranslate_Plugin_Translate_DoubaoWeb_Error_InvalidResponse",
                        "豆包返回了无法解析的响应内容")
            };
        }
        else
        {
            var statusCode = TryExtractStatusCode(ex);
            var mapped = statusCode switch
            {
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => GetLocalized(
                    getTranslation,
                    "STranslate_Plugin_Translate_DoubaoWeb_Error_LoginRequired",
                    "豆包登录已失效或未登录，请重新登录获取或更新 Cookie"),
                HttpStatusCode.TooManyRequests => GetLocalized(
                    getTranslation,
                    "STranslate_Plugin_Translate_DoubaoWeb_Error_Busy",
                    "豆包服务繁忙或触发限流，请稍后重试"),
                _ => null
            };

            message = mapped ?? ex.Message;
        }

        return RedactCookie(message, cookie);
    }

    internal static string RedactCookie(string text, string? cookie)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrWhiteSpace(cookie))
            return text;

        var result = text;
        var raw = cookie.Trim();
        if (raw.Length >= 4)
            result = result.Replace(raw, "[REDACTED]", StringComparison.Ordinal);

        var normalized = NormalizeCookie(cookie);
        if (normalized.Length >= 4)
            result = result.Replace(normalized, "[REDACTED]", StringComparison.Ordinal);

        foreach (var part in normalized.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var eqIdx = part.IndexOf('=');
            if (eqIdx <= 0)
                continue;

            var value = part[(eqIdx + 1)..].Trim();
            if (value.Length >= 6)
                result = result.Replace(value, "[REDACTED]", StringComparison.Ordinal);
        }

        return result;
    }

    internal static JsonObject ParseJsonObject(string json)
    {
        try
        {
            if (JsonNode.Parse(json) is JsonObject obj)
                return obj;
        }
        catch
        {
            // fall through to InvalidResponse
        }

        throw new DoubaoApiException(
            DoubaoErrorKind.InvalidResponse,
            "Doubao returned invalid JSON.");
    }

    internal static void EnsureZeroCode(JsonObject root)
    {
        if (root["code"] is not JsonNode codeNode)
        {
            throw new DoubaoApiException(
                DoubaoErrorKind.InvalidResponse,
                "Doubao response is missing code field.");
        }

        var codeStr = codeNode.ToString().Trim();
        if (!string.Equals(codeStr, "0", StringComparison.Ordinal))
            throw CreateApiError(codeStr);
    }

    private static HttpStatusCode? TryExtractStatusCode(Exception ex)
    {
        for (var cur = ex; cur is not null; cur = cur.InnerException)
        {
            if (cur is HttpRequestException { StatusCode: { } code })
                return code;

            var msg = cur.Message;
            if (msg.Contains("429", StringComparison.Ordinal))
                return HttpStatusCode.TooManyRequests;
            if (msg.Contains("401", StringComparison.Ordinal))
                return HttpStatusCode.Unauthorized;
            if (msg.Contains("403", StringComparison.Ordinal))
                return HttpStatusCode.Forbidden;
        }

        return null;
    }

    private static string GetLocalized(Func<string, string?>? getTranslation, string key, string fallback)
    {
        var value = getTranslation?.Invoke(key);
        return string.IsNullOrWhiteSpace(value) || value == key ? fallback : value;
    }

    private static string StripControlChars(string value)
    {
        var sb = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            if (!char.IsControl(ch))
                sb.Append(ch);
        }
        return sb.ToString();
    }
}

/// <summary>
/// 逐行解析豆包 /samantha/plugin/stream_article_translate 的 SSE 流；
/// 兼容 STranslate IHttpService.StreamPostAsyncEnumerable 会过滤空行的特性，
/// 也兼容服务端直接返回非 SSE JSON 错误体的情况。
/// </summary>
internal sealed class DoubaoSseParser
{
    private readonly IReadOnlyList<string> _sources;
    private readonly string _targetLang;
    private readonly bool _keepOriginalOnSameLanguage;
    private readonly Action<int, string> _onItem;
    private readonly HashSet<int> _seenIndices = [];

    private string _currentEvent = "message";

    public DoubaoSseParser(
        IReadOnlyList<string> sources,
        string targetLang,
        bool keepOriginalOnSameLanguage,
        Action<int, string> onItem)
    {
        _sources = sources;
        _targetLang = targetLang;
        _keepOriginalOnSameLanguage = keepOriginalOnSameLanguage;
        _onItem = onItem;
    }

    public bool IsDone { get; private set; }

    public void ProcessLine(string? rawLine)
    {
        if (IsDone || string.IsNullOrWhiteSpace(rawLine))
            return;

        var line = rawLine.Trim();
        if (line.Length == 0 || line.StartsWith(':'))
            return;

        if (line.StartsWith("event:", StringComparison.OrdinalIgnoreCase))
        {
            _currentEvent = line["event:".Length..].Trim();
            if (string.Equals(_currentEvent, "done", StringComparison.OrdinalIgnoreCase))
                IsDone = true;
            return;
        }

        if (line.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            var payload = line["data:".Length..].Trim();
            HandleDataPayload(payload);
            return;
        }

        // 兜底：若豆包直接以 HTTP 200 返回非 SSE 的 JSON 错误体（如 {"code":710012000,...}）
        if (line.StartsWith('{'))
        {
            HandleJsonPayload(line);
        }
    }

    private void HandleDataPayload(string payload)
    {
        if (string.Equals(_currentEvent, "done", StringComparison.OrdinalIgnoreCase))
        {
            IsDone = true;
            return;
        }

        if (string.Equals(_currentEvent, "err", StringComparison.OrdinalIgnoreCase))
        {
            string? code = null;
            try
            {
                if (JsonNode.Parse(payload) is JsonObject errObj)
                    code = errObj["code"]?.ToString();
            }
            catch
            {
                // ignore parse error, fall back to CreateApiError(null)
            }

            throw DoubaoWebProtocol.CreateApiError(code);
        }

        if (!string.Equals(_currentEvent, "json", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(_currentEvent, "message", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (payload.Length == 0)
            return;

        HandleJsonPayload(payload);
    }

    private void HandleJsonPayload(string payload)
    {
        var root = DoubaoWebProtocol.ParseJsonObject(payload);
        DoubaoWebProtocol.EnsureZeroCode(root);

        if (root["data"] is not JsonObject data || data["items"] is not JsonArray items)
        {
            throw new DoubaoApiException(
                DoubaoErrorKind.InvalidResponse,
                "Doubao SSE response is missing data.items.");
        }

        foreach (var node in items)
        {
            if (node is not JsonObject item)
                continue;

            if (item["index"] is not JsonValue idxVal || !idxVal.TryGetValue(out int index))
                continue;

            if (index < 0 || index >= _sources.Count || _seenIndices.Contains(index))
                continue;

            if (item["res"] is not JsonValue resVal || !resVal.TryGetValue(out string? res))
                continue;

            var detectLang = item["detect_lang"]?.ToString();
            _seenIndices.Add(index);

            var finalText = _keepOriginalOnSameLanguage &&
                            !string.IsNullOrWhiteSpace(detectLang) &&
                            string.Equals(detectLang, _targetLang, StringComparison.OrdinalIgnoreCase)
                ? _sources[index]
                : res;

            _onItem(index, finalText);
        }
    }
}
