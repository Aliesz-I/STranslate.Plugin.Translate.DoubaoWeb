using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;

namespace STranslate.Plugin.Translate.DoubaoWeb.Tests;

public class DoubaoWebProtocolTests
{
    [Fact]
    public void NormalizeCookie_CleansHeaderPrefixAndMultiline()
    {
        var raw = "  Cookie: sessionid=abc123456; \r\n ttwid=xyz789; invalid_token; sid_tt=999888  \n";
        var normalized = DoubaoWebProtocol.NormalizeCookie(raw);

        Assert.Equal("sessionid=abc123456; ttwid=xyz789; sid_tt=999888", normalized);
        Assert.True(DoubaoWebProtocol.HasLikelyAuthCookie(normalized));
    }

    [Fact]
    public void HasLikelyAuthCookie_ReturnsFalseForGuestCookiesOnly()
    {
        var guest = "ttwid=guest123456; s_v_web_id=verify_12345";
        Assert.False(DoubaoWebProtocol.HasLikelyAuthCookie(guest));
    }

    [Fact]
    public void BuildQueryString_PreservesExact18ParameterOrder()
    {
        var map = DoubaoWebProtocol.QueryParamOrder
            .Select((k, idx) => (k, $"v{idx}"))
            .ToDictionary(x => x.k, x => x.Item2);

        var query = DoubaoWebProtocol.BuildQueryString(map);
        var keys = query.Split('&').Select(part => Uri.UnescapeDataString(part.Split('=')[0])).ToArray();

        Assert.Equal(DoubaoWebProtocol.QueryParamOrder, keys);
    }

    [Fact]
    public void LanguageMapping_CoversEveryLangEnumValue()
    {
        foreach (var lang in Enum.GetValues<LangEnum>())
        {
            Assert.True(
                DoubaoWebProtocol.TryGetPluginLanguageId(lang, out var id),
                $"Missing plugin language mapping for {lang}");

            if (lang == LangEnum.Auto)
                Assert.Equal(0, id);
            else
                Assert.True(id > 0);
        }

        Assert.True(DoubaoWebProtocol.TryGetStreamTargetLanguage(LangEnum.ChineseSimplified, out var zh));
        Assert.Equal("zh", zh);
        Assert.True(DoubaoWebProtocol.TryGetStreamTargetLanguage(LangEnum.ChineseTraditional, out var zhHant));
        Assert.Equal("zh-Hant", zhHant);
        Assert.False(DoubaoWebProtocol.TryGetStreamTargetLanguage(LangEnum.Cantonese, out _));
        Assert.False(DoubaoWebProtocol.TryGetStreamTargetLanguage(LangEnum.Ukrainian, out _));
    }

    [Theory]
    [InlineData(LangEnum.Auto, LangEnum.ChineseSimplified, true, "zh")]
    [InlineData(LangEnum.Auto, LangEnum.English, true, "en")]
    [InlineData(LangEnum.Japanese, LangEnum.ChineseSimplified, false, "")]
    [InlineData(LangEnum.English, LangEnum.ChineseSimplified, false, "")]
    [InlineData(LangEnum.Auto, LangEnum.Cantonese, false, "")]
    [InlineData(LangEnum.Japanese, LangEnum.Ukrainian, false, "")]
    public void ShouldUseStreamRoute_UsesStreamOnlyForAutoSourceAndSupportedTarget(
        LangEnum sourceLang,
        LangEnum targetLang,
        bool expectedUseStream,
        string expectedTargetCode)
    {
        var actual = DoubaoWebProtocol.ShouldUseStreamRoute(sourceLang, targetLang, out var streamTarget);
        Assert.Equal(expectedUseStream, actual);
        Assert.Equal(expectedTargetCode, streamTarget);
    }

    [Fact]
    public void SegmentText_BlankLineMode_PreservesSingleLineBreaksAndSeparators()
    {
        var input = "Line 1\nLine 2\n\nPara 2\n\n\nPara 3";
        var seg = DoubaoWebProtocol.SegmentText(input, DoubaoWebProtocol.SplitModeBlankLine);

        Assert.Equal(["Line 1\nLine 2", "Para 2", "Para 3"], seg.Segments);

        var partial = new string?[] { "译文1", null, null };
        Assert.Equal("译文1", seg.Reassemble(partial));

        var full = new string?[] { "译文1", "译文2", "译文3" };
        Assert.Equal("译文1\n\n译文2\n\n\n译文3", seg.Reassemble(full));
    }

    [Fact]
    public void SegmentText_LineMode_SplitsEachNonEmptyLineAndPreservesBlankLines()
    {
        var input = "First\n\nSecond\r\nThird";
        var seg = DoubaoWebProtocol.SegmentText(input, DoubaoWebProtocol.SplitModeLine);

        Assert.Equal(["First", "Second", "Third"], seg.Segments);
        Assert.Equal("一\n\n二\r\n三", seg.Reassemble(["一", "二", "三"]));
    }

    [Fact]
    public void CreatePluginTranslateRequestJson_OmitsTranslateServiceForVolcengine()
    {
        var volcJson = DoubaoWebProtocol.CreatePluginTranslateRequestJson(
            ["hello"],
            sourceLangId: 38,
            targetLangId: 3002,
            engine: DoubaoWebProtocol.EngineVolcengine);

        var volcObj = JsonNode.Parse(volcJson)!.AsObject();
        Assert.False(volcObj.ContainsKey("translate_service"));
        Assert.Equal(3002, volcObj["target_lang"]!.GetValue<int>());
        Assert.Equal(38, volcObj["source_lang"]!.GetValue<int>());

        var doubaoJson = DoubaoWebProtocol.CreatePluginTranslateRequestJson(
            ["hello"],
            sourceLangId: 0,
            targetLangId: 3002,
            engine: DoubaoWebProtocol.EngineDoubao);

        var doubaoObj = JsonNode.Parse(doubaoJson)!.AsObject();
        Assert.Equal("1", doubaoObj["translate_service"]!.GetValue<string>());
    }

    [Fact]
    public void DoubaoSseParser_ParsesStreamWithoutBlankLinesAndHandlesSameLanguageProtection()
    {
        var sources = new[] { "Hello", "你好" };
        var received = new Dictionary<int, string>();
        var parser = new DoubaoSseParser(
            sources,
            targetLang: "zh",
            keepOriginalOnSameLanguage: true,
            onItem: (idx, text) => received[idx] = text);

        // 模拟 STranslate HttpService.StreamPostAsyncEnumerable（空行已被剥离）
        parser.ProcessLine("event: json");
        parser.ProcessLine("data: {\"code\":0,\"data\":{\"items\":[{\"index\":0,\"res\":\"你好\",\"detect_lang\":\"en\"}]}}");
        parser.ProcessLine("event: json");
        parser.ProcessLine("data: {\"code\":0,\"data\":{\"items\":[{\"index\":1,\"res\":\"改写后的你好\",\"detect_lang\":\"zh\"}]}}");
        parser.ProcessLine("event: done");
        parser.ProcessLine("data: {}");

        Assert.True(parser.IsDone);
        Assert.Equal("你好", received[0]);
        Assert.Equal("你好", received[1]);
    }

    [Fact]
    public void DoubaoSseParser_ThrowsAuthErrorWithRelaunchOn710012000()
    {
        var parser = new DoubaoSseParser(["Hello"], "zh", true, (_, _) => { });
        parser.ProcessLine("event: err");

        var ex = Assert.Throws<DoubaoApiException>(() =>
            parser.ProcessLine("data: {\"code\":710012000}"));

        Assert.Equal(DoubaoErrorKind.Auth, ex.Kind);
        Assert.True(ex.RequiresRelaunch);
        Assert.Equal("710012000", ex.ErrorCode);
    }

    [Fact]
    public void DoubaoSseParser_HandlesRawJsonErrorPayload()
    {
        var parser = new DoubaoSseParser(["Hello"], "zh", true, (_, _) => { });

        var ex = Assert.Throws<DoubaoApiException>(() =>
            parser.ProcessLine("{\"code\":710012007,\"msg\":\"busy\"}"));

        Assert.Equal(DoubaoErrorKind.RateLimit, ex.Kind);
        Assert.False(ex.RequiresRelaunch);
    }

    [Fact]
    public void ParsePluginTranslateResponse_ExtractsItemsAndRejectsErrors()
    {
        var okJson = "{\"code\":0,\"data\":{\"items\":[{\"res\":\"你好\"},{\"res\":\"世界\"}]}}";
        var items = DoubaoWebProtocol.ParsePluginTranslateResponse(okJson, 2);
        Assert.Equal(["你好", "世界"], items);

        var errJson = "{\"code\":710022013,\"msg\":\"login required\"}";
        var ex = Assert.Throws<DoubaoApiException>(() =>
            DoubaoWebProtocol.ParsePluginTranslateResponse(errJson, 1));
        Assert.Equal(DoubaoErrorKind.Auth, ex.Kind);
        Assert.False(ex.RequiresRelaunch);
    }

    [Fact]
    public void FormatErrorMessage_RedactsCookieSecrets()
    {
        const string cookie = "sessionid=super_secret_token_987654; ttwid=another_secret_value_12345";
        var ex = new InvalidOperationException("Failed with sessionid=super_secret_token_987654 and another_secret_value_12345");

        var formatted = DoubaoWebProtocol.FormatErrorMessage(ex, _ => null, cookie);

        Assert.DoesNotContain("super_secret_token_987654", formatted);
        Assert.DoesNotContain("another_secret_value_12345", formatted);
        Assert.Contains("[REDACTED]", formatted);
    }

    [Fact]
    public void IsTransientFailure_MatchesNetworkAndRateLimitOnly()
    {
        Assert.True(DoubaoWebProtocol.IsTransientFailure(DoubaoWebProtocol.CreateApiError("710012007"), CancellationToken.None));
        Assert.False(DoubaoWebProtocol.IsTransientFailure(DoubaoWebProtocol.CreateApiError("710012000"), CancellationToken.None));
        Assert.True(DoubaoWebProtocol.IsTransientFailure(new HttpRequestException("429", null, HttpStatusCode.TooManyRequests), CancellationToken.None));
        Assert.False(DoubaoWebProtocol.IsTransientFailure(new HttpRequestException("403", null, HttpStatusCode.Forbidden), CancellationToken.None));
    }
}
