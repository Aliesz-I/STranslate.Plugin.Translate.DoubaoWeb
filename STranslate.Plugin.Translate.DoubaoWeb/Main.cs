using Microsoft.Extensions.Logging;
using STranslate.Plugin.Translate.DoubaoWeb.View;
using STranslate.Plugin.Translate.DoubaoWeb.ViewModel;
using System.Windows.Controls;

namespace STranslate.Plugin.Translate.DoubaoWeb;

public class Main : TranslatePluginBase
{
    private Control? _settingUi;
    private SettingsViewModel? _viewModel;
    private DoubaoWebSession? _session;
    private Settings Settings { get; set; } = null!;
    private IPluginContext Context { get; set; } = null!;

    public override Control GetSettingUI()
    {
        _viewModel ??= new SettingsViewModel(Context, Settings, this);
        _settingUi ??= new SettingsView { DataContext = _viewModel };
        return _settingUi;
    }

    public override string? GetSourceLanguage(LangEnum langEnum) =>
        DoubaoWebProtocol.TryGetPluginLanguageId(langEnum, out var id)
            ? (id == 0 ? "auto" : id.ToString())
            : null;

    public override string? GetTargetLanguage(LangEnum langEnum)
    {
        if (langEnum == LangEnum.Auto)
            return null;

        if (DoubaoWebProtocol.TryGetStreamTargetLanguage(langEnum, out var streamCode))
            return streamCode;

        return DoubaoWebProtocol.TryGetPluginLanguageId(langEnum, out var pluginId)
            ? pluginId.ToString()
            : null;
    }

    public override void Init(IPluginContext context)
    {
        Context = context;
        Settings = context.LoadSettingStorage<Settings>();
        Settings.Engine = DoubaoWebProtocol.NormalizeEngine(Settings.Engine);
        Settings.SplitMode = DoubaoWebProtocol.NormalizeSplitMode(Settings.SplitMode);
        _session = new DoubaoWebSession(Context, Settings);
    }

    public override void Dispose()
    {
        _viewModel?.Dispose();
        _session?.Dispose();
        _settingUi = null;
        _viewModel = null;
        _session = null;
    }

    internal void ResetSession() => _session?.ResetLaunch();

    public override async Task TranslateAsync(
        TranslateRequest request,
        TranslateResult result,
        CancellationToken cancellationToken = default)
    {
        if (GetSourceLanguage(request.SourceLang) is null)
        {
            result.Fail(Context.GetTranslation("UnsupportedSourceLang"));
            return;
        }

        if (GetTargetLanguage(request.TargetLang) is null)
        {
            result.Fail(Context.GetTranslation("UnsupportedTargetLang"));
            return;
        }

        if (string.IsNullOrWhiteSpace(request.Text))
        {
            result.Success(string.Empty);
            return;
        }

        var normalizedCookie = DoubaoWebProtocol.NormalizeCookie(Settings.Cookie);
        if (string.IsNullOrEmpty(normalizedCookie))
        {
            result.Fail(GetLocalized(
                "STranslate_Plugin_Translate_DoubaoWeb_Error_CookieRequired",
                "请先在插件设置中登录豆包或填写 www.doubao.com 的 Cookie"));
            return;
        }

        var segmentation = DoubaoWebProtocol.SegmentText(request.Text, Settings.SplitMode);
        var segments = segmentation.Segments;
        if (segments.Count == 0)
        {
            result.Success(request.Text);
            return;
        }

        var engine = DoubaoWebProtocol.NormalizeEngine(Settings.Engine);
        var useStreamRoute = DoubaoWebProtocol.ShouldUseStreamRoute(request.SourceLang, request.TargetLang, out var streamTarget);
        var keepOriginalOnSameLang = Settings.KeepOriginalOnSameLanguage && request.SourceLang == LangEnum.Auto;
        DoubaoWebProtocol.TryGetPluginLanguageId(request.SourceLang, out var sourceLangId);
        DoubaoWebProtocol.TryGetPluginLanguageId(request.TargetLang, out var targetLangId);

        var maxAttempts = Math.Max(0, Settings.MaxRetries ?? 0) + 1;
        var retryDelay = Math.Max(0, Settings.RetryDelayMilliseconds);
        var relaunchedOnce = false;

        for (var attempt = 1; ; attempt++)
        {
            if (attempt > 1)
            {
                Context.Logger.LogWarning(
                    "Doubao Web translation failed, retrying ({Attempt}/{MaxAttempts}) after {Delay}ms",
                    attempt, maxAttempts, retryDelay);
                await Task.Delay(retryDelay, cancellationToken);
                result.Text = string.Empty;
            }

            try
            {
                var translated = useStreamRoute
                    ? await ExecuteStreamBatchesAsync(
                        normalizedCookie,
                        segmentation,
                        segments,
                        streamTarget,
                        engine,
                        keepOriginalOnSameLang,
                        onTextUpdated: text => result.Text = text,
                        cancellationToken)
                    : await ExecutePluginBatchesAsync(
                        normalizedCookie,
                        segmentation,
                        segments,
                        sourceLangId,
                        targetLangId,
                        engine,
                        onTextUpdated: text => result.Text = text,
                        cancellationToken);

                result.Success(translated);
                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (DoubaoApiException ex) when (ex.RequiresRelaunch && !relaunchedOnce)
            {
                relaunchedOnce = true;
                _session?.ResetLaunch();
                Context.Logger.LogInformation(
                    "Doubao returned {Code}; resetting launch session and retrying once",
                    ex.ErrorCode);
                result.Text = string.Empty;
                attempt--;
            }
            catch (Exception ex) when (attempt < maxAttempts && DoubaoWebProtocol.IsTransientFailure(ex, cancellationToken))
            {
                // 瞬时网络错误或豆包繁忙，继续重试
            }
            catch (Exception ex)
            {
                if (ex is DoubaoApiException { RequiresRelaunch: true })
                    _session?.ResetLaunch();

                Context.Logger.LogError(ex, "Doubao Web translation failed");
                result.Fail(DoubaoWebProtocol.FormatErrorMessage(ex, Context, Settings.Cookie));
                return;
            }
        }
    }

    internal async Task ValidateApiAsync(CancellationToken cancellationToken = default)
    {
        var normalizedCookie = DoubaoWebProtocol.NormalizeCookie(Settings.Cookie);
        if (string.IsNullOrEmpty(normalizedCookie))
        {
            throw new InvalidOperationException(GetLocalized(
                "STranslate_Plugin_Translate_DoubaoWeb_Error_CookieRequired",
                "请先在插件设置中登录豆包或填写 www.doubao.com 的 Cookie"));
        }

        _session?.ResetLaunch();

        var engine = DoubaoWebProtocol.NormalizeEngine(Settings.Engine);
        var segmentation = DoubaoWebProtocol.SegmentText("Hello world", DoubaoWebProtocol.SplitModeBlankLine);
        var translated = await ExecuteStreamBatchesAsync(
            normalizedCookie,
            segmentation,
            segmentation.Segments,
            "zh",
            engine,
            keepOriginalOnSameLanguage: false,
            onTextUpdated: null,
            cancellationToken);

        if (string.IsNullOrWhiteSpace(translated))
        {
            throw new DoubaoApiException(
                DoubaoErrorKind.InvalidResponse,
                "Doubao returned empty translation during validation.");
        }
    }

    private async Task<string> ExecuteStreamBatchesAsync(
        string normalizedCookie,
        TextSegmentation segmentation,
        IReadOnlyList<string> segments,
        string targetLang,
        string engine,
        bool keepOriginalOnSameLanguage,
        Action<string>? onTextUpdated,
        CancellationToken cancellationToken)
    {
        var session = _session ?? throw new InvalidOperationException("Doubao session is not initialized.");
        var results = new string?[segments.Count];
        var batches = DoubaoWebProtocol.CreateBatches(segments, DoubaoWebProtocol.StreamBatchMaxItems);

        foreach (var batch in batches)
        {
            var pending = new List<int>(batch);

            for (var pass = 0; pass < DoubaoWebProtocol.MaxStreamBackfillAttempts && pending.Count > 0; pass++)
            {
                var query = await session.EnsureQueryStringAsync(normalizedCookie, cancellationToken);
                var url = $"{DoubaoWebProtocol.StreamArticleTranslateUrl}?{query}";
                var currentPending = pending.ToList();
                var batchTexts = currentPending.Select(i => segments[i]).ToList();
                var body = DoubaoWebProtocol.CreateStreamTranslateRequestJson(batchTexts, targetLang, engine);
                var option = new Options
                {
                    ContentType = "application/json",
                    Timeout = TimeSpan.FromSeconds(60),
                    Headers = session.CreateHeaders(normalizedCookie, isStream: true)
                };

                var parser = new DoubaoSseParser(
                    batchTexts,
                    targetLang,
                    keepOriginalOnSameLanguage,
                    (localIdx, translatedText) =>
                    {
                        var globalIdx = currentPending[localIdx];
                        if (results[globalIdx] is not null)
                            return;

                        results[globalIdx] = translatedText;
                        onTextUpdated?.Invoke(segmentation.Reassemble(results));
                    });

                await foreach (var line in Context.HttpService.StreamPostAsyncEnumerable(
                    url,
                    body,
                    option,
                    cancellationToken))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    parser.ProcessLine(line);
                    if (parser.IsDone)
                        break;
                }

                pending = currentPending.Where(i => results[i] is null).ToList();
            }

            if (pending.Count > 0)
            {
                throw new DoubaoApiException(
                    DoubaoErrorKind.InvalidResponse,
                    "Doubao returned fewer translated segments than requested.");
            }
        }

        return segmentation.Reassemble(results);
    }

    private async Task<string> ExecutePluginBatchesAsync(
        string normalizedCookie,
        TextSegmentation segmentation,
        IReadOnlyList<string> segments,
        int sourceLangId,
        int targetLangId,
        string engine,
        Action<string>? onTextUpdated,
        CancellationToken cancellationToken)
    {
        var session = _session ?? throw new InvalidOperationException("Doubao session is not initialized.");
        var results = new string?[segments.Count];
        var batches = DoubaoWebProtocol.CreateBatches(segments, DoubaoWebProtocol.PluginBatchMaxItems);

        foreach (var batch in batches)
        {
            var query = await session.EnsureQueryStringAsync(normalizedCookie, cancellationToken);
            var url = $"{DoubaoWebProtocol.PluginTranslateUrl}?{query}";
            var batchTexts = batch.Select(i => segments[i]).ToList();
            var body = DoubaoWebProtocol.CreatePluginTranslateRequestJson(batchTexts, sourceLangId, targetLangId, engine);
            var option = new Options
            {
                ContentType = "application/json",
                Timeout = TimeSpan.FromSeconds(60),
                Headers = session.CreateHeaders(normalizedCookie, isStream: false)
            };

            var response = await Context.HttpService.PostAsync(url, body, option, cancellationToken);
            var translatedItems = DoubaoWebProtocol.ParsePluginTranslateResponse(response, batchTexts.Count);

            for (var i = 0; i < batch.Count; i++)
                results[batch[i]] = translatedItems[i];

            if (batches.Count > 1)
                onTextUpdated?.Invoke(segmentation.Reassemble(results));
        }

        return segmentation.Reassemble(results);
    }

    private string GetLocalized(string key, string fallback)
    {
        var value = Context.GetTranslation(key);
        return string.IsNullOrWhiteSpace(value) || value == key ? fallback : value;
    }
}
