using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using STranslate.Plugin.Translate.DoubaoWeb.View;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;

namespace STranslate.Plugin.Translate.DoubaoWeb.ViewModel;

public partial class SettingsViewModel : ObservableObject, IDisposable
{
    private const int LoginStatusDurationMs = 6000;
    private const int MaxInlineErrorDetailLength = 120;

    private readonly IPluginContext _context;
    private readonly Settings _settings;
    private readonly Main _main;
    private bool _disposed;
    private int _loginStatusVersion;

    public SettingsViewModel(IPluginContext context, Settings settings, Main main)
    {
        _context = context;
        _settings = settings;
        _main = main;

        Cookie = _settings.Cookie;
        Engine = DoubaoWebProtocol.NormalizeEngine(_settings.Engine);
        SplitMode = DoubaoWebProtocol.NormalizeSplitMode(_settings.SplitMode);
        KeepOriginalOnSameLanguage = _settings.KeepOriginalOnSameLanguage;

        PropertyChanged += OnPropertyChanged;
    }

    [ObservableProperty] public partial string Cookie { get; set; }
    [ObservableProperty] public partial string Engine { get; set; }
    [ObservableProperty] public partial string SplitMode { get; set; }
    [ObservableProperty] public partial bool KeepOriginalOnSameLanguage { get; set; }

    [ObservableProperty] public partial string LoginStatus { get; set; } = string.Empty;
    [ObservableProperty] public partial bool IsLoginError { get; set; }

    [ObservableProperty] public partial string ValidateResult { get; set; } = string.Empty;
    [ObservableProperty] public partial bool IsValidateError { get; set; }
    [ObservableProperty] public partial string ValidateDetail { get; set; } = string.Empty;
    [ObservableProperty] public partial string ValidateDetailFull { get; set; } = string.Empty;

    partial void OnLoginStatusChanged(string value)
    {
        if (string.IsNullOrEmpty(value))
            return;

        _ = ClearLoginStatusLaterAsync(++_loginStatusVersion);
    }

    private async Task ClearLoginStatusLaterAsync(int version)
    {
        await Task.Delay(LoginStatusDurationMs);

        if (!_disposed && version == _loginStatusVersion)
        {
            LoginStatus = string.Empty;
            IsLoginError = false;
        }
    }

    private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(Cookie):
                _settings.Cookie = DoubaoWebProtocol.NormalizeCookie(Cookie);
                _main.ResetSession();
                break;
            case nameof(Engine):
                _settings.Engine = DoubaoWebProtocol.NormalizeEngine(Engine);
                break;
            case nameof(SplitMode):
                _settings.SplitMode = DoubaoWebProtocol.NormalizeSplitMode(SplitMode);
                break;
            case nameof(KeepOriginalOnSameLanguage):
                _settings.KeepOriginalOnSameLanguage = KeepOriginalOnSameLanguage;
                break;
            default:
                return;
        }

        _context.SaveSettingStorage<Settings>();
    }

    [RelayCommand]
    private void Login()
    {
        LoginStatus = string.Empty;
        IsLoginError = false;

        try
        {
            var window = new DoubaoLoginWindow(_context);
            var owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive)
                        ?? Application.Current?.MainWindow;
            if (owner is not null && owner != window && owner.IsLoaded)
                window.Owner = owner;

            var accepted = window.ShowDialog() == true;
            if (accepted && !string.IsNullOrWhiteSpace(window.CapturedCookie))
            {
                Cookie = window.CapturedCookie;
                IsLoginError = false;
                LoginStatus = GetLocalized(
                    "STranslate_Plugin_Translate_DoubaoWeb_Login_Success",
                    "已获取豆包 Cookie，建议点击下方「校验」确认连通");
                return;
            }

            if (!string.IsNullOrWhiteSpace(window.ErrorMessage))
            {
                IsLoginError = true;
                LoginStatus = window.ErrorMessage;
            }
        }
        catch (Exception ex)
        {
            _context.Logger.LogError(ex, "Failed to open Doubao login window");
            IsLoginError = true;
            LoginStatus = GetLocalized(
                "STranslate_Plugin_Translate_DoubaoWeb_LoginWindow_InitFailed",
                "登录窗口启动失败，请确认已安装 Edge WebView2 运行时，或改用手动粘贴 Cookie");
        }
    }

    [RelayCommand]
    private void OpenWebsite()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = DoubaoWebProtocol.WebsiteUrl,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _context.Logger.LogError(ex, "Failed to open Doubao website");
            IsLoginError = true;
            LoginStatus = GetLocalized(
                "STranslate_Plugin_Translate_DoubaoWeb_OpenWebsite_Failed",
                "无法自动打开浏览器，请手动访问 https://www.doubao.com");
        }
    }

    [RelayCommand]
    public async Task ValidateAsync()
    {
        ValidateResult = string.Empty;
        ValidateDetail = string.Empty;
        ValidateDetailFull = string.Empty;
        IsValidateError = false;

        try
        {
            await _main.ValidateApiAsync();

            IsValidateError = false;
            ValidateDetail = string.Empty;
            ValidateDetailFull = string.Empty;
            ValidateResult = _context.GetTranslation("ValidationSuccess");
        }
        catch (Exception ex)
        {
            var detail = DoubaoWebProtocol.FormatErrorMessage(ex, _context, _settings.Cookie);
            var singleLine = detail.Replace("\r", " ").Replace("\n", " ").Trim();

            IsValidateError = true;
            ValidateDetailFull = detail;
            ValidateDetail = singleLine.Length > MaxInlineErrorDetailLength
                ? singleLine[..MaxInlineErrorDetailLength] + "..."
                : singleLine;
            ValidateResult = _context.GetTranslation("ValidationFailure");
            _context.Logger.LogError(ex, _context.GetTranslation("ValidationFailure"));
        }
    }

    private string GetLocalized(string key, string fallback)
    {
        var translated = _context.GetTranslation(key);
        if (!string.IsNullOrWhiteSpace(translated) && !string.Equals(translated, key, StringComparison.Ordinal))
            return translated;

        return Application.Current?.TryFindResource(key) as string ?? fallback;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        PropertyChanged -= OnPropertyChanged;
    }
}
