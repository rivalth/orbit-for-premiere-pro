using System.Text.Json;
using System.Text.Json.Nodes;

namespace Orbit.Core.Bridge;

/// <summary>Minimal JSON-RPC 2.0 helpers shared by the bridge and its tests.</summary>
public static class JsonRpc
{
    public static string Request(int id, string method, JsonNode? @params = null) =>
        new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["method"] = method,
            ["params"] = @params ?? new JsonObject(),
        }.ToJsonString();

    public static string Notification(string method, JsonNode? @params = null) =>
        new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["method"] = method,
            ["params"] = @params ?? new JsonObject(),
        }.ToJsonString();

    public static string Result(JsonNode? id, JsonNode? result) =>
        new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id?.DeepClone(), ["result"] = result }.ToJsonString();

    public static string Error(JsonNode? id, int code, string message) =>
        new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id?.DeepClone(),
            ["error"] = new JsonObject { ["code"] = code, ["message"] = message },
        }.ToJsonString();

    public enum Kind { Request, Notification, Response, Invalid }

    public sealed record Message(Kind Kind, JsonNode? Id, string? Method, JsonNode? Params, JsonNode? Result, string? ErrorMessage);

    public static Message Parse(string json)
    {
        JsonObject? obj;
        try { obj = JsonNode.Parse(json) as JsonObject; }
        catch (JsonException) { return new Message(Kind.Invalid, null, null, null, null, "Not JSON"); }
        if (obj is null || (string?)obj["jsonrpc"] != "2.0")
            return new Message(Kind.Invalid, null, null, null, null, "Not JSON-RPC 2.0");

        var id = obj["id"];
        var method = (string?)obj["method"];
        if (method is not null)
            return new Message(id is null ? Kind.Notification : Kind.Request, id, method, obj["params"], null, null);
        if (obj.ContainsKey("result") || obj.ContainsKey("error"))
            return new Message(Kind.Response, id, null, null, obj["result"], (string?)obj["error"]?["message"]);
        return new Message(Kind.Invalid, id, null, null, null, "No method, result or error");
    }
}
