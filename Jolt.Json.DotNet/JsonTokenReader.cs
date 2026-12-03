using Jolt.Evaluation;
using Jolt.Exceptions;
using Jolt.Structure;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Nodes = System.Text.Json.Nodes;

namespace Jolt.Json.DotNet
{
    public sealed class JsonTokenReader : IJsonTokenReader
    {
        public IJsonToken? CreateArrayFrom(IEnumerable<IJsonToken>? tokens)
        {
            var array = new Nodes.JsonArray();

            foreach (var token in tokens ?? Enumerable.Empty<IJsonToken>())
            {
                if (token is IJsonValue value)
                {
                    array.Add(value.ToTypeOf<object>());
                }
                else if (token is null)
                {
                    array.Add(Nodes.JsonValue.Create<string>(null));
                }
                else
                {
                    array.Add(Nodes.JsonNode.Parse(token.ToString()));
                }
            }

            return JsonToken.FromObject(array);
        }

        public IJsonToken? CreateObjectFrom(IEnumerable<IJsonToken>? tokens)
        {
            var obj = new Nodes.JsonObject();

            foreach(var token in tokens ?? Enumerable.Empty<IJsonToken>())
            {
                if (token is IJsonObject json)
                {
                    foreach (var property in json)
                    {
                        if (property.Value is JsonToken propertyToken)
                        {
                            obj[property.PropertyName] = propertyToken.UnderlyingNode.DeepClone();
                        }
                    }
                }
                else if (token is IJsonProperty property)
                {
                    obj[property.PropertyName] = CopyOf(property.Value);
                }
                else
                {
                    throw new ArgumentOutOfRangeException(nameof(token), $"Unable to create JSON object from unsupported token type '{token.Type}'");
                }
            }

            return JsonToken.FromObject(obj);
        }

        /// <summary>
        /// Copies a property's value to be put into a new object. A System.Text.Json token is cloned as it is, and any
        /// other is parsed from its JSON. Parsing the value's ToString() would fail for a string, which gives its text
        /// without quotes (e.g. 2024-01-15 rather than "2024-01-15"), which isn't JSON.
        /// </summary>
        private static Nodes.JsonNode? CopyOf(IJsonToken? token)
        {
            if (token is JsonToken dotNetToken)
            {
                return dotNetToken.UnderlyingNode?.DeepClone();
            }

            return token is IJsonValue value ? Nodes.JsonValue.Create(value.ToTypeOf<object>()) : Nodes.JsonNode.Parse(token?.ToString() ?? "null");
        }

        public IJsonToken? CreateTokenFrom(object? value)
        {
            if (value is null)
            {
                return JsonValue.CreateNull();
            }
            else if (value is IJsonToken token)
            {
                return token;
            }
            else if (value is IEnumerable<IGrouping<object, IJsonToken>> grouping)
            {
                var grouped = new List<Nodes.JsonNode>();

                Nodes.JsonNode? ReadOrParse(IJsonToken token)
                {
                    if (token.Type == Structure.JsonTokenType.Value)
                    {
                        return Nodes.JsonValue.Create(token.AsValue().ToTypeOf<object>());
                    }
                    else
                    {
                        return Nodes.JsonNode.Parse(token.ToString());
                    }
                }

                foreach (var group in grouping)
                {
                    var json = new Nodes.JsonObject
                    { 
                        ["key"] = Nodes.JsonValue.Create(group.Key),
                        ["results"] = new Nodes.JsonArray(group.Select(ReadOrParse).ToArray())
                    };

                    grouped.Add(json);
                }

                return JsonToken.FromObject(new Nodes.JsonArray(grouped.ToArray()));
            }
            else if (value is IEnumerable<IJsonToken> sequence)
            {
                return CreateArrayFrom(sequence);
            }
            else if (value is double d)
            {
                return JsonValue.Parse(d.ToString());
            }
            else if (value is Dictionary<string, IJsonToken> dictionary)
            {
                var obj = new Nodes.JsonObject();

                foreach (var pair in dictionary)
                {
                    if (pair.Value is JsonToken propertyToken)
                    {
                        obj[pair.Key] = propertyToken.UnderlyingNode?.DeepClone();
                    }
                }

                return JsonToken.FromObject(obj);
            }
            else if (value is RangeVariable variable)
            {
                return variable.Value;
            }
            else if (value is DereferencedPath path)
            {
                if (path.MissingPaths.Length > 0)
                {
                    return default;
                }

                return path.ObtainableToken;
            }

            var options = new JsonSerializerOptions
            {
                Converters =
                {
                    new JoltJsonObjectConverter(),
                    new JoltJsonArrayConverter()
                },
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            };

            return JsonToken.FromObject(JsonSerializer.SerializeToNode(value, options));
        }

        public IJsonToken? Read(string json)
        {
            return JsonToken.Parse(json);
        }
    }
}
