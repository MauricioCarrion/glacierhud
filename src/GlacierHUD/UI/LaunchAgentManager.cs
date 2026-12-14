using System.Diagnostics;
using System.Security;

namespace GlacierHUD.UI;

public static class LaunchAgentManager
{
    public const string AgentLabel = "com.glacierhud.cooler";

    public static string PlistPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        "Library", "LaunchAgents", $"{AgentLabel}.plist");

    public static bool IsInstalled => File.Exists(PlistPath);

    public static (bool Success, string Message) Install()
    {
        try
        {
            string? dir = Path.GetDirectoryName(PlistPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            var programArgs = ResolveLaunchArguments();
            string argsXml = string.Join("\n", programArgs.Select(a => $"        <string>{SecurityElement.Escape(a)}</string>"));

            string logDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Library", "Logs");
            Directory.CreateDirectory(logDir);
            string logPath = Path.Combine(logDir, "GlacierHUD.log");

            string plist = $"""
                <?xml version="1.0" encoding="UTF-8"?>
                <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
                <plist version="1.0">
                <dict>
                    <key>Label</key>
                    <string>{AgentLabel}</string>
                    <key>ProgramArguments</key>
                    <array>
                {argsXml}
                    </array>
                    <key>RunAtLoad</key>
                    <true/>
                    <key>KeepAlive</key>
                    <dict>
                        <key>SuccessfulExit</key>
                        <false/>
                    </dict>
                    <key>ProcessType</key>
                    <string>Interactive</string>
                    <key>StandardOutPath</key>
                    <string>{SecurityElement.Escape(logPath)}</string>
                    <key>StandardErrorPath</key>
                    <string>{SecurityElement.Escape(logPath)}</string>
                </dict>
                </plist>
                """;

            File.WriteAllText(PlistPath, plist);
            return (true, $"LaunchAgent instalado em {PlistPath}");
        }
        catch (Exception ex)
        {
            return (false, $"Erro ao instalar LaunchAgent: {ex.Message}");
        }
    }

    public static (bool Success, string Message) Uninstall()
    {
        try
        {
            if (File.Exists(PlistPath))
                File.Delete(PlistPath);
            return (true, "LaunchAgent removido");
        }
        catch (Exception ex)
        {
            return (false, $"Erro ao remover LaunchAgent: {ex.Message}");
        }
    }

    private static string[] ResolveLaunchArguments()
    {
        string? processPath = Environment.ProcessPath;
        if (!string.IsNullOrEmpty(processPath))
        {
            // Running as apphost executable (e.g. inside GlacierHUD.app/Contents/MacOS/GlacierHUD or published binary)
            if (!Path.GetFileName(processPath).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            {
                return [processPath];
            }

            // Running via `dotnet GlacierHUD.dll`
            string dllPath = Path.Combine(AppContext.BaseDirectory, "GlacierHUD.dll");
            return [processPath, dllPath];
        }

        string fallback = Path.Combine(AppContext.BaseDirectory, "GlacierHUD");
        return [fallback];
    }
}
