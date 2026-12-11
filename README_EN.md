<div align="center">

<img src="STranslate.Plugin.Translate.DoubaoWeb/icon.png" alt="Doubao Web" width="72" height="72" />

# STranslate.Plugin.Translate.DoubaoWeb

**Doubao Web** translation plugin for [STranslate](https://github.com/STranslate/STranslate)

[![CI](https://github.com/Aliesz-I/STranslate.Plugin.Translate.DoubaoWeb/actions/workflows/ci.yml/badge.svg)](https://github.com/Aliesz-I/STranslate.Plugin.Translate.DoubaoWeb/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/Aliesz-I/STranslate.Plugin.Translate.DoubaoWeb)](https://github.com/Aliesz-I/STranslate.Plugin.Translate.DoubaoWeb/releases)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4)](https://dotnet.microsoft.com/download)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

[简体中文](./README.md) | English

</div>

A multilingual translation plugin for STranslate powered by the [Doubao](https://www.doubao.com) Web API. Supports switching among **Doubao Translate**, **Doubao · Volcengine**, and **Doubao · Microsoft**, with an InPrivate WebView2 sign-in window for one-click Cookie capture and manual Cookie fallback.

## Screenshots

### Translation

<p align="center">
  <img src="docs/assets/translate-demo.png" alt="Translation" width="520" />
</p>

### Settings

<p align="center">
  <img src="docs/assets/settings.png" alt="Settings" width="760" />
</p>

## Features

- **3 Built-in Engines**: Switch between `Doubao Translate`, `Doubao · Volcengine`, and `Doubao · Microsoft`
- **Hybrid Routing**: When source language is `Auto` and target is one of the 20 mainstream languages, translations stream paragraph-by-paragraph via SSE with automatic missing-segment backfill; manually specified source languages or the remaining 13 STranslate languages automatically route to the full-language endpoint so `source_lang` and all 33 `LangEnum` languages are honored accurately
- **InPrivate Cookie Capture**: Click **Sign In** to open `https://www.doubao.com` in an InPrivate WebView2 window (`IsInPrivateModeEnabled = true`), automatically capture `doubao.com` cookies, and clean up the temporary cache on close; manual `Cookie:` header pasting is always available as fallback
- **Advanced Options**: Switch between blank-line paragraph splitting (default) and line-by-line splitting, plus same-language original preservation when source language is `Auto`
- **Reliability & Privacy**: Automatic `/alice/user/launch` session bootstrap, re-launch recovery, transient retry, and automatic Cookie redaction in error messages and logs
- **UI Languages**: Simplified Chinese (`zh-cn`) and English (`en`)

## Installation

1. Download the latest `STranslate.Plugin.Translate.DoubaoWeb.spkg` from [Releases](https://github.com/Aliesz-I/STranslate.Plugin.Translate.DoubaoWeb/releases)
2. Open STranslate, go to **Settings > Plugins**, and import or drag the `.spkg` file
3. Add **Doubao Web** under **Translation Services**
4. Click **Sign In** to sign in to your Doubao account in the InPrivate window (or click **Open Web** and paste a `www.doubao.com` Cookie header manually)
5. Click **Validate** and verify the green success badge

## Configuration

### Translation Engines

| Engine | Description |
| :--- | :--- |
| `Doubao Translate` (default) | Doubao's default built-in translation engine |
| `Doubao · Volcengine` | Built-in Volcengine translation engine |
| `Doubao · Microsoft` | Built-in Microsoft translation engine |

### Advanced Options

| Option | Default | Description |
| :--- | :--- | :--- |
| Multi-line Splitting | `By blank lines` | Preserves single line breaks within paragraphs for articles/PDFs; switch to `Line by line` for strict line alignment on lists, logs, and subtitles |
| Keep Original When Same Language | On | Active only when source language is `Auto`; keeps original text unchanged if Doubao detects it already matches the target language |

## Privacy & Security

- The sign-in window always runs in WebView2 InPrivate mode (`IsInPrivateModeEnabled = true`), reads cookies strictly under `doubao.com`, and deletes its temporary cache folder on close. It never reads cookies or data from your system Chrome/Edge browsers.
- Your Cookie is stored locally in STranslate's plugin settings directory and sent only to `https://www.doubao.com`. All logs and error messages redact Cookie values automatically.

## FAQ

- **Login expired error**: Click **Sign In** again in plugin settings to refresh your Doubao Cookie.
- **WebView2 Runtime not detected**: On stripped-down Windows builds without Edge WebView2 Runtime, click **Open Web**, sign in via your browser, and paste the `www.doubao.com` Cookie header manually.
- **Unofficial web endpoint notice**: This plugin relies on Doubao's web interface and may require updates if Doubao changes its endpoints or authentication rules.

## Build from Source & Testing

Requires Windows and [.NET 10 SDK](https://dotnet.microsoft.com/download):

```powershell
# Build Release and package .spkg
dotnet build STranslate.Plugin.Translate.DoubaoWeb.sln -c Release

# Run unit tests
dotnet test STranslate.Plugin.Translate.DoubaoWeb.sln -c Release --no-build
```

The generated plugin package is output to:

```text
.artifacts/plugins/STranslate.Plugin.Translate.DoubaoWeb.spkg
```
