using Orbit.Core.Input;
using Orbit.Core.Settings;
using Xunit;

namespace Orbit.Core.Tests;

public class SettingsTests
{
    [Fact]
    public void DefaultLayoutsAreAllValid()
    {
        var warnings = new List<string>();
        var layouts = WheelLayouts.Build(new OrbitSettings(), warnings);
        Assert.Empty(warnings);
        Assert.Equal(["Kurgu", "Geçiş ve gezinme", "Panel"], layouts.Select(l => l.Name));
        Assert.All(layouts, l => Assert.InRange(l.Tools.Count, WheelLayouts.MinTools, WheelLayouts.MaxTools));
    }

    [Fact]
    public void EditingToolsAreOnTheFirstLayout()
    {
        var kurgu = WheelLayouts.Build(new OrbitSettings(), [])[0];
        var shortcuts = kurgu.Tools.ToDictionary(t => t.Label, t => ((ShortcutAction)t.Action).Chord.ToString());
        Assert.Equal("Ctrl+K", shortcuts["Kes"]);
        Assert.Equal("Shift+Delete", shortcuts["Ripple delete"]);
        Assert.Equal(";", shortcuts["Lift"]);
        Assert.Equal("M", shortcuts["Marker"]);
        Assert.Equal("I", shortcuts["In"]);
        Assert.Equal("O", shortcuts["Out"]);
        Assert.Equal("Ctrl+Shift+E", shortcuts["Kare dışa aktar"]);
    }

    [Fact]
    public void RoundTripsThroughJson()
    {
        var s = new OrbitSettings { PinnedPresets = ["Benim/Yumuşak zoom"] };
        s.Trigger.Key = "F8";
        var back = SettingsStore.Parse(SettingsStore.Serialize(s));
        Assert.Equal("F8", back.Trigger.Key);
        Assert.Equal(["Benim/Yumuşak zoom"], back.PinnedPresets);
        Assert.Equal(s.Layouts.Count, back.Layouts.Count);
        Assert.Equal("tr", (string?)back.Layouts[2].Tools[1].Args?["corner"]);
        // Turkish letters stay readable in the file.
        Assert.Contains("Yumuşak", SettingsStore.Serialize(s));
    }

    [Fact]
    public void ParsesHandEditedFileWithCommentsAndMissingSections()
    {
        var s = SettingsStore.Parse("""
            {
              // my own wheel
              "trigger": { "key": "F13", "rightClickHoldMs": 5 },
              "layouts": [
                { "name": "Benim", "tools": [
                  { "label": "Kes", "shortcut": "Ctrl+K", "needsTimeline": true },
                  { "label": "Bulanık", "preset": "Bulanık" },
                  { "label": "PiP", "command": "pip.apply", "args": { "corner": "tl" }, "color": "#FF8800" },
                ] },
              ],
            }
            """);
        Assert.Equal("F13", s.Trigger.Key);
        Assert.Equal(80, s.Trigger.RightClickHoldMs); // clamped
        Assert.True(s.Trigger.RightClick);            // default kept
        Assert.Equal(52741, s.Bridge.Port);

        var layouts = WheelLayouts.Build(s, []);
        var tools = Assert.Single(layouts).Tools;
        Assert.IsType<ShortcutAction>(tools[0].Action);
        Assert.True(((ShortcutAction)tools[0].Action).NeedsTimeline);
        Assert.Equal("Bulanık", ((PresetAction)tools[1].Action).PresetName);
        var cmd = (CommandAction)tools[2].Action;
        Assert.Equal("pip.apply", cmd.Method);
        Assert.Equal("tl", (string?)cmd.Args["corner"]);
        Assert.Equal(0xFF8800u, tools[2].Color);
    }

    [Fact]
    public void InvalidToolsAreSkippedAndReported()
    {
        var s = new OrbitSettings
        {
            Layouts =
            [
                new()
                {
                    Name = "Karışık",
                    Tools =
                    [
                        ToolDefinition.Key("İyi", "Ctrl+K"),
                        new() { Label = "Boş" },
                        new() { Label = "İkisi", Shortcut = "M", Preset = "x" },
                        ToolDefinition.Key("Bozuk", "Hyper+Q"),
                        new() { Label = "Renk", Shortcut = "I", Color = "mavi" },
                        ToolDefinition.Key("İyi 2", "O"),
                    ],
                },
            ],
        };
        var warnings = new List<string>();
        var layout = Assert.Single(WheelLayouts.Build(s, warnings));
        Assert.Equal(["İyi", "İyi 2"], layout.Tools.Select(t => t.Label));
        Assert.Equal(4, warnings.Count);
    }

    [Fact]
    public void LayoutWithTooFewToolsIsDroppedAndTooManyTrimmed()
    {
        var many = Enumerable.Range(1, 15).Select(i => ToolDefinition.Key($"F{i}", $"F{i}")).ToList();
        var s = new OrbitSettings
        {
            Layouts =
            [
                new() { Name = "Tek", Tools = [ToolDefinition.Key("Kes", "Ctrl+K")] },
                new() { Name = "Çok", Tools = many },
            ],
        };
        var warnings = new List<string>();
        var layout = Assert.Single(WheelLayouts.Build(s, warnings));
        Assert.Equal("Çok", layout.Name);
        Assert.Equal(12, layout.Tools.Count);
        Assert.Equal(2, warnings.Count);
    }

    [Fact]
    public void NoUsableLayoutFallsBackToDefaults()
    {
        var warnings = new List<string>();
        var layouts = WheelLayouts.Build(new OrbitSettings { Layouts = [] }, warnings);
        Assert.Equal("Kurgu", layouts[0].Name);
        Assert.Single(warnings);
    }

    [Fact]
    public void PinnedPresetsBecomeTheLastLayout()
    {
        var s = new OrbitSettings { PinnedPresets = ["Benim/Yumuşak zoom", "Bulanık", "bulanık", " "] };
        var layouts = WheelLayouts.Build(s, []);
        var presets = layouts[^1];
        Assert.Equal(WheelLayouts.PresetLayoutName, presets.Name);
        Assert.Equal(["Yumuşak zoom", "Bulanık"], presets.Tools.Select(t => t.Label));
        Assert.Equal("Benim/Yumuşak zoom", ((PresetAction)presets.Tools[0].Action).PresetName);
    }

    [Theory]
    [InlineData("VK:0xC0", 0xC0)]
    [InlineData("F8", 0x77)]
    [InlineData("ScrollLock", 0x91)]
    [InlineData("Pause", 0x13)]
    public void TriggerKeys(string key, int vk) =>
        Assert.Equal(vk, WheelLayouts.TriggerVirtualKey(new TriggerSettings { Key = key }, out _));

    [Theory]
    [InlineData("Ctrl+F8")]
    [InlineData(";")]
    [InlineData("Nope")]
    public void BadTriggerKeysAreRejected(string key)
    {
        Assert.Null(WheelLayouts.TriggerVirtualKey(new TriggerSettings { Key = key }, out var problem));
        Assert.NotNull(problem);
    }

    [Fact]
    public void StoreCreatesMissingFileAndNeverOverwritesABrokenOne()
    {
        var dir = Directory.CreateTempSubdirectory("orbit-settings-");
        try
        {
            var path = Path.Combine(dir.FullName, "settings.json");
            var first = SettingsStore.Load(path);
            Assert.True(first.Created);
            Assert.True(File.Exists(path));

            File.WriteAllText(path, "{ \"trigger\": ");
            var broken = SettingsStore.Load(path);
            Assert.NotNull(broken.Error);
            Assert.Equal("{ \"trigger\": ", File.ReadAllText(path));
            Assert.Equal("Kurgu", broken.Settings.Layouts[0].Name);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public void PunctuationShortcutsKeepTheirCharacter() =>
        Assert.Equal('\\', KeyChord.Parse("\\").Character);
}
