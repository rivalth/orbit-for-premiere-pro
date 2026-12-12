using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Orbit.Helper.Platform;

/// <summary>
/// Installs the Orbit panel (plugin\Orbit.ccx next to Orbit.exe) into Premiere Pro with
/// Adobe's Unified Plugin Installer Agent, the tool Creative Cloud itself uses for .ccx files.
///
/// Calling it directly instead of "opening" the .ccx means we get an exit code and its
/// output, so a failed install is reported instead of silently doing nothing.
/// https://developer.adobe.com/premiere-pro/uxp/plugins/distribution/install
/// </summary>
public static class PanelInstaller
{
    public const string PluginId = "io.github.rivalth.orbit";

    public sealed record Result(bool Ok, string Message, string Output);

    /// <summary>The .ccx shipped with this Orbit, or null (e.g. a development build).</summary>
    public static string? BundledCcx
    {
        get
        {
            var path = Path.Combine(AppContext.BaseDirectory, "plugin", "Orbit.ccx");
            return File.Exists(path) ? path : null;
        }
    }

    /// <summary>The unpacked panel's manifest.json next to Orbit.exe (for UXP Developer Tool), or null.</summary>
    public static string? UnpackedManifest
    {
        get
        {
            var path = Path.Combine(AppContext.BaseDirectory, "panel", "manifest.json");
            return File.Exists(path) ? path : null;
        }
    }

    /// <summary>UnifiedPluginInstallerAgent.exe, installed with the Creative Cloud desktop app.</summary>
    public static string? AgentPath
    {
        get
        {
            if (!OperatingSystem.IsWindows()) return null;
            foreach (var root in new[]
                     {
                         Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles),
                         Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFilesX86),
                     })
            {
                if (string.IsNullOrEmpty(root)) continue;
                var exe = Path.Combine(root, "Adobe", "Adobe Desktop Common", "RemoteComponents", "UPI",
                    "UnifiedPluginInstallerAgent", "UnifiedPluginInstallerAgent.exe");
                if (File.Exists(exe)) return exe;
            }
            return null;
        }
    }

    /// <summary>Asks the agent which UXP plugins are installed. Null when the agent is missing or fails.</summary>
    public static async Task<bool?> IsInstalledAsync(OrbitLog log)
    {
        var agent = AgentPath;
        if (agent is null) return null;
        var (exit, output) = await RunAsync(agent, "/list all", TimeSpan.FromSeconds(60));
        log.Write($"panel: UPIA /list exit {exit}: {Squash(output)}");
        if (exit is null) return null;
        return output.Contains(PluginId, StringComparison.OrdinalIgnoreCase)
               || output.Split('\n').Any(l => l.Contains("Orbit", StringComparison.Ordinal) && !l.Contains("Spike", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Installs (or updates) the panel. Tries as the current user first, then once with an admin prompt.</summary>
    public static async Task<Result> InstallAsync(OrbitLog log, string? ccx = null)
    {
        ccx ??= BundledCcx;
        if (ccx is null)
            return new Result(false, "Orbit.ccx bulunamadı. Orbit'i kurulum sihirbazıyla yeniden kurun.", "");
        var agent = AgentPath;
        if (agent is null)
        {
            return new Result(false,
                "Adobe Creative Cloud masaüstü uygulaması bulunamadı (UnifiedPluginInstallerAgent yok). " +
                "Creative Cloud'u kurup Premiere'i bir kez açtıktan sonra tekrar deneyin ya da paneli UXP Developer Tool ile yükleyin.", "");
        }

        var args = $"/install \"{ccx}\"";
        var (exit, output) = await RunAsync(agent, args, TimeSpan.FromMinutes(3));
        log.Write($"panel: UPIA {args} exit {exit}: {Squash(output)}");
        if (exit == 0 && await IsInstalledAsync(log) != false)
            return new Result(true, "Orbit paneli kuruldu. Premiere'i yeniden başlatın: Window > UXP Plugins > Orbit.", output);

        // Plugins that ask for network access may need admin rights to install (Adobe's docs).
        log.Write("panel: retrying the install with an administrator prompt");
        var elevated = await RunElevatedAsync(agent, args, TimeSpan.FromMinutes(3));
        log.Write($"panel: elevated UPIA exit {elevated?.ToString() ?? "cancelled/failed"}");
        var installed = await IsInstalledAsync(log);
        if (elevated == 0 || installed == true)
            return new Result(true, "Orbit paneli kuruldu. Premiere'i yeniden başlatın: Window > UXP Plugins > Orbit.", output);

        var detail = Squash(output);
        return new Result(false,
            $"Panel kurulamadı (kod {exit?.ToString() ?? "?"}{(elevated is null ? ", yönetici izni verilmedi" : $", yönetici olarak kod {elevated}")}). " +
            (detail.Length > 0 ? $"Ayrıntı: {detail}" : "Ayrıntı için günlüğe bakın."), output);
    }

    private static async Task<(int? Exit, string Output)> RunAsync(string exe, string args, TimeSpan timeout)
    {
        var psi = new ProcessStartInfo(exe, args)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(exe)!,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        try
        {
            using var p = Process.Start(psi);
            if (p is null) return (null, "process did not start");
            var stdout = p.StandardOutput.ReadToEndAsync();
            var stderr = p.StandardError.ReadToEndAsync();
            using var cts = new CancellationTokenSource(timeout);
            try { await p.WaitForExitAsync(cts.Token); }
            catch (OperationCanceledException)
            {
                try { p.Kill(entireProcessTree: true); } catch { /* gone */ }
                return (null, "timed out");
            }
            return (p.ExitCode, ((await stdout) + "\n" + (await stderr)).Trim());
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            return (null, ex.Message);
        }
    }

    private static async Task<int?> RunElevatedAsync(string exe, string args, TimeSpan timeout)
    {
        var psi = new ProcessStartInfo(exe, args)
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = Path.GetDirectoryName(exe)!,
        };
        try
        {
            using var p = Process.Start(psi);
            if (p is null) return null;
            using var cts = new CancellationTokenSource(timeout);
            await p.WaitForExitAsync(cts.Token);
            return p.ExitCode;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or OperationCanceledException)
        {
            // Win32Exception 1223: the user said no to the admin prompt.
            return null;
        }
    }

    private static string Squash(string s)
    {
        s = string.Join(" | ", s.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return s.Length <= 600 ? s : s[..600] + "...";
    }
}
