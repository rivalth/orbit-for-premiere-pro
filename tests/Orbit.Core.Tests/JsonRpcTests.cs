using System.Text.Json.Nodes;
using Orbit.Core.Bridge;
using Orbit.Core.Input;
using Orbit.Core.Presets;
using Orbit.Core.Wheel;
using Xunit;

namespace Orbit.Core.Tests;

public class JsonRpcTests
{
    [Fact]
    public void RequestRoundTrips()
    {
        var m = JsonRpc.Parse(JsonRpc.Request(7, "effects.list", new JsonObject { ["x"] = 1 }));
        Assert.Equal(JsonRpc.Kind.Request, m.Kind);
        Assert.Equal(7, (int)m.Id!);
        Assert.Equal("effects.list", m.Method);
        Assert.Equal(1, (int)m.Params!["x"]!);
    }

    [Fact]
    public void NotificationHasNoId()
        => Assert.Equal(JsonRpc.Kind.Notification, JsonRpc.Parse(JsonRpc.Notification("heartbeat")).Kind);

    [Fact]
    public void ErrorResponseExposesMessage()
    {
        var m = JsonRpc.Parse(JsonRpc.Error(JsonValue.Create(3), -32601, "nope"));
        Assert.Equal(JsonRpc.Kind.Response, m.Kind);
        Assert.Equal("nope", m.ErrorMessage);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"id\":1}")]
    [InlineData("[1,2]")]
    public void GarbageIsInvalid(string json)
        => Assert.Equal(JsonRpc.Kind.Invalid, JsonRpc.Parse(json).Kind);
}
