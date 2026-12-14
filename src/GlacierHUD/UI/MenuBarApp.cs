using System.Runtime.InteropServices;
using System.Text.Json;
using GlacierHUD.Hardware;
using GlacierHUD.Hid;
using GlacierHUD.Models;
using GlacierHUD.Native;

namespace GlacierHUD.UI;

internal sealed class AppSettings
{
    public bool UseFahrenheit { get; set; }
    public bool ShowGpuInBar { get; set; }
}

public sealed class MenuBarApp : IDisposable
{
    private const double NSVariableStatusItemLength = -1.0;
    private const nint NSApplicationActivationPolicyAccessory = 1;
    private const nint NSControlStateValueOff = 0;
    private const nint NSControlStateValueOn = 1;
    private const nint NSImageLeft = 2;

    private static MenuBarApp? _instance;

    // Keep static references so GC never collects native ObjC callbacks
    private static readonly ObjCRuntime.ObjCActionCallback _tickCb = OnTickCallback;
    private static readonly ObjCRuntime.ObjCActionCallback _toggleUnitCb = OnToggleUnitCallback;
    private static readonly ObjCRuntime.ObjCActionCallback _toggleGpuBarCb = OnToggleGpuBarCallback;
    private static readonly ObjCRuntime.ObjCActionCallback _toggleLoginCb = OnToggleLoginCallback;
    private static readonly ObjCRuntime.ObjCActionCallback _reconnectCb = OnReconnectCallback;
    private static readonly ObjCRuntime.ObjCActionCallback _quitCb = OnQuitCallback;

    private readonly HardwareMonitor _monitor = new();
    private readonly Hcf300HidDevice _cooler = new();
    private readonly AppSettings _settings;

    private nint _nsApp;
    private nint _delegateObj;
    private nint _statusItem;
    private nint _statusButton;
    private nint _timer;

    // Menu items updated every second
    private nint _itemStatus;
    private nint _itemCpu;
    private nint _itemGpu;
    private nint _itemRam;
    private nint _itemFan;
    private nint _itemUnit;
    private nint _itemGpuBar;
    private nint _itemLaunchAtLogin;

    private bool _disposed;

    public MenuBarApp()
    {
        _settings = LoadSettings();
    }

    public void Run()
    {
        _instance = this;
        ObjCRuntime.EnsureFrameworksLoaded();

        // Pool for startup allocations
        nint pool = ObjCRuntime.AllocInit("NSAutoreleasePool");

        nint nsAppClass = ObjCRuntime.objc_getClass("NSApplication");
        _nsApp = ObjCRuntime.Send(nsAppClass, ObjCRuntime.sel_registerName("sharedApplication"));
        ObjCRuntime.SendVoidLong(_nsApp, ObjCRuntime.sel_registerName("setActivationPolicy:"), NSApplicationActivationPolicyAccessory);

        _delegateObj = CreateDelegateObject();
        SetupStatusBarAndMenu();

        // Perform initial read + send immediately
        UpdateTick();

        // Schedule 1.0s repeating NSTimer on NSRunLoopCommonModes (keeps updating even while menu is open!)
        nint timerClass = ObjCRuntime.objc_getClass("NSTimer");
        _timer = ObjCRuntime.SendTimer(
            timerClass,
            ObjCRuntime.sel_registerName("timerWithTimeInterval:target:selector:userInfo:repeats:"),
            1.0,
            _delegateObj,
            ObjCRuntime.sel_registerName("onTick:"),
            0,
            true);

        nint runLoop = ObjCRuntime.Send(ObjCRuntime.objc_getClass("NSRunLoop"), ObjCRuntime.sel_registerName("mainRunLoop"));
        ObjCRuntime.SendVoidPtrPtr(
            runLoop,
            ObjCRuntime.sel_registerName("addTimer:forMode:"),
            _timer,
            ObjCRuntime.GetNSRunLoopCommonModes());

        ObjCRuntime.SendVoid(pool, ObjCRuntime.sel_registerName("drain"));

        // Enter native Cocoa event loop (blocks until Quit)
        ObjCRuntime.SendVoid(_nsApp, ObjCRuntime.sel_registerName("run"));
    }

    private nint CreateDelegateObject()
    {
        nint nsObject = ObjCRuntime.objc_getClass("NSObject");
        nint cls = ObjCRuntime.objc_getClass("GlacierHudMenuDelegate");
        if (cls == 0)
        {
            cls = ObjCRuntime.objc_allocateClassPair(nsObject, "GlacierHudMenuDelegate", 0);
            RegisterAction(cls, "onTick:", _tickCb);
            RegisterAction(cls, "toggleUnit:", _toggleUnitCb);
            RegisterAction(cls, "toggleGpuBar:", _toggleGpuBarCb);
            RegisterAction(cls, "toggleLaunchAtLogin:", _toggleLoginCb);
            RegisterAction(cls, "reconnectCooler:", _reconnectCb);
            RegisterAction(cls, "quitApp:", _quitCb);
            ObjCRuntime.objc_registerClassPair(cls);
        }

        nint obj = ObjCRuntime.Send(cls, ObjCRuntime.sel_registerName("alloc"));
        return ObjCRuntime.Send(obj, ObjCRuntime.sel_registerName("init"));
    }

    private static void RegisterAction(nint cls, string selectorName, ObjCRuntime.ObjCActionCallback cb)
    {
        nint sel = ObjCRuntime.sel_registerName(selectorName);
        nint imp = Marshal.GetFunctionPointerForDelegate(cb);
        ObjCRuntime.class_addMethod(cls, sel, imp, "v@:@");
    }

    private void SetupStatusBarAndMenu()
    {
        nint statusBarClass = ObjCRuntime.objc_getClass("NSStatusBar");
        nint systemBar = ObjCRuntime.Send(statusBarClass, ObjCRuntime.sel_registerName("systemStatusBar"));
        _statusItem = ObjCRuntime.SendDouble(
            systemBar,
            ObjCRuntime.sel_registerName("statusItemWithLength:"),
            NSVariableStatusItemLength);
        ObjCRuntime.Send(_statusItem, ObjCRuntime.sel_registerName("retain"));

        _statusButton = ObjCRuntime.Send(_statusItem, ObjCRuntime.sel_registerName("button"));

        // Optional SF Symbol icon (macOS 11+)
        nint nsImageClass = ObjCRuntime.objc_getClass("NSImage");
        nint symName = ObjCRuntime.CreateNSString("thermometer.medium");
        nint accessibility = ObjCRuntime.CreateNSString("GlacierHUD");
        nint img = ObjCRuntime.SendPtrPtr(
            nsImageClass,
            ObjCRuntime.sel_registerName("imageWithSystemSymbolName:accessibilityDescription:"),
            symName,
            accessibility);
        if (img != 0)
        {
            ObjCRuntime.SendVoidBool(img, ObjCRuntime.sel_registerName("setTemplate:"), true);
            ObjCRuntime.SendVoidPtr(_statusButton, ObjCRuntime.sel_registerName("setImage:"), img);
            ObjCRuntime.SendVoidLong(_statusButton, ObjCRuntime.sel_registerName("setImagePosition:"), NSImageLeft);
        }

        SetButtonTitle(" --°C");

        // Build NSMenu
        nint menu = ObjCRuntime.AllocInit("NSMenu");
        ObjCRuntime.SendVoidBool(menu, ObjCRuntime.sel_registerName("setAutoenablesItems:"), false);

        _itemStatus = AddInfoItem(menu, "GlacierHUD: Conectando...");
        AddSeparator(menu);

        _itemCpu = AddInfoItem(menu, "CPU: --°C  |  --%  |  -- W");
        _itemGpu = AddInfoItem(menu, "GPU: --°C  |  --%");
        _itemRam = AddInfoItem(menu, "RAM: --%");
        _itemFan = AddInfoItem(menu, "Fan: -- RPM");
        AddSeparator(menu);

        _itemUnit = AddActionItem(menu, "Exibir em Fahrenheit (°F)", "toggleUnit:", "");
        SetItemState(_itemUnit, _settings.UseFahrenheit);

        _itemGpuBar = AddActionItem(menu, "Mostrar GPU na barra superior", "toggleGpuBar:", "");
        SetItemState(_itemGpuBar, _settings.ShowGpuInBar);

        _itemLaunchAtLogin = AddActionItem(menu, "Iniciar com o macOS", "toggleLaunchAtLogin:", "");
        SetItemState(_itemLaunchAtLogin, LaunchAgentManager.IsInstalled);

        AddActionItem(menu, "Reconectar Cooler USB", "reconnectCooler:", "r");
        AddSeparator(menu);

        AddActionItem(menu, "Sair do GlacierHUD", "quitApp:", "q");

        ObjCRuntime.SendVoidPtr(_statusItem, ObjCRuntime.sel_registerName("setMenu:"), menu);
    }

    private nint AddInfoItem(nint menu, string title)
    {
        nint item = CreateMenuItem(title, 0, "");
        ObjCRuntime.SendVoidBool(item, ObjCRuntime.sel_registerName("setEnabled:"), false);
        ObjCRuntime.SendVoidPtr(menu, ObjCRuntime.sel_registerName("addItem:"), item);
        return item;
    }

    private nint AddActionItem(nint menu, string title, string selectorName, string keyEquiv)
    {
        nint sel = ObjCRuntime.sel_registerName(selectorName);
        nint item = CreateMenuItem(title, sel, keyEquiv);
        ObjCRuntime.SendVoidPtr(item, ObjCRuntime.sel_registerName("setTarget:"), _delegateObj);
        ObjCRuntime.SendVoidPtr(menu, ObjCRuntime.sel_registerName("addItem:"), item);
        return item;
    }

    private static void AddSeparator(nint menu)
    {
        nint sep = ObjCRuntime.Send(ObjCRuntime.objc_getClass("NSMenuItem"), ObjCRuntime.sel_registerName("separatorItem"));
        ObjCRuntime.SendVoidPtr(menu, ObjCRuntime.sel_registerName("addItem:"), sep);
    }

    private static nint CreateMenuItem(string title, nint actionSel, string keyEquiv)
    {
        nint cls = ObjCRuntime.objc_getClass("NSMenuItem");
        nint obj = ObjCRuntime.Send(cls, ObjCRuntime.sel_registerName("alloc"));
        return ObjCRuntime.SendPtrPtrPtr(
            obj,
            ObjCRuntime.sel_registerName("initWithTitle:action:keyEquivalent:"),
            ObjCRuntime.CreateNSString(title),
            actionSel,
            ObjCRuntime.CreateNSString(keyEquiv));
    }

    private void UpdateTick()
    {
        nint pool = ObjCRuntime.AllocInit("NSAutoreleasePool");
        try
        {
            SystemMetrics m = _monitor.Sample();
            bool sent = _cooler.SendMetrics(m, _settings.UseFahrenheit);

            string unit = _settings.UseFahrenheit ? "°F" : "°C";
            double cpuT = _settings.UseFahrenheit ? SystemMetrics.ToFahrenheit(m.CpuTempC) : m.CpuTempC;
            double gpuT = _settings.UseFahrenheit ? SystemMetrics.ToFahrenheit(m.GpuTempC) : m.GpuTempC;
            double brdT = _settings.UseFahrenheit ? SystemMetrics.ToFahrenheit(m.BoardTempC) : m.BoardTempC;

            // Menu bar button title
            string barText = _settings.ShowGpuInBar && m.GpuTempC > 0
                ? $" {Math.Round(cpuT):0}{unit} · {Math.Round(gpuT):0}{unit}"
                : $" {Math.Round(cpuT):0}{unit}";
            if (!sent)
                barText += " !";
            SetButtonTitle(barText);

            // Dropdown info lines
            string statusLine = sent
                ? $"GlacierHUD: Conectado ({_cooler.OutputReportSize}B HID)"
                : $"GlacierHUD: Desconectado ({_cooler.LastError ?? "aguardando USB"})";
            SetItemTitle(_itemStatus, statusLine);

            string cpuPowerPart = m.CpuPowerWatts > 0 ? $"  |  {m.CpuPowerWatts:0} W" : "";
            SetItemTitle(_itemCpu, $"CPU: {Math.Round(cpuT):0}{unit}  |  {Math.Round(m.CpuUsagePercent):0}%{cpuPowerPart}");

            string gpuExtra = m.GpuFanRpm > 0 ? $"  |  {m.GpuFanRpm} RPM" : "";
            SetItemTitle(_itemGpu, m.GpuTempC > 0
                ? $"GPU: {Math.Round(gpuT):0}{unit}  |  {Math.Round(m.GpuUsagePercent):0}%{gpuExtra}"
                : $"GPU: --{unit}  |  {Math.Round(m.GpuUsagePercent):0}%");

            SetItemTitle(_itemRam, m.MemoryTotalGb > 0
                ? $"RAM: {Math.Round(m.MemoryUsagePercent):0}%  ({m.MemoryUsedGb:0.0} / {m.MemoryTotalGb:0.0} GB)"
                : $"RAM: {Math.Round(m.MemoryUsagePercent):0}%");

            string fanText = m.FanRpm > 0 ? $"Fan: {m.FanRpm} RPM" : "Fan: -- RPM";
            if (m.BoardTempC > 0)
                fanText += $"  |  Placa: {Math.Round(brdT):0}{unit}";
            SetItemTitle(_itemFan, fanText);
        }
        catch (Exception ex)
        {
            SetItemTitle(_itemStatus, $"Erro: {ex.Message}");
        }
        finally
        {
            ObjCRuntime.SendVoid(pool, ObjCRuntime.sel_registerName("drain"));
        }
    }

    private void SetButtonTitle(string title)
    {
        if (_statusButton == 0) return;
        ObjCRuntime.SendVoidPtr(_statusButton, ObjCRuntime.sel_registerName("setTitle:"), ObjCRuntime.CreateNSString(title));
    }

    private static void SetItemTitle(nint item, string title)
    {
        if (item == 0) return;
        ObjCRuntime.SendVoidPtr(item, ObjCRuntime.sel_registerName("setTitle:"), ObjCRuntime.CreateNSString(title));
    }

    private static void SetItemState(nint item, bool on)
    {
        if (item == 0) return;
        ObjCRuntime.SendVoidLong(item, ObjCRuntime.sel_registerName("setState:"), on ? NSControlStateValueOn : NSControlStateValueOff);
    }

    private static void OnTickCallback(nint self, nint cmd, nint sender)
        => _instance?.UpdateTick();

    private static void OnToggleUnitCallback(nint self, nint cmd, nint sender)
    {
        if (_instance == null) return;
        _instance._settings.UseFahrenheit = !_instance._settings.UseFahrenheit;
        SetItemState(_instance._itemUnit, _instance._settings.UseFahrenheit);
        SaveSettings(_instance._settings);
        _instance.UpdateTick();
    }

    private static void OnToggleGpuBarCallback(nint self, nint cmd, nint sender)
    {
        if (_instance == null) return;
        _instance._settings.ShowGpuInBar = !_instance._settings.ShowGpuInBar;
        SetItemState(_instance._itemGpuBar, _instance._settings.ShowGpuInBar);
        SaveSettings(_instance._settings);
        _instance.UpdateTick();
    }

    private static void OnToggleLoginCallback(nint self, nint cmd, nint sender)
    {
        if (_instance == null) return;
        if (LaunchAgentManager.IsInstalled)
            LaunchAgentManager.Uninstall();
        else
            LaunchAgentManager.Install();

        SetItemState(_instance._itemLaunchAtLogin, LaunchAgentManager.IsInstalled);
    }

    private static void OnReconnectCallback(nint self, nint cmd, nint sender)
    {
        if (_instance == null) return;
        _instance._cooler.TryConnect();
        _instance.UpdateTick();
    }

    private static void OnQuitCallback(nint self, nint cmd, nint sender)
    {
        if (_instance == null) return;
        if (_instance._timer != 0)
        {
            ObjCRuntime.SendVoid(_instance._timer, ObjCRuntime.sel_registerName("invalidate"));
            _instance._timer = 0;
        }
        _instance._cooler.Dispose();
        _instance._monitor.Dispose();
        ObjCRuntime.SendVoidPtr(_instance._nsApp, ObjCRuntime.sel_registerName("terminate:"), 0);
    }

    private static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        "Library", "Application Support", "GlacierHUD", "config.json");

    private static AppSettings LoadSettings()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                string json = File.ReadAllText(SettingsPath);
                return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
            }
        }
        catch { }
        return new AppSettings();
    }

    private static void SaveSettings(AppSettings settings)
    {
        try
        {
            string? dir = Path.GetDirectoryName(SettingsPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _cooler.Dispose();
        _monitor.Dispose();
    }
}
