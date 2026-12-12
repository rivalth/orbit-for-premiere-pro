using Orbit.Spikes.Core;
using Xunit;

namespace Orbit.Spikes.Tests;

public class KeyChordTests
{
    [Fact]
    public void ParsesModifiersAndLetter()
    {
        var c = KeyChord.Parse("Ctrl+Shift+k");
        Assert.Equal(KeyModifiers.Ctrl | KeyModifiers.Shift, c.Modifiers);
        Assert.Equal('K', c.VirtualKey);
        Assert.Null(c.Character);
        Assert.Equal("Ctrl+Shift+K", c.ToString());
    }

    [Theory]
    [InlineData("Shift+Delete", 0x2E)]
    [InlineData("F13", 0x7C)]
    [InlineData("Space", 0x20)]
    [InlineData("VK:0xBA", 0xBA)]
    [InlineData("3", '3')]
    public void ParsesNamedKeys(string text, int vk)
        => Assert.Equal(vk, KeyChord.Parse(text).VirtualKey);

    [Theory]
    [InlineData(";", ';')]
    [InlineData("'", '\'')]
    [InlineData("\\", '\\')]
    [InlineData("Ctrl++", '+')]
    public void PunctuationIsLayoutDependentCharacter(string text, char ch)
    {
        var c = KeyChord.Parse(text);
        Assert.Null(c.VirtualKey);
        Assert.Equal(ch, c.Character);
    }

    [Fact]
    public void UnknownModifier_Throws()
        => Assert.Throws<FormatException>(() => KeyChord.Parse("Hyper+K"));

    [Fact]
    public void AllSpikeLayoutsParse()
        => Assert.All(SpikeLayouts.Default, l => Assert.Equal(8, l.Tools.Count));
}
