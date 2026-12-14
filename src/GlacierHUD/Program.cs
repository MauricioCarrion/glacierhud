using GlacierHUD.Hardware;
using GlacierHUD.Hid;
using GlacierHUD.Models;
using GlacierHUD.UI;

if (!OperatingSystem.IsMacOS())
{
    Console.Error.WriteLine("GlacierHUD foi feito para macOS (IOKit / AppleSMC / AppKit).");
    return 1;
}

if (args.Contains("--help") || args.Contains("-h"))
{
    Console.WriteLine("""
        GlacierHUD — macOS Menu Bar & Display Controller (Husky Freezy HKCF300 / HCF300)

        Uso:
          GlacierHUD                   Inicia o app na Menu Bar do macOS (padrão)
          GlacierHUD --cli             Executa no terminal enviando dados a cada 1s
          GlacierHUD --once            Lê sensores, envia 1 pacote ao cooler e sai
          GlacierHUD --install-agent   Instala o LaunchAgent (iniciar com o macOS)
          GlacierHUD --uninstall-agent Remove o LaunchAgent
          GlacierHUD --fahrenheit      Usa Fahrenheit (junto com --cli ou --once)
        """);
    return 0;
}

if (args.Contains("--install-agent"))
{
    var (ok, msg) = LaunchAgentManager.Install();
    Console.WriteLine(msg);
    return ok ? 0 : 1;
}

if (args.Contains("--uninstall-agent"))
{
    var (ok, msg) = LaunchAgentManager.Uninstall();
    Console.WriteLine(msg);
    return ok ? 0 : 1;
}

bool useFahrenheit = args.Contains("--fahrenheit");

if (args.Contains("--once") || args.Contains("--cli"))
{
    bool once = args.Contains("--once");
    using var monitor = new HardwareMonitor();
    using var cooler = new Hcf300HidDevice();

    // Short delay so Mach CPU delta has a non-zero baseline
    Thread.Sleep(250);

    using var cts = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

    Console.WriteLine($"GlacierHUD CLI — AppleSMC: {(monitor.IsSmcAvailable ? "OK" : "indisponível")}");
    if (!once)
        Console.WriteLine("Pressione Ctrl+C para parar.\n");

    while (!cts.IsCancellationRequested)
    {
        SystemMetrics m = monitor.Sample();
        bool ok = cooler.SendMetrics(m, useFahrenheit);
        byte[] payload = m.ToHidPayload(useFahrenheit);

        string unit = useFahrenheit ? "°F" : "°C";
        double cpuT = useFahrenheit ? SystemMetrics.ToFahrenheit(m.CpuTempC) : m.CpuTempC;
        double gpuT = useFahrenheit ? SystemMetrics.ToFahrenheit(m.GpuTempC) : m.GpuTempC;

        string status = ok
            ? $"HID OK ({cooler.OutputReportSize}B -> {BitConverter.ToString(payload)})"
            : $"HID ERRO ({cooler.LastError})";

        Console.WriteLine(
            $"[{DateTime.Now:HH:mm:ss}] CPU: {cpuT:0.0}{unit} ({m.CpuUsagePercent:0.0}%, {m.CpuPowerWatts:0.0}W) | " +
            $"GPU: {gpuT:0.0}{unit} ({m.GpuUsagePercent:0.0}%) | " +
            $"RAM: {m.MemoryUsagePercent:0.0}% ({m.MemoryUsedGb:0.0}/{m.MemoryTotalGb:0.0} GB) | " +
            $"Fan: {m.FanRpm} RPM | {status}");

        if (once)
            return ok ? 0 : 1;

        try { await Task.Delay(1000, cts.Token); }
        catch (TaskCanceledException) { break; }
    }

    return 0;
}

// Default: Native macOS Menu Bar app
using var app = new MenuBarApp();
app.Run();
return 0;
