using System.Text.Json.Nodes;
using Orbit.Beats.Audio;
using Orbit.Beats.Service;
using Xunit;

namespace Orbit.Beats.Tests;

public class ServiceTests
{
    [Fact]
    public async Task Json_request_from_the_panel_returns_timeline_markers_and_caches()
    {
        var song = Synth.DrumLoop(120, 20);
        var path = Path.Combine(Path.GetTempPath(), $"orbit-test-{Guid.NewGuid():N}.wav");
        WavFile.Write16(path, song.Audio.SampleRate, song.Audio.Samples);
        try
        {
            var service = new BeatService();
            // Exactly what the UXP panel sends: camelCase, enums as strings.
            var request = JsonNode.Parse($$"""
                {
                  "mediaPath": {{System.Text.Json.JsonSerializer.Serialize(path)}},
                  "analysis": { "focus": "low", "beatsPerBar": 4 },
                  "markers": { "source": "bars", "offsetMs": 0, "colorIndex": 3 },
                  "clip": { "startSeconds": 100, "inPointSeconds": 0.4, "outPointSeconds": 10.4, "speed": 1 }
                }
                """);
            var first = await service.HandleAsync(request, TestContext.Current.CancellationToken);
            Assert.NotNull(first);
            Assert.False((bool)first!["analysis"]!["cached"]!);
            Assert.InRange((double)first["analysis"]!["bpm"]!, 119, 121);
            var markers = first["markers"]!.AsArray();
            Assert.Equal(5, markers.Count); // bars at 0.5, 2.5, 4.5, 6.5, 8.5 s → timeline 100.1, 102.1, ...
            Assert.InRange((double)markers[0]!["t"]!, 100.08, 100.12);
            Assert.Equal("downbeat", (string?)markers[0]!["kind"]);

            var second = await service.HandleAsync(request, TestContext.Current.CancellationToken);
            Assert.True((bool)second!["analysis"]!["cached"]!);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Missing_media_path_is_an_error()
    {
        var service = new BeatService();
        await Assert.ThrowsAnyAsync<Exception>(() => service.HandleAsync(JsonNode.Parse("""{ "mediaPath": "" }"""), TestContext.Current.CancellationToken));
    }
}
