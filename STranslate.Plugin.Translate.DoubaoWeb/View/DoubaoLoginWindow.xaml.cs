using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace STranslate.Plugin.Translate.DoubaoWeb.View;

public partial class DoubaoLoginWindow : Window
{
    private readonly IPluginContext _context;
    private readonly DispatcherTimer _pollTimer;
    private string? _userDataFolder;
    private bool _isExtracting;
    private bool _isClosing;

    public string? CapturedCookie { get; private set; }

    public string? ErrorMessage { get; private set; }

    public DoubaoLoginWindow(IPluginContext context)
    {
        _context = context;
        InitializeComponent();

        try
        {
            _context.ApplyTheme(this);
        }
        catch
        {
            // Ignore theme sync failures outside full host
        }

        _pollTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(1500)
        };
        _pollTimer.Tick += OnPollTimerTick;

        Loaded += OnWindowLoaded;
        Closed += OnWindowClosed;
    }

    private async void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            TryConfigureWebView2LoaderPath();

            var runtimeVersion = CoreWebView2Environment.GetAvailableBrowserVersionString();
            if (string.IsNullOrWhiteSpace(runtimeVersion))
            {
                FailAndClose(GetLocalized(
                    "STranslate_Plugin_Translate_DoubaoWeb_LoginWindow_NoRuntime",
                    "未检测到系统 Edge WebView2 运行时，请改用手动粘贴 Cookie"));
                return;
            }

            var cacheRoot = !string.IsNullOrWhiteSpace(_context.MetaData.PluginCacheDirectoryPath)
                ? _context.MetaData.PluginCacheDirectoryPath
                : Path.Combine(Path.GetTempPath(), "STranslate.Plugin.Translate.DoubaoWeb");

            _userDataFolder = Path.Combine(cacheRoot, "WebView2Login", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_userDataFolder);

            var environment = await CoreWebView2Environment.CreateAsync(
                browserExecutableFolder: null,
                userDataFolder: _userDataFolder);

            if (_isClosing)
                return;

            var controllerOptions = environment.CreateCoreWebView2ControllerOptions();
            controllerOptions.IsInPrivateModeEnabled = true;

            await PART_WebView.EnsureCoreWebView2Async(environment, controllerOptions);

            if (_isClosing || PART_WebView.CoreWebView2 is null)
                return;

            PART_WebView.CoreWebView2.Settings.IsStatusBarEnabled = false;
            PART_WebView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
            PART_WebView.CoreWebView2.NavigationCompleted += OnNavigationCompleted;

            PART_StatusText.Text = GetLocalized(
                "STranslate_Plugin_Translate_DoubaoWeb_LoginWindow_Hint",
                "请在下方无痕窗口中登录豆包账号；检测到登录态后会自动提取 Cookie 并关闭，也可在登录后点击右侧按钮完成");
            PART_ConfirmBtn.IsEnabled = true;

            PART_WebView.CoreWebView2.Navigate(DoubaoWebProtocol.WebsiteUrl);
            _pollTimer.Start();
        }
        catch (Exception ex)
        {
            _context.Logger.LogError(ex, "Failed to initialize Doubao WebView2 login window");
            FailAndClose(GetLocalized(
                "STranslate_Plugin_Translate_DoubaoWeb_LoginWindow_InitFailed",
                "登录窗口启动失败，请确认已安装 Edge WebView2 运行时，或改用手动粘贴 Cookie"));
        }
    }

    private async void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (!_isClosing && e.IsSuccess)
            await TryAutoCaptureAsync();
    }

    private async void OnPollTimerTick(object? sender, EventArgs e)
    {
        if (!_isClosing)
            await TryAutoCaptureAsync();
    }

    private async Task TryAutoCaptureAsync()
    {
        if (_isExtracting || _isClosing || PART_WebView.CoreWebView2 is null)
            return;

        _isExtracting = true;
        try
        {
            var cookieHeader = await ReadDoubaoCookiesAsync();
            if (!DoubaoWebProtocol.HasLikelyAuthCookie(cookieHeader))
                return;

            _pollTimer.Stop();
            PART_StatusText.Text = GetLocalized(
                "STranslate_Plugin_Translate_DoubaoWeb_LoginWindow_Detected",
                "已检测到豆包登录态，正在提取 Cookie...");

            // 稍等片刻让登录跳转后的伴随 Cookie（如 ttwid / sessionid_ss）全部写入完成
            await Task.Delay(800);
            if (_isClosing || PART_WebView.CoreWebView2 is null)
                return;

            var finalCookie = await ReadDoubaoCookiesAsync();
            CapturedCookie = string.IsNullOrEmpty(finalCookie) ? cookieHeader : finalCookie;
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            _context.Logger.LogDebug(ex, "Polling Doubao login cookies failed");
        }
        finally
        {
            _isExtracting = false;
        }
    }

    private async void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        if (_isExtracting || _isClosing || PART_WebView.CoreWebView2 is null)
            return;

        _isExtracting = true;
        PART_ConfirmBtn.IsEnabled = false;
        try
        {
            var cookieHeader = await ReadDoubaoCookiesAsync();
            if (string.IsNullOrWhiteSpace(cookieHeader))
            {
                PART_StatusText.Text = GetLocalized(
                    "STranslate_Plugin_Translate_DoubaoWeb_LoginWindow_NoCookieYet",
                    "暂未读取到 doubao.com 的 Cookie，请先完成登录后再试");
                PART_ConfirmBtn.IsEnabled = true;
                return;
            }

            if (!DoubaoWebProtocol.HasLikelyAuthCookie(cookieHeader))
            {
                PART_StatusText.Text = GetLocalized(
                    "STranslate_Plugin_Translate_DoubaoWeb_LoginWindow_NotLoggedIn",
                    "暂未检测到豆包登录凭证，请先在页面内完成账号登录再点击提取");
                PART_ConfirmBtn.IsEnabled = true;
                return;
            }

            _pollTimer.Stop();
            CapturedCookie = cookieHeader;
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            _context.Logger.LogError(ex, "Failed to extract Doubao cookies manually");
            PART_StatusText.Text = GetLocalized(
                "STranslate_Plugin_Translate_DoubaoWeb_LoginWindow_ExtractFailed",
                "提取 Cookie 失败，请重试或改用手动粘贴");
            PART_ConfirmBtn.IsEnabled = true;
        }
        finally
        {
            _isExtracting = false;
        }
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private async Task<string> ReadDoubaoCookiesAsync()
    {
        var manager = PART_WebView.CoreWebView2?.CookieManager;
        if (manager is null)
            return string.Empty;

        var cookies = await manager.GetCookiesAsync(DoubaoWebProtocol.WebsiteUrl);
        var parts = new List<string>(cookies.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var cookie in cookies)
        {
            if (string.IsNullOrWhiteSpace(cookie.Name) || string.IsNullOrEmpty(cookie.Value))
                continue;

            var domain = (cookie.Domain ?? string.Empty).TrimStart('.');
            if (!domain.Equals("doubao.com", StringComparison.OrdinalIgnoreCase) &&
                !domain.EndsWith(".doubao.com", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (seen.Add(cookie.Name))
                parts.Add($"{cookie.Name}={cookie.Value}");
        }

        return DoubaoWebProtocol.NormalizeCookie(string.Join("; ", parts));
    }

    private void TryConfigureWebView2LoaderPath()
    {
        var arch = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X64 => "win-x64",
            Architecture.Arm64 => "win-arm64",
            Architecture.X86 => "win-x86",
            _ => "win-x64"
        };

        var baseDirs = new List<string>();
        if (!string.IsNullOrWhiteSpace(_context.MetaData.PluginDirectory))
            baseDirs.Add(_context.MetaData.PluginDirectory);

        var assemblyDir = Path.GetDirectoryName(typeof(DoubaoLoginWindow).Assembly.Location);
        if (!string.IsNullOrWhiteSpace(assemblyDir))
            baseDirs.Add(assemblyDir);

        foreach (var baseDir in baseDirs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var nativeDir = Path.Combine(baseDir, "runtimes", arch, "native");
            if (File.Exists(Path.Combine(nativeDir, "WebView2Loader.dll")))
            {
                try
                {
                    CoreWebView2Environment.SetLoaderDllFolderPath(nativeDir);
                }
                catch
                {
                    // SetLoaderDllFolderPath throws if WebView2Loader was already loaded earlier in this process
                }
                return;
            }

            if (File.Exists(Path.Combine(baseDir, "WebView2Loader.dll")))
            {
                try
                {
                    CoreWebView2Environment.SetLoaderDllFolderPath(baseDir);
                }
                catch
                {
                    // Ignore if already loaded
                }
                return;
            }
        }
    }

    private void FailAndClose(string message)
    {
        ErrorMessage = message;
        if (!_isClosing)
        {
            DialogResult = false;
            Close();
        }
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _isClosing = true;
        _pollTimer.Stop();
        _pollTimer.Tick -= OnPollTimerTick;

        try
        {
            if (PART_WebView.CoreWebView2 is not null)
                PART_WebView.CoreWebView2.NavigationCompleted -= OnNavigationCompleted;

            PART_WebView.Dispose();
        }
        catch
        {
            // Ignore disposal errors during window teardown
        }

        var folderToDelete = _userDataFolder;
        if (!string.IsNullOrWhiteSpace(folderToDelete))
            _ = CleanupUserDataFolderAsync(folderToDelete);
    }

    private static async Task CleanupUserDataFolderAsync(string folder)
    {
        for (var i = 0; i < 6; i++)
        {
            await Task.Delay(500);
            try
            {
                if (!Directory.Exists(folder))
                    return;

                Directory.Delete(folder, recursive: true);
                return;
            }
            catch
            {
                // WebView2 子进程退出时短暂占用文件锁，稍后重试
            }
        }
    }

    private string GetLocalized(string key, string fallback)
    {
        var translated = _context.GetTranslation(key);
        if (!string.IsNullOrWhiteSpace(translated) && !string.Equals(translated, key, StringComparison.Ordinal))
            return translated;

        return Application.Current?.TryFindResource(key) as string ?? fallback;
    }
}
