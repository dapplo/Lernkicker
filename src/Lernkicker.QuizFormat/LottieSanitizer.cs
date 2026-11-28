using System.Text.Json;
using System.Text.Json.Nodes;
using Lernkicker.Application.Ports;

namespace Lernkicker.QuizFormat;

/// <summary>
/// Cleans an uploaded Lottie animation with an allowlist, so the player only ever draws shapes. Kept: the timing and
/// size of the animation, shape, solid, null and precomposition layers, and precompositions among the assets.
/// Removed: picture and sound assets (they load files, possibly from elsewhere), fonts and text layers, expressions
/// (script code, which the app's light player does not run either) and the element ids and class names a layer can
/// put into the page. A file that is not a Lottie animation at all is refused.
/// </summary>
public sealed class LottieSanitizer : ILottieSanitizer
{
    private static readonly HashSet<string> RootKeys = ["v", "fr", "ip", "op", "w", "h", "nm", "ddd", "layers", "assets", "markers"];

    /// <summary>Precomposition (0), solid (1), null (3) and shape (4) layers; not image (2), text (5), audio (6) or others.</summary>
    private static readonly HashSet<int> LayerTypes = [0, 1, 3, 4];

    /// <summary>Keys that end up as an id or class in the page, or name an expression; never needed to draw.</summary>
    private static readonly HashSet<string> DroppedKeys = ["ln", "cl", "tg"];

    private const int MaxNodes = 500_000;

    public byte[]? Sanitize(byte[] bytes)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(bytes, documentOptions: new JsonDocumentOptions { MaxDepth = 128 });
        }
        catch (JsonException)
        {
            return null;
        }

        if (root is not JsonObject animation
            || !IsNumber(animation["fr"]) || !IsNumber(animation["ip"]) || !IsNumber(animation["op"])
            || !IsNumber(animation["w"]) || !IsNumber(animation["h"])
            || animation["layers"] is not JsonArray)
        {
            return null;
        }

        var nodes = 0;
        if (!Count(animation, ref nodes))
        {
            return null;
        }

        foreach (var key in animation.Select(p => p.Key).Where(k => !RootKeys.Contains(k)).ToList())
        {
            animation.Remove(key);
        }

        if (animation["assets"] is JsonArray assets)
        {
            // Only precompositions: an asset with a path ("p", "u") is a picture or a sound to load
            foreach (var asset in assets.ToList())
            {
                if (asset is not JsonObject a || a["layers"] is not JsonArray || a.ContainsKey("p") || a.ContainsKey("u"))
                {
                    assets.Remove(asset);
                }
            }
        }
        else
        {
            animation.Remove("assets");
        }

        if (animation["markers"] is not JsonArray)
        {
            animation.Remove("markers");
        }

        Clean(animation);
        return JsonSerializer.SerializeToUtf8Bytes(animation);
    }

    private static bool IsNumber(JsonNode? node) => node is JsonValue value && value.TryGetValue<double>(out var number) && double.IsFinite(number);

    private static bool Count(JsonNode? node, ref int nodes)
    {
        if (++nodes > MaxNodes)
        {
            return false;
        }

        switch (node)
        {
            case JsonObject o:
                foreach (var (_, child) in o)
                {
                    if (!Count(child, ref nodes))
                    {
                        return false;
                    }
                }

                break;
            case JsonArray a:
                foreach (var child in a)
                {
                    if (!Count(child, ref nodes))
                    {
                        return false;
                    }
                }

                break;
        }

        return true;
    }

    private static void Clean(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject o:
                foreach (var key in o.Where(p => DroppedKeys.Contains(p.Key) || IsExpression(p.Key, p.Value)).Select(p => p.Key).ToList())
                {
                    o.Remove(key);
                }

                if (o["layers"] is JsonArray layers)
                {
                    foreach (var layer in layers.ToList())
                    {
                        if (layer is not JsonObject l || l["ty"] is not JsonValue type || !type.TryGetValue<int>(out var ty) || !LayerTypes.Contains(ty))
                        {
                            layers.Remove(layer);
                        }
                    }
                }

                foreach (var (_, child) in o.ToList())
                {
                    Clean(child);
                }

                break;
            case JsonArray a:
                foreach (var child in a)
                {
                    Clean(child);
                }

                break;
        }
    }

    /// <summary>An expression is a property's code in "x" as a string (a number or list in "x" is part of an easing curve).</summary>
    private static bool IsExpression(string key, JsonNode? value) =>
        key == "x" && value is JsonValue v && v.GetValueKind() == JsonValueKind.String;
}
