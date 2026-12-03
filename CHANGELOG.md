# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en.1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.0.0] - 2026-12-03

### Added
- Initial release of `STranslate.Plugin.Translate.DoubaoWeb` built on `STranslate.Plugin` 1.0.15 (`net10.0-windows`).
- Three built-in Doubao Web translation engines: Doubao Translate (`1`), Doubao · Volcengine (`0`), and Doubao · Microsoft (`3`).
- Hybrid routing strategy: 20 mainstream target languages use streaming SSE (`/samantha/plugin/stream_article_translate`) with paragraph-level progressive output and missing-segment backfill; remaining STranslate `LangEnum` languages automatically fall back to `/samantha/plugin/translate` covering all 33 languages.
- InPrivate WebView2 sign-in window (`IsInPrivateModeEnabled = true`) that captures `doubao.com` cookies automatically and cleans up its temporary cache folder on close, plus manual Cookie header pasting fallback.
- Collapsible Advanced Options card for multi-line segmentation mode (`By blank lines` / `Line by line`) and same-language original preservation (active when source language is `Auto`).
- Automatic `/alice/user/launch` session bootstrap, re-launch recovery on session error codes (`710012000` / `710012001`), transient retry, Cookie redaction, and bilingual UI localization (`zh-cn` and `en`).

[Unreleased]: https://github.com/Aliesz-I/STranslate.Plugin.Translate.DoubaoWeb/compare/v1.0.0...HEAD
[1.0.0]: https://github.com/Aliesz-I/STranslate.Plugin.Translate.DoubaoWeb/releases/tag/v1.0.0
