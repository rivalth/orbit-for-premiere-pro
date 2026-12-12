using Orbit.Spikes.Core;
using Xunit;

namespace Orbit.Spikes.Tests;

public class EffectPresetTests
{
    // Hand-written in the same shape as a file Premiere writes with "Export Preset"
    // (or its master "Effect Presets and Custom Items.prfpset"): a bin tree, one
    // preset with two effects (Motion with keyframes + Gaussian Blur), and the
    // parameter kinds we care about.
    private const string Sample = """
        <?xml version="1.0" encoding="UTF-8"?>
        <PremiereData Version="3">
          <Tree ObjectRef="1"/>
          <Tree ObjectID="1" ClassID="x" Version="1">
            <Node Version="1"></Node>
            <RootBin ObjectRef="2"/>
          </Tree>
          <BinTreeItem ObjectID="2" ClassID="x" Version="4">
            <Items Version="1"><Item Index="0" ObjectRef="3"/></Items>
            <TreeItemBase Version="4"><Name>Root</Name></TreeItemBase>
          </BinTreeItem>
          <BinTreeItem ObjectID="3" ClassID="x" Version="4">
            <Items Version="1"><Item Index="0" ObjectRef="4"/><Item Index="1" ObjectRef="30"/></Items>
            <TreeItemBase Version="4">
              <Name>Presets</Name>
              <Node Version="1"><Properties Version="1"><HandlerEffects.EffectItemTree.PresetsBin>1</HandlerEffects.EffectItemTree.PresetsBin></Properties></Node>
            </TreeItemBase>
          </BinTreeItem>
          <BinTreeItem ObjectID="4" ClassID="x" Version="4">
            <Items Version="1"><Item Index="0" ObjectRef="5"/></Items>
            <TreeItemBase Version="4"><Name>Benim</Name></TreeItemBase>
          </BinTreeItem>
          <TreeItem ObjectID="5" ClassID="x" Version="3">
            <TreeItemBase Version="4"><Name>Yumuşak zoom</Name><Data ObjectRef="6"/></TreeItemBase>
          </TreeItem>
          <FilterPresetItem ObjectID="6" ClassID="x" Version="2">
            <FilterPresets Version="1">
              <FilterPreset Index="0" ObjectRef="7"/>
              <FilterPreset Index="1" ObjectRef="20"/>
            </FilterPresets>
          </FilterPresetItem>
          <FilterPreset ObjectID="7" ClassID="x" Version="3">
            <FilterMatchName>AE.ADBE Motion</FilterMatchName>
            <Component ObjectRef="8"/>
            <AnchorInPoint>1000</AnchorInPoint>
            <AnchorOutPoint>508033001000</AnchorOutPoint>
            <Type>0</Type>
          </FilterPreset>
          <VideoFilterComponent ObjectID="8" ClassID="x" Version="9">
            <Component Version="6">
              <DisplayName>Motion</DisplayName>
              <Params Version="1">
                <Param Index="0" ObjectRef="9"/>
                <Param Index="1" ObjectRef="10"/>
                <Param Index="2" ObjectRef="11"/>
              </Params>
              <Intrinsic>true</Intrinsic>
            </Component>
            <MatchName>AE.ADBE Motion</MatchName>
          </VideoFilterComponent>
          <PointComponentParam ObjectID="9" ClassID="x" Version="3">
            <Name>Position</Name>
            <Keyframes></Keyframes>
            <IsTimeVarying>false</IsTimeVarying>
            <ParameterControlType>6</ParameterControlType>
            <StartKeyframe>-91445760000000000,0.25:0.75,0,0,0,0,0,0,5,4,0,0,0,0</StartKeyframe>
          </PointComponentParam>
          <VideoComponentParam ObjectID="10" ClassID="x" Version="9">
            <Name>Scale</Name>
            <Keyframes>1000,100.,0,0,0,0.16,0,0.16;254016001000,120.5,5,0,0,0.16,0,0.16;</Keyframes>
            <IsTimeVarying>true</IsTimeVarying>
            <ParameterControlType>2</ParameterControlType>
            <StartKeyframe>-91445760000000000,100.,0,0,0,0,0,0</StartKeyframe>
          </VideoComponentParam>
          <VideoComponentParam ObjectID="11" ClassID="x" Version="9">
            <Name> </Name>
            <ParameterControlType>4</ParameterControlType>
            <StartKeyframe>-91445760000000000,true,0,0,0,0,0,0</StartKeyframe>
          </VideoComponentParam>
          <FilterPreset ObjectID="20" ClassID="x" Version="3">
            <FilterMatchName>AE.ADBE Gaussian Blur 2</FilterMatchName>
            <Component ObjectRef="21"/>
            <AnchorInPoint>0</AnchorInPoint>
            <AnchorOutPoint>0</AnchorOutPoint>
            <Type>1</Type>
          </FilterPreset>
          <VideoFilterComponent ObjectID="21" ClassID="x" Version="9">
            <Component Version="6">
              <DisplayName>Gaussian Blur</DisplayName>
              <Params Version="1">
                <Param Index="0" ObjectRef="22"/>
                <Param Index="1" ObjectRef="23"/>
                <Param Index="2" ObjectRef="24"/>
                <Param Index="3" ObjectRef="25"/>
                <Param Index="4" ObjectRef="26"/>
              </Params>
              <Intrinsic>false</Intrinsic>
            </Component>
            <MatchName>AE.ADBE Gaussian Blur 2</MatchName>
          </VideoFilterComponent>
          <VideoComponentParam ObjectID="22" ClassID="x" Version="9">
            <Name>Blurriness</Name>
            <ParameterControlType>2</ParameterControlType>
            <StartKeyframe>-91445760000000000,12.5,0,0,0,0,0,0</StartKeyframe>
          </VideoComponentParam>
          <VideoComponentParam ObjectID="23" ClassID="x" Version="9">
            <Name>Blur Dimensions</Name>
            <ParameterControlType>7</ParameterControlType>
            <StartKeyframe>-91445760000000000,2,0,0,0,0,0,0</StartKeyframe>
          </VideoComponentParam>
          <VideoComponentParam ObjectID="24" ClassID="x" Version="9">
            <Name>Tint</Name>
            <ParameterControlType>5</ParameterControlType>
            <StartKeyframe>-91445760000000000,18374966855136706560,0,0,0,0,0,0</StartKeyframe>
          </VideoComponentParam>
          <ArbVideoComponentParam ObjectID="25" ClassID="x" Version="9">
            <Name>Curve</Name>
            <ParameterControlType>9</ParameterControlType>
            <StartKeyframeValue Encoding="base64">AAAAAAIAAAAAAAAAAAAAAAAA8D8=</StartKeyframeValue>
          </ArbVideoComponentParam>
          <VideoComponentParam ObjectID="26" ClassID="x" Version="9">
            <Name>Group</Name>
            <ParameterControlType>11</ParameterControlType>
            <StartKeyframe>-91445760000000000,false,0,0,0,0,0,0</StartKeyframe>
          </VideoComponentParam>
          <TreeItem ObjectID="30" ClassID="x" Version="3">
            <TreeItemBase Version="4"><Name>Bulanık</Name><Data ObjectRef="31"/></TreeItemBase>
          </TreeItem>
          <FilterPresetItem ObjectID="31" ClassID="x" Version="2">
            <FilterPresets Version="1"><FilterPreset Index="0" ObjectRef="20"/></FilterPresets>
          </FilterPresetItem>
        </PremiereData>
        """;

    private static IReadOnlyList<EffectPreset> Presets => EffectPresetFile.Parse(Sample);

    [Fact]
    public void ReadsPresetsWithTheirFolders()
    {
        var names = Presets.Select(p => p.FullName).ToList();
        Assert.Equal(["Benim/Yumuşak zoom", "Bulanık"], names);
    }

    [Fact]
    public void ReadsComponentsInOrder()
    {
        var p = Presets[0];
        Assert.Equal(["AE.ADBE Motion", "AE.ADBE Gaussian Blur 2"], p.Components.Select(c => c.MatchName));
        Assert.True(p.Components[0].Intrinsic);
        Assert.False(p.Components[1].Intrinsic);
        Assert.Equal(1, p.Components[1].AnchorType);
        Assert.Equal(508033000000, p.Components[0].DurationTicks);
    }

    [Fact]
    public void ParsesEveryValueKind()
    {
        var motion = Presets[0].Components[0].Params;
        Assert.Equal(PresetValue.Point(0.25, 0.75), motion[0].Value);
        Assert.Equal(PresetValue.Flag(true), motion[2].Value);

        var blur = Presets[0].Components[1].Params;
        Assert.Equal(PresetValue.Number(12.5), blur[0].Value);
        Assert.Equal(PresetValue.Number(2), blur[1].Value);
        var tint = blur[2].Value!;
        Assert.Equal(PresetValueKind.Color, tint.Kind);
        Assert.Equal((1.0, 1.0, 0.0, 0.0), (tint.A, tint.R, tint.G, tint.B));
    }

    [Fact]
    public void KeyframesAreRelativeToTheAnchor()
    {
        var scale = Presets[0].Components[0].Params[1];
        Assert.True(scale.IsAnimated);
        Assert.Equal([0L, EffectPresetFile.TicksPerSecond], scale.Keyframes.Select(k => k.OffsetTicks));
        Assert.Equal(120.5, scale.Keyframes[1].Value.X);
        Assert.Equal(5, scale.Keyframes[1].Interpolation);
        Assert.Equal(PresetValue.Number(100), scale.Value);
    }

    [Fact]
    public void ArbitraryDataIsReportedNotDropped()
    {
        var p = Presets[0];
        var curve = p.Components[1].Params[3];
        Assert.NotNull(curve.Unsupported);
        Assert.Contains(p.Warnings, w => w.Contains("Curve"));
        // Layout-only controls (group headers) are skipped quietly.
        Assert.Null(p.Components[1].Params[4].Unsupported);
        Assert.Null(p.Components[1].Params[4].Value);
    }

    [Theory]
    [InlineData("0.", 0.0)]
    [InlineData("-6.440673828125", -6.440673828125)]
    [InlineData("131.525421142578125", 131.525421142578125)]
    public void NumbersUseInvariantCultureAndTrailingDot(string raw, double expected) =>
        Assert.Equal(expected, EffectPresetFile.ParseValue(raw, 2)!.X, 9);

    [Fact]
    public void FindMatchesFullNameNameOrUniqueSubstring()
    {
        Assert.Equal("Yumuşak zoom", EffectPresetFile.Find(Presets, "benim/yumuşak ZOOM")!.Name);
        Assert.Equal("Bulanık", EffectPresetFile.Find(Presets, "bulanık")!.Name);
        Assert.Equal("Yumuşak zoom", EffectPresetFile.Find(Presets, "zoom")!.Name);
        Assert.Null(EffectPresetFile.Find(Presets, "yok böyle"));
    }

    [Fact]
    public void JsonCarriesWhatThePluginNeeds()
    {
        var json = Presets[0].ToJson();
        var blur = json["components"]![1]!;
        Assert.Equal("AE.ADBE Gaussian Blur 2", (string?)blur["matchName"]);
        Assert.Equal("number", (string?)blur["params"]![0]!["value"]!["kind"]);
        Assert.Equal("color", (string?)blur["params"]![2]!["value"]!["kind"]);
        Assert.NotNull(json["components"]![0]!["params"]![1]!["keyframes"]);
    }

    [Fact]
    public void FindsMasterFilesNewestVersionFirst()
    {
        var docs = Directory.CreateTempSubdirectory("orbit-presets-");
        try
        {
            foreach (var v in new[] { "25.0", "26.0" })
            {
                var dir = Path.Combine(docs.FullName, "Adobe", "Premiere Pro", v, "Profile-test");
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, EffectPresetFile.MasterFileName), Sample);
            }
            var found = EffectPresetFile.DefaultLocations(docs.FullName);
            Assert.Equal(2, found.Count);
            Assert.Contains("26.0", found[0]);
        }
        finally
        {
            docs.Delete(recursive: true);
        }
    }
}

public class PresetWheelTests
{
    [Fact]
    public void PinnedPresetsBecomeAThirdLayout()
    {
        var layouts = SpikeLayouts.WithPresets(["Benim/Yumuşak zoom", "Bulanık"]);
        Assert.Equal(SpikeLayouts.Default.Count + 1, layouts.Count);
        var presets = layouts[^1];
        Assert.Equal("Presetler", presets.Name);
        Assert.Equal(["Yumuşak zoom", "Bulanık"], presets.Tools.Select(t => t.Label));
        Assert.Equal("Benim/Yumuşak zoom", presets.Tools[0].PresetName);
        Assert.Null(presets.Tools[0].Chord);
    }

    [Fact]
    public void NoPinsKeepsTheDefaultLayouts() =>
        Assert.Same(SpikeLayouts.Default, SpikeLayouts.WithPresets([]));

    [Fact]
    public void PinnedFileIgnoresBlanksCommentsAndDuplicates()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllLines(path, ["# yorum", "Bulanık", "", "  bulanık ", "Benim/Yumuşak zoom"]);
            Assert.Equal(["Bulanık", "Benim/Yumuşak zoom"], SpikeFiles.ReadPinned(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
