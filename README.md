<div align="center">

<img src="STranslate.Plugin.Translate.DoubaoWeb/icon.png" alt="Doubao Web" width="72" height="72" />

# STranslate.Plugin.Translate.DoubaoWeb

适用于 [STranslate](https://github.com/STranslate/STranslate) 的 **豆包网页翻译（Doubao Web）** 插件

[![CI](https://github.com/Aliesz-I/STranslate.Plugin.Translate.DoubaoWeb/actions/workflows/ci.yml/badge.svg)](https://github.com/Aliesz-I/STranslate.Plugin.Translate.DoubaoWeb/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/Aliesz-I/STranslate.Plugin.Translate.DoubaoWeb)](https://github.com/Aliesz-I/STranslate.Plugin.Translate.DoubaoWeb/releases)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4)](https://dotnet.microsoft.com/download)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

简体中文 | [English](./README_EN.md)

</div>

基于 [豆包](https://www.doubao.com) 网页端翻译接口，支持在 **豆包翻译**、**豆包 · 火山翻译** 与 **豆包 · 微软翻译** 三个内置引擎间自由切换。内置 Edge WebView2 无痕登录窗口一键提取 Cookie，并保留手动粘贴兜底。

## 界面预览

### 翻译效果

<p align="center">
  <img src="docs/assets/translate-demo.png" alt="翻译效果" width="520" />
</p>

### 设置页

<p align="center">
  <img src="docs/assets/settings.png" alt="设置页" width="760" />
</p>

## 功能

- **三引擎切换**：支持 `豆包翻译`、`豆包 · 火山翻译`、`豆包 · 微软翻译`
- **混合自动回退**：源语言为「自动」且目标为 20 个主流语种时走流式 SSE 接口（逐段实时输出 + 缺失段自动补翻）；手动指定源语言或翻译其余 13 种语言（粤语、印地语、乌克兰语、波斯语、瑞典语、挪威语、高棉语、蒙古语、乌兹别克语、维吾尔语等）时自动切换全语种接口以精确传递源语言，**完整覆盖 STranslate 全部 33 种语言**
- **无痕登录提取 Cookie**：点击「登录获取」以 Edge WebView2 无痕模式打开 `https://www.doubao.com`，扫码登录完成后自动提取 `doubao.com` 域 Cookie 并清理临时缓存；同时支持手动粘贴整段 `Cookie:` 请求头
- **进阶排版与保护**：默认按空行分段（保留段落内单换行上下文，适合文章与 PDF 摘录），可在高级选项中切换「逐行拆分」（适合列表、日志与字幕）；源语言为自动时支持同语种保留原文
- **稳定性与隐私保护**：内置 `/alice/user/launch` 会话初始化与过期重连、瞬时网络错误与限流自动重试、错误信息自动脱敏 Cookie
- **界面语言**：简体中文、English

## 安装

1. 前往 [Releases](https://github.com/Aliesz-I/STranslate.Plugin.Translate.DoubaoWeb/releases) 下载最新的 `STranslate.Plugin.Translate.DoubaoWeb.spkg`
2. 打开 STranslate，进入 **设置 > 插件**，导入或拖入 `.spkg` 文件
3. 在 **翻译服务** 中添加 **豆包网页翻译**
4. 点击 **登录获取**，在无痕窗口中登录豆包账号（扫码最快捷），登录成功后会自动回填 Cookie 并关闭窗口
   - 若系统未安装 Edge WebView2 运行时，可点击 **打开网页** 在浏览器登录后按 `F12 > Network` 复制 `www.doubao.com` 请求头中的 `Cookie` 手动粘贴
5. 点击 **校验**，确认显示「验证成功」即可开始翻译

## 配置说明

### 翻译引擎

| 引擎 | 说明 |
| :--- | :--- |
| `豆包翻译`（默认） | 豆包网页端默认大模型翻译引擎 |
| `豆包 · 火山翻译` | 豆包内置火山引擎翻译通道 |
| `豆包 · 微软翻译` | 豆包内置微软翻译通道 |

> 如需在翻译结果面板同时对比多个引擎，可在 STranslate 中多次添加「豆包网页翻译」服务实例并分别选择不同引擎。

### 高级选项

| 参数 | 默认值 | 说明 |
| :--- | :--- | :--- |
| 多行分段方式 | `按空行分段` | 按空行分段保留段内单换行上下文（适合文章 / PDF）；切换「逐行拆分」后每行独立翻译并严格对齐（适合列表 / 日志 / 字幕） |
| 同语种保留原文 | 开启 | 仅源语言为「自动」时生效；当服务端检测到原文与目标语言一致时保留原文，避免多余改写 |

## 隐私与安全说明

- 登录窗口全程启用 WebView2 无痕模式（`IsInPrivateModeEnabled = true`），仅读取 `doubao.com` 域名下的 Cookie，关闭窗口后自动清理临时缓存目录，不会读取本机 Chrome / Edge 等浏览器的任何数据。
- Cookie 仅保存在本机 STranslate 插件配置目录中，且仅发送至 `https://www.doubao.com`，绝不上传至任何第三方服务器；日志与错误提示均自动对 Cookie 进行脱敏处理。

## 常见问题

- **提示「豆包登录已失效或未登录」**：账号登录态已过期，在设置页重新点击「登录获取」扫码刷新 Cookie 即可。
- **提示「未检测到系统 Edge WebView2 运行时」**：极少数精简版 Windows 移除了系统 Edge WebView2 组件，可点击「打开网页」在浏览器中登录豆包后手动复制 `Cookie` 粘贴进输入框。
- **使用风险说明**：本插件调用的是豆包网页端非公开接口，若未来豆包调整接口协议、风控规则或登录策略，可能需要随版本更新跟进适配。

## 从源码构建与测试

需要 Windows 环境与 [.NET 10 SDK](https://dotnet.microsoft.com/download)：

```powershell
# 编译 Release 并自动生成 .spkg
dotnet build STranslate.Plugin.Translate.DoubaoWeb.sln -c Release

# 运行单元测试
dotnet test STranslate.Plugin.Translate.DoubaoWeb.sln -c Release --no-build
```

构建完成后，插件包输出在：

```text
.artifacts/plugins/STranslate.Plugin.Translate.DoubaoWeb.spkg
```
