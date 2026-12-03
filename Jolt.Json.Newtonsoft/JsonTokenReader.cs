using Jolt.Evaluation;
using Jolt.Exceptions;
using Jolt.Structure;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace Jolt.Json.Newtonsoft
{
    public sealed class JsonTokenReader : IJsonTokenReader
    {
        public IJsonToken? CreateArrayFrom(IEnumerable<IJsonToken> tokens)
        {
            var array = new JArray();

            foreach (var token in tokens)
            {
                if (token is IJsonValue value)
                {
                    array.Add(value.ToTypeOf<object>());
                }
                else if (token is null)
                {
                    array.Add(JValue.CreateNull());
                }
                else
                {
                    array.Add(CopyOf(token));
                }
            }

            return JsonToken.FromObject(array);
        }

        public IJsonToken? CreateObjectFrom(IEnumerable<IJsonToken> tokens)
        {
            var obj = new JObject();

            foreach(var token in tokens)
            {
                if (token is IJsonObject json)
                {
                    foreach (var property in json)
                    {
                        obj[property.PropertyName] = CopyOf(property.Value);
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

        public IJsonToken? CreateTokenFrom(object? value)
        {
            if (value is null)
            {
                return JsonToken.FromObject(JValue.CreateNull());
            }
            else if (value is IJsonToken token)
            {
                return token;
            }
            else if (value is IEnumerable<IGrouping<object, IJsonToken>> grouping)
            {
                JToken ReadOrParse(IJsonToken token)
                {
                    if (token.Type == JsonTokenType.Value)
                    {
                        return JToken.FromObject(token.AsValue().ToTypeOf<object>());
                    }
                    else
                    {
                        return CopyOf(token);
                    }
                }

                var grouped = new List<JToken>();

                foreach(var group in grouping)
                {
                    var json = new JObject
                    { 
                        ["key"] = JToken.FromObject(group.Key),
                        ["results"] = new JArray(group.Select(ReadOrParse))
                    };

                    grouped.Add(json);
                }

                return JsonToken.FromObject(JToken.FromObject(grouped));
            }
            else if (value is IEnumerable<IJsonToken> sequence)
            {
                return CreateArrayFrom(sequence);
            }
            else if (value is Dictionary<string, IJsonToken> dictionary)
            {
                var obj = new JObject();

                foreach(var pair in dictionary)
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

            var serializer = new JsonSerializer { ContractResolver = new CamelCasePropertyNamesContractResolver() };

            return JsonToken.FromObject(JToken.FromObject(value, serializer));
        }

        /// <summary>
        /// Copies a token to be put into a new array or object. A Newtonsoft token is cloned as it is, and any other is
        /// parsed from its JSON, without parsing date strings as dates. JToken.Parse() would parse them as dates, and
        /// writing them out again would give them in the machine's time zone (e.g. "2024-01-20T08:00:00+01:00" would
        /// become "2024-01-20T00:00:00-07:00"), and a date without an offset would gain one.
        /// </summary>
        private static JToken CopyOf(IJsonToken token)
        {
            if (token is JsonToken newtonsoftToken && newtonsoftToken.UnderlyingNode is JToken node)
            {
                return node.DeepClone();
            }

            return JsonToken.ParseWithoutDates(token.ToString());
        }

        public IJsonToken? Read(string json)
        {
            return JsonToken.Parse(json);
        }
    }
}
