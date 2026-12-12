# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.0.1] - 2026-12-11

### 修复 / Fixed
- 当手动指定源语言（非「自动」）时自动切换至 `/samantha/plugin/translate` 接口，使选定的源语言参数真实生效，不再被仅支持自动检测的流式接口忽略。
- 非流式通道翻译超长多批文本时，每完成一批即时刷新译文输出。

---

- Route requests with a manually specified source language (`SourceLang != Auto`) to `/samantha/plugin/translate` so the selected `source_lang` is sent accurately instead of being ignored by the auto-detect-only SSE streaming endpoint.
- Emit progressive updates between batches when multi-batch translations run through the non-streaming endpoint.

## [1.0.0] - 2026-12-03

### 新增 / Added
- 首次发布 `STranslate.Plugin.Translate.DoubaoWeb`（基于 `STranslate.Plugin` 1.0.15，`net10.0-windows`）。
- 支持豆包网页端三个内置翻译引擎：豆包翻译（`1`）、豆包 · 火山翻译（`0`）与豆包 · 微软翻译（`3`）。
- 混合自动路由策略：20 个主流目标语种支持 SSE 分段流式输出与缺失段自动补翻，其余语种自动回退至 `/samantha/plugin/translate`，完整覆盖 STranslate 全部 33 种语言。
- 内置 Edge WebView2 无痕登录窗口（`IsInPrivateModeEnabled = true`），登录成功后自动提取 `doubao.com` Cookie 并在关闭时清理临时缓存，同时支持手动粘贴 Cookie 兜底。
- 可折叠高级选项：支持多行分段模式切换（按空行分段 / 逐行拆分）与源语言为自动时的同语种保留原文。
- 内置 `/alice/user/launch` 会话初始化、会话失效自动重连（`710012000` / `710012001`）、瞬时故障重试、Cookie 日志脱敏以及中英双语界面。

---

- Initial release of `STranslate.Plugin.Translate.DoubaoWeb` built on `STranslate.Plugin` 1.0.15 (`net10.0-windows`).
- Three built-in Doubao Web translation engines: Doubao Translate (`1`), Doubao · Volcengine (`0`), and Doubao · Microsoft (`3`).
- Hybrid routing strategy: 20 mainstream target languages use streaming SSE (`/samantha/plugin/stream_article_translate`) with paragraph-level progressive output and missing-segment backfill; remaining STranslate `LangEnum` languages automatically fall back to `/samantha/plugin/translate` covering all 33 languages.
- InPrivate WebView2 sign-in window (`IsInPrivateModeEnabled = true`) that captures `doubao.com` cookies automatically and cleans up its temporary cache folder on close, plus manual Cookie header pasting fallback.
- Collapsible Advanced Options card for multi-line segmentation mode (`By blank lines` / `Line by line`) and same-language original preservation (active when source language is `Auto`).
- Automatic `/alice/user/launch` session bootstrap, re-launch recovery on session error codes (`710012000` / `710012001`), transient retry, Cookie redaction, and bilingual UI localization (`zh-cn` and `en`).

[Unreleased]: https://github.com/Aliesz-I/STranslate.Plugin.Translate.DoubaoWeb/compare/v1.0.1...HEAD
[1.0.1]: https://github.com/Aliesz-I/STranslate.Plugin.Translate.DoubaoWeb/compare/v1.0.0...v1.0.1
[1.0.0]: https://github.com/Aliesz-I/STranslate.Plugin.Translate.DoubaoWeb/releases/tag/v1.0.0
