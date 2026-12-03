using Microsoft.Extensions.Logging;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace STranslate.Plugin.Translate.DoubaoWeb;

/// <summary>
/// 管理豆包网页端会话参数（tea_uuid / web_tab_id / launch 换取的 ttwid・web_id・country）及统一请求头。
/// </summary>
internal sealed class DoubaoWebSession : IDisposable
{
    private readonly IPluginContext _context;
    private readonly Settings _settings;
    private readonly SemaphoreSlim _launchLock = new(1, 1);
    private readonly string _webTabId = Guid.NewGuid().ToString("D");

    private bool _needsLaunch = true;
    private bool _hasTtWid;
    private string _launchWebId = string.Empty;
    private string _country = string.Empty;
    private string _lastCookieSnapshot = string.Empty;

    public DoubaoWebSession(IPluginContext context, Settings settings)
    {
        _context = context;
        _settings = settings;
    }

    public string EnsureTeaUuid()
    {
        if (DoubaoWebProtocol.IsValidTeaUuid(_settings.TeaUuid))
            return _settings.TeaUuid;

        var first = RandomNumberGenerator.GetInt32(100_000_000, 1_000_000_000);
        var second = RandomNumberGenerator.GetInt32(100_000_000, 1_000_000_000);
        var generated = $"{first}{second}";

        _settings.TeaUuid = generated;
        try
        {
            _context.SaveSettingStorage<Settings>();
        }
        catch (Exception ex)
        {
            _context.Logger.LogDebug(ex, "Failed to persist generated Doubao tea_uuid");
        }

        return generated;
    }

    public void ResetLaunch()
    {
        _needsLaunch = true;
        _hasTtWid = false;
        _launchWebId = string.Empty;
        _country = string.Empty;
    }

    public async Task<string> EnsureQueryStringAsync(string normalizedCookie, CancellationToken cancellationToken)
    {
        if (!string.Equals(_lastCookieSnapshot, normalizedCookie, StringComparison.Ordinal))
        {
            _lastCookieSnapshot = normalizedCookie;
            ResetLaunch();
        }

        if (_needsLaunch)
        {
            await _launchLock.WaitAsync(cancellationToken);
            try
            {
                if (_needsLaunch)
                {
                    _needsLaunch = false;
                    await RunLaunchAsync(normalizedCookie, cancellationToken);
                }
            }
            finally
            {
                _launchLock.Release();
            }
        }

        return BuildQueryString();
    }

    public Dictionary<string, string> CreateHeaders(string normalizedCookie, bool isStream)
    {
        var headers = new Dictionary<string, string>
        {
            ["Origin"] = DoubaoWebProtocol.ExtensionOrigin,
            ["Accept"] = isStream ? "text/event-stream" : "application/json",
            ["Cookie"] = normalizedCookie
        };

        if (!isStream)
            headers["Agw-Js-Conv"] = "str";

        return headers;
    }

    private string BuildQueryString()
    {
        var teaUuid = EnsureTeaUuid();
        var browserLang = string.IsNullOrWhiteSpace(CultureInfo.CurrentUICulture.Name)
            ? "zh-CN"
            : CultureInfo.CurrentUICulture.Name;

        var parameters = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["language"] = "zh",
            ["browser_language"] = browserLang,
            ["device_platform"] = "web",
            ["aid"] = "586864",
            ["real_aid"] = "586864",
            ["pkg_type"] = "release_version",
            ["device_id"] = _hasTtWid && !string.IsNullOrEmpty(_launchWebId) ? _launchWebId : "0",
            ["tea_uuid"] = teaUuid,
            ["web_id"] = teaUuid,
            ["is_new_user"] = "0",
            ["region"] = _country,
            ["sys_region"] = _country,
            ["use-olympus-account"] = "1",
            ["samantha_web"] = "1",
            ["version"] = "1.38.0",
            ["version_code"] = "20800",
            ["pc_version"] = "1.38.0",
            ["web_tab_id"] = _webTabId
        };

        return DoubaoWebProtocol.BuildQueryString(parameters);
    }

    private async Task RunLaunchAsync(string normalizedCookie, CancellationToken cancellationToken)
    {
        try
        {
            var url = $"{DoubaoWebProtocol.LaunchUrl}?{BuildQueryString()}";
            var options = new Options
            {
                ContentType = "application/json",
                Timeout = TimeSpan.FromSeconds(30),
                Headers = new Dictionary<string, string>
                {
                    ["Origin"] = DoubaoWebProtocol.ExtensionOrigin,
                    ["Agw-Js-Conv"] = "str",
                    ["Accept"] = "application/json",
                    ["Cookie"] = normalizedCookie
                }
            };

            var response = await _context.HttpService.PostAsync(url, string.Empty, options, cancellationToken);
            if (string.IsNullOrWhiteSpace(response))
                return;

            if (JsonNode.Parse(response) is not JsonObject root)
                return;

            if (!string.Equals(root["code"]?.ToString(), "0", StringComparison.Ordinal))
                return;

            if (root["data"] is not JsonObject data)
                return;

            var config = data["config"] as JsonObject;
            var ttwid = config?["ttwid"]?.ToString();
            var webId = Truncate(config?["web_id"]?.ToString(), 64);
            var country = Truncate(data["country"]?.ToString(), 64);

            _hasTtWid = !string.IsNullOrWhiteSpace(ttwid);
            _launchWebId = webId;
            _country = country;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _needsLaunch = true;
            throw;
        }
        catch (Exception ex)
        {
            // 与 CometixTranslate 一致：launch 失败不阻断后续翻译，仅记录调试日志
            _context.Logger.LogDebug(ex, "Doubao /alice/user/launch failed; continuing with fallback query params");
        }
    }

    private static string Truncate(string? value, int maxLen)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        return value.Length <= maxLen ? value : value[..maxLen];
    }

    public void Dispose()
    {
        _launchLock.Dispose();
    }
}
