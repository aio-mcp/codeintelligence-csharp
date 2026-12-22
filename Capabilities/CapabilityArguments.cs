using System.Text.Json;

namespace AioMcp.Plugins.CodeIntelligence.CSharp.Capabilities
{
    /// <summary>Small argument helpers shared by the C# plugin capabilities.</summary>
    internal static class CapabilityArguments
    {
        internal static string? GetOptionalString(JsonElement arguments, string property)
        {
            if (arguments.ValueKind != JsonValueKind.Object || !arguments.TryGetProperty(property, out var value))
            {
                return null;
            }

            return value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Null => null,
                _ => throw new ArgumentException($"Argument '{property}' must be a string.")
            };
        }

        internal static string GetRequiredString(JsonElement arguments, string property)
        {
            var value = GetOptionalString(arguments, property);
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException($"Argument '{property}' is required and must be a non-empty string.");
            }

            return value.Trim();
        }

        internal static bool GetOptionalBool(JsonElement arguments, string property, bool defaultValue)
        {
            if (arguments.ValueKind != JsonValueKind.Object || !arguments.TryGetProperty(property, out var value))
            {
                return defaultValue;
            }

            return value.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.Null => defaultValue,
                _ => throw new ArgumentException($"Argument '{property}' must be a boolean.")
            };
        }

        internal static int? GetOptionalInt(JsonElement arguments, string property)
        {
            if (arguments.ValueKind != JsonValueKind.Object || !arguments.TryGetProperty(property, out var value))
            {
                return null;
            }

            if (value.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
            {
                return number;
            }

            throw new ArgumentException($"Argument '{property}' must be an integer.");
        }

        internal static IReadOnlyList<string> GetOptionalStringList(JsonElement arguments, params string[] properties)
        {
            foreach (var property in properties)
            {
                if (arguments.ValueKind != JsonValueKind.Object || !arguments.TryGetProperty(property, out var value))
                {
                    continue;
                }

                if (value.ValueKind == JsonValueKind.Null)
                {
                    return [];
                }

                if (value.ValueKind == JsonValueKind.String)
                {
                    var single = value.GetString();
                    return string.IsNullOrWhiteSpace(single) ? [] : [single];
                }

                if (value.ValueKind == JsonValueKind.Array)
                {
                    var values = new List<string>();
                    foreach (var item in value.EnumerateArray())
                    {
                        if (item.ValueKind != JsonValueKind.String)
                        {
                            throw new ArgumentException($"Argument '{property}' must contain only strings.");
                        }

                        var text = item.GetString();
                        if (!string.IsNullOrWhiteSpace(text))
                        {
                            values.Add(text);
                        }
                    }

                    return values;
                }

                throw new ArgumentException($"Argument '{property}' must be a string or array of strings.");
            }

            return [];
        }
    }
}
