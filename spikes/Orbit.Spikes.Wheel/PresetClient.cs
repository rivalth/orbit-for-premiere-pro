using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Orbit.Spikes.Core;

namespace Orbit.Spikes.Wheel;

/// <summary>
/// Asks the bridge to apply an effect preset. The bridge parses the .prfpset and the
/// UXP plugin creates the effects, so this works the same on Windows and in Mac mock mode.
/// </summary>
public sealed class PresetClient(SpikeLog log)
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(70) };

    public async Task ApplyAsync(string presetName)
    {
        if (!File.Exists(SpikeFiles.BridgeTokenFile))
        {
            log.Write($"preset: bridge is not running (no {SpikeFiles.BridgeTokenFile}). Start Orbit.Spikes.Bridge and connect the panel.");
            return;
        }
        var lines = await File.ReadAllLinesAsync(SpikeFiles.BridgeTokenFile);
        if (lines.Length < 2)
        {
            log.Write("preset: bridge token file is incomplete; restart the bridge.");
            return;
        }
        using var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{lines[0].Trim()}/wheel/preset")
        {
            Content = JsonContent.Create(new { name = presetName }),
        };
        request.Headers.Add("X-Orbit-Token", lines[1].Trim());
        var started = DateTime.UtcNow;
        try
        {
            using var response = await Http.SendAsync(request);
            var body = await response.Content.ReadAsStringAsync();
            var ms = (DateTime.UtcNow - started).TotalMilliseconds;
            if (response.IsSuccessStatusCode)
                log.Write($"preset: '{presetName}' applied in {ms:0} ms (details in the bridge log)");
            else
                log.Write($"preset: '{presetName}' FAILED ({(int)response.StatusCode}): {(string?)JsonNode.Parse(body)?["error"] ?? body}");
        }
        catch (Exception ex)
        {
            log.Write($"preset: could not reach the bridge: {ex.Message}");
        }
    }
}
