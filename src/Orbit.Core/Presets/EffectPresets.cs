using System.Globalization;
using System.Text.Json.Nodes;
using System.Xml.Linq;

namespace Orbit.Core.Presets;

// Reads Premiere Pro effect preset files (.prfpset) so a preset can be put on the
// wheel and applied in one move.
//
// Why: Premiere has no keyboard shortcut for effect presets and the UXP API has no
// "apply preset" call (checked against the UXP docs up to Premiere 27.0). It does let
// a plugin create an effect by match name and set its parameters. A .prfpset file is
// plain XML that lists, per effect, the match name and every parameter value, so the
// helper parses it here and the plugin re-creates the effects with those values.
//
// What cannot be carried over: "arbitrary data" parameters (Lumetri curves, LUT/Look
// files, some third-party custom UIs). They are reported, never silently dropped.

public enum PresetValueKind { Number, Bool, Point, Color }

public sealed record PresetValue(PresetValueKind Kind, double X = 0, double Y = 0, double R = 0, double G = 0, double B = 0, double A = 1, bool Bool = false)
{
    public static PresetValue Number(double v) => new(PresetValueKind.Number, X: v);
    public static PresetValue Flag(bool v) => new(PresetValueKind.Bool, Bool: v);
    public static PresetValue Point(double x, double y) => new(PresetValueKind.Point, X: x, Y: y);

    public JsonNode ToJson() => Kind switch
    {
        PresetValueKind.Number => new JsonObject { ["kind"] = "number", ["value"] = X },
        PresetValueKind.Bool => new JsonObject { ["kind"] = "bool", ["value"] = Bool },
        PresetValueKind.Point => new JsonObject { ["kind"] = "point", ["x"] = X, ["y"] = Y },
        _ => new JsonObject { ["kind"] = "color", ["r"] = R, ["g"] = G, ["b"] = B, ["a"] = A },
    };

    public override string ToString() => Kind switch
    {
        PresetValueKind.Number => X.ToString("0.###", CultureInfo.InvariantCulture),
        PresetValueKind.Bool => Bool ? "true" : "false",
        PresetValueKind.Point => string.Create(CultureInfo.InvariantCulture, $"({X:0.###}, {Y:0.###})"),
        _ => string.Create(CultureInfo.InvariantCulture, $"rgba({R:0.###}, {G:0.###}, {B:0.###}, {A:0.###})"),
    };
}

/// <param name="OffsetTicks">Time from the preset's anchor in point (Premiere ticks).</param>
/// <param name="Interpolation">Premiere's raw code: 0 linear, 4 hold, 5+ bezier (unverified).</param>
public sealed record PresetKeyframe(long OffsetTicks, PresetValue Value, int Interpolation);

/// <param name="Unsupported">Why this parameter cannot be applied through UXP, or null.</param>
public sealed record PresetParam(int Index, string Name, int ControlType, PresetValue? Value, IReadOnlyList<PresetKeyframe> Keyframes, string? Unsupported)
{
    public bool IsAnimated => Keyframes.Count > 0;
}

/// <param name="Intrinsic">Motion, Opacity, Time Remapping...: already on every clip, so the plugin edits it instead of adding a copy.</param>
/// <param name="AnchorType">0 scale to clip, 1 anchor to in point, 2 anchor to out point (Premiere's "Preset Type"; mapping unverified).</param>
public sealed record PresetComponent(string MatchName, string DisplayName, bool Intrinsic, int AnchorType, long DurationTicks, IReadOnlyList<PresetParam> Params)
{
    public int UnsupportedCount => Params.Count(p => p.Unsupported is not null);
}

public sealed record EffectPreset(string Name, string Folder, IReadOnlyList<PresetComponent> Components, IReadOnlyList<string> Warnings)
{
    public string FullName => Folder.Length == 0 ? Name : $"{Folder}/{Name}";

    public JsonObject ToJson()
    {
        var components = new JsonArray();
        foreach (var c in Components)
        {
            var ps = new JsonArray();
            foreach (var p in c.Params)
            {
                var o = new JsonObject { ["index"] = p.Index, ["name"] = p.Name, ["controlType"] = p.ControlType };
                if (p.Unsupported is not null) o["unsupported"] = p.Unsupported;
                if (p.Value is not null) o["value"] = p.Value.ToJson();
                if (p.IsAnimated)
                {
                    var ks = new JsonArray();
                    foreach (var k in p.Keyframes)
                        ks.Add(new JsonObject { ["offsetTicks"] = k.OffsetTicks, ["value"] = k.Value.ToJson(), ["interpolation"] = k.Interpolation });
                    o["keyframes"] = ks;
                }
                ps.Add(o);
            }
            components.Add(new JsonObject
            {
                ["matchName"] = c.MatchName,
                ["displayName"] = c.DisplayName,
                ["intrinsic"] = c.Intrinsic,
                ["anchorType"] = c.AnchorType,
                ["durationTicks"] = c.DurationTicks,
                ["params"] = ps,
            });
        }
        var warnings = new JsonArray();
        foreach (var w in Warnings) warnings.Add(w);
        return new JsonObject { ["name"] = Name, ["folder"] = Folder, ["components"] = components, ["warnings"] = warnings };
    }
}

public static class EffectPresetFile
{
    public const long TicksPerSecond = 254_016_000_000;
    public const string MasterFileName = "Effect Presets and Custom Items.prfpset";

    // Control types that are layout only (group start/end, buttons, separators).
    private static readonly HashSet<int> LayoutOnlyControls = [11, 12, 16];

    /// <summary>Parses a .prfpset (exported preset or Premiere's master preset file) into its video effect presets.</summary>
    public static IReadOnlyList<EffectPreset> Parse(string xml)
    {
        var doc = XDocument.Parse(xml);
        var root = doc.Root ?? throw new FormatException("Empty preset file");
        var byId = new Dictionary<string, XElement>();
        foreach (var e in root.Elements())
        {
            var id = (string?)e.Attribute("ObjectID");
            if (id is not null) byId[id] = e;
        }
        XElement? Ref(XElement? e) => (string?)e?.Attribute("ObjectRef") is { } r && byId.TryGetValue(r, out var t) ? t : null;

        var presets = new List<EffectPreset>();

        // Walk the bin tree so presets get their folder path ("My presets/Looks").
        void Walk(XElement node, string folder, bool isRoot)
        {
            var name = node.Element("TreeItemBase")?.Element("Name")?.Value ?? "";
            var data = Ref(node.Element("TreeItemBase")?.Element("Data"));
            if (node.Name.LocalName == "BinTreeItem")
            {
                // The top two bins ("Root" and Premiere's own "Presets") are not shown to the user.
                var isPresetsBin = node.Descendants("HandlerEffects.EffectItemTree.PresetsBin").Any();
                var childFolder = isRoot || isPresetsBin ? folder : folder.Length == 0 ? name : $"{folder}/{name}";
                foreach (var item in node.Element("Items")?.Elements("Item") ?? [])
                    if (Ref(item) is { } child) Walk(child, childFolder, false);
                return;
            }
            if (data?.Name.LocalName == "FilterPresetItem")
                presets.Add(ReadPreset(name, folder, data, Ref));
        }

        var rootBin = Ref(root.Elements("Tree").FirstOrDefault(t => t.Attribute("ObjectID") is not null)?.Element("RootBin"));
        if (rootBin is not null) Walk(rootBin, "", true);
        else
        {
            // No bin tree: fall back to every FilterPresetItem in the file.
            var i = 0;
            foreach (var item in root.Elements("FilterPresetItem"))
                presets.Add(ReadPreset($"Preset {++i}", "", item, Ref));
        }
        return presets;
    }

    public static IReadOnlyList<EffectPreset> Load(string path) => Parse(File.ReadAllText(path));

    /// <summary>Finds a preset by "Folder/Name" or by name alone (case-insensitive; exact match wins over a unique substring).</summary>
    public static EffectPreset? Find(IReadOnlyList<EffectPreset> presets, string query)
    {
        query = query.Trim();
        var cmp = StringComparison.OrdinalIgnoreCase;
        var exact = presets.Where(p => p.FullName.Equals(query, cmp) || p.Name.Equals(query, cmp)).ToList();
        if (exact.Count > 0) return exact[0];
        var partial = presets.Where(p => p.FullName.Contains(query, cmp)).ToList();
        return partial.Count == 1 ? partial[0] : null;
    }

    /// <summary>
    /// Premiere's master preset file for every installed version, newest first:
    /// Documents/Adobe/Premiere Pro/&lt;version&gt;/Profile-&lt;user&gt;/Effect Presets and Custom Items.prfpset
    /// (same layout on Windows and macOS).
    /// </summary>
    public static IReadOnlyList<string> DefaultLocations(string? documentsFolder = null)
    {
        documentsFolder ??= Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var baseDir = Path.Combine(documentsFolder, "Adobe", "Premiere Pro");
        if (!Directory.Exists(baseDir)) return [];
        return Directory.GetDirectories(baseDir)
            .Select(d => (Dir: d, Version: Version.TryParse(Path.GetFileName(d), out var v) ? v : new Version(0, 0)))
            .OrderByDescending(x => x.Version)
            .SelectMany(x => Directory.GetDirectories(x.Dir, "Profile-*").Select(p => Path.Combine(p, MasterFileName)))
            .Where(File.Exists)
            .ToList();
    }

    private static EffectPreset ReadPreset(string name, string folder, XElement item, Func<XElement?, XElement?> deref)
    {
        var components = new List<PresetComponent>();
        var warnings = new List<string>();
        foreach (var fpRef in item.Element("FilterPresets")?.Elements("FilterPreset") ?? [])
        {
            var fp = deref(fpRef);
            if (fp is null) continue;
            var component = deref(fp.Element("Component"));
            var matchName = fp.Element("FilterMatchName")?.Value ?? component?.Element("MatchName")?.Value ?? "";
            if (component is null || component.Name.LocalName != "VideoFilterComponent")
            {
                warnings.Add($"'{matchName}' is not a video effect ({component?.Name.LocalName ?? "missing"}); skipped.");
                continue;
            }
            var anchorIn = Long(fp.Element("AnchorInPoint")?.Value);
            var anchorOut = Long(fp.Element("AnchorOutPoint")?.Value);
            var inner = component.Element("Component");
            var ps = new List<PresetParam>();
            foreach (var pRef in inner?.Element("Params")?.Elements("Param") ?? [])
            {
                var index = (int?)pRef.Attribute("Index") ?? ps.Count;
                if (deref(pRef) is { } param) ps.Add(ReadParam(index, param, anchorIn));
            }
            components.Add(new PresetComponent(
                matchName,
                inner?.Element("DisplayName")?.Value ?? matchName,
                string.Equals(inner?.Element("Intrinsic")?.Value, "true", StringComparison.OrdinalIgnoreCase),
                (int)Long(fp.Element("Type")?.Value),
                Math.Max(0, anchorOut - anchorIn),
                ps));
        }
        foreach (var c in components.Where(c => c.UnsupportedCount > 0))
            warnings.Add($"{c.DisplayName}: {c.UnsupportedCount} parameter(s) cannot be set through UXP ({string.Join(", ", c.Params.Where(p => p.Unsupported is not null).Select(p => p.Name.Trim().Length > 0 ? p.Name.Trim() : $"#{p.Index}").Distinct())}).");
        return new EffectPreset(name, folder, components, warnings);
    }

    private static PresetParam ReadParam(int index, XElement param, long anchorIn)
    {
        var name = param.Element("Name")?.Value ?? "";
        var control = (int)Long(param.Element("ParameterControlType")?.Value);
        if (param.Name.LocalName == "ArbVideoComponentParam")
        {
            // An empty or 2-byte blob is Premiere's "nothing set" placeholder: nothing is lost by skipping it.
            var blob = param.Element("StartKeyframeValue")?.Value.Trim() ?? "";
            var empty = blob.Length <= 4;
            return new PresetParam(index, name, control, null, [], empty ? null : "arbitrary data (curves, LUT, custom UI)");
        }
        if (LayoutOnlyControls.Contains(control))
            return new PresetParam(index, name, control, null, [], null);

        var start = param.Element("StartKeyframe")?.Value;
        var value = start is null ? null : ParseValue(Field(start, 1), control);
        if (start is not null && value is null)
            return new PresetParam(index, name, control, null, [], $"unknown value format '{Field(start, 1)}'");

        var keyframes = new List<PresetKeyframe>();
        var animated = string.Equals(param.Element("IsTimeVarying")?.Value, "true", StringComparison.OrdinalIgnoreCase);
        if (animated)
        {
            foreach (var entry in (param.Element("Keyframes")?.Value ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var v = ParseValue(Field(entry, 1), control);
                if (v is null) continue;
                keyframes.Add(new PresetKeyframe(Long(Field(entry, 0)) - anchorIn, v, (int)Long(Field(entry, 2))));
            }
        }
        return new PresetParam(index, name, control, keyframes.Count > 0 ? keyframes[0].Value : value, keyframes, null);
    }

    /// <summary>Parses one value as stored in StartKeyframe / Keyframes.</summary>
    public static PresetValue? ParseValue(string raw, int controlType)
    {
        raw = raw.Trim();
        if (raw.Length == 0) return null;
        if (raw.Equals("true", StringComparison.OrdinalIgnoreCase)) return PresetValue.Flag(true);
        if (raw.Equals("false", StringComparison.OrdinalIgnoreCase)) return PresetValue.Flag(false);
        var colon = raw.IndexOf(':');
        if (colon > 0)
        {
            return TryDouble(raw[..colon], out var x) && TryDouble(raw[(colon + 1)..], out var y) ? PresetValue.Point(x, y) : null;
        }
        if (controlType == 5 && ulong.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var packed))
            return DecodeColor(packed);
        return TryDouble(raw, out var d) ? PresetValue.Number(d) : null;
    }

    /// <summary>Colours are 64-bit ARGB with 16 bits per channel (8-bit value in the high byte).</summary>
    public static PresetValue DecodeColor(ulong packed)
    {
        static double Channel(ulong v, int shift) => Math.Min(1.0, ((v >> shift) & 0xFFFF) / 65280.0);
        return new PresetValue(PresetValueKind.Color, A: Channel(packed, 48), R: Channel(packed, 32), G: Channel(packed, 16), B: Channel(packed, 0));
    }

    private static string Field(string csv, int index)
    {
        var parts = csv.Split(',');
        return index < parts.Length ? parts[index] : "";
    }

    private static bool TryDouble(string s, out double d) =>
        double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out d);

    private static long Long(string? s) =>
        long.TryParse(s?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
}
