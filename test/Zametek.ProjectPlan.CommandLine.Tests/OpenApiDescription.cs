using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LateApexEarlySpeed.Json.Schema;
using LateApexEarlySpeed.Json.Schema.Common;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Zametek.ProjectPlan.CommandLine.Tests
{
    // docs/openapi.yaml, the description of zpp serve's API, read as the tests hold the server to it: the document as JSON, its
    // references - of a response, a header, an example - followed, and each schema in it built to check JSON against. The
    // schemas are strict, which the description itself is not, as an answer may gain members in a later version: a member that
    // an answer has and its schema does not name is found, so that the description is changed with the API.
    internal sealed partial class OpenApiDescription
    {
        private const string c_SchemaBase = @"https://zpp.test/schemas/";
        private const string c_SchemaReference = @"#/components/schemas/";

        // The methods an operation of a path can be for.
        private static readonly string[] s_Methods = [@"get", @"put", @"post", @"delete", @"options", @"head", @"patch", @"trace"];

        // The schemas that others extend, and so cannot refuse the members those add.
        private static readonly string[] s_Bases = [@"Problem"];

        // The results are listed, as they are otherwise only valid or not, and a document that is not valid would have no errors to
        // show for it. The formats - a date, a URI - are checked too, because ValidateFormat asks for it: a test of the class
        // OpenApiDescriptionTests says so.
        private static readonly JsonSchemaOptions s_Validation = new() { OutputFormat = OutputFormat.List, ValidateFormat = true };

        // The strict schema of each component, by the URI that a reference to it has after Rewrite.
        private readonly Dictionary<Uri, string> m_Components = [];
        private readonly Dictionary<string, JsonValidator> m_Validators = [];

        private OpenApiDescription(JsonObject root)
        {
            Root = root;

            foreach ((string name, JsonNode? schema) in Components(@"schemas"))
            {
                JsonNode strict = Rewrite(schema ?? throw new InvalidOperationException(), isComponent: !s_Bases.Contains(name))
                    ?? throw new InvalidOperationException();
                m_Components[new Uri(c_SchemaBase + name)] = strict.ToJsonString();
            }
        }

        // The description, read once from where the project copies it to.
        public static OpenApiDescription Instance { get; } = FromFile(Path.Combine(AppContext.BaseDirectory, @"Docs", @"openapi.yaml"));

        public JsonObject Root { get; }

        // Each operation of each path: its method, in capitals, its path, and what the description says of it.
        public IReadOnlyList<(string Method, string Path, JsonObject Operation)> Operations => [.. Root[@"paths"]!.AsObject()
            .SelectMany(path => path.Value!.AsObject()
                .Where(x => s_Methods.Contains(x.Key))
                .Select(x => (x.Key.ToUpperInvariant(), path.Key, x.Value!.AsObject())))];

        public JsonObject Components(string kind)
        {
            return Root[@"components"]![kind]!.AsObject();
        }

        // What a reference points to - an object, a reference to another object, or not a reference at all.
        public JsonNode Resolve(JsonNode node)
        {
            ArgumentNullException.ThrowIfNull(node);

            while (node is JsonObject reference
                && reference[@"$ref"] is JsonValue pointer)
            {
                JsonNode? target = Root;

                foreach (string part in pointer.GetValue<string>().TrimStart('#').Split('/', StringSplitOptions.RemoveEmptyEntries))
                {
                    target = target?[part];
                }

                node = target ?? throw new InvalidOperationException($@"Nothing at {pointer}.");
            }

            return node;
        }

        // The path of the description that a path of a request is: itself, or the path with a parameter that it has the value of -
        // /v1/jobs/{requestId} for /v1/jobs/4bf92f3577b34da6a3ce929d0e0e4736. A path that the description does not have is itself.
        public string ToDescribedPath(string path)
        {
            ArgumentNullException.ThrowIfNull(path);

            string[] segments = path.Split('/');

            foreach ((string described, _) in Root[@"paths"]!.AsObject())
            {
                string[] template = described.Split('/');

                if (template.Length == segments.Length
                    && template.Zip(segments).All(x => x.First == x.Second || (x.First.StartsWith('{') && x.First.EndsWith('}') && x.Second.Length > 0)))
                {
                    return described;
                }
            }

            return path;
        }

        // The response an operation describes for a status, with its references followed - or none, if it describes none.
        public JsonObject? FindResponse(
            string method,
            string path,
            int status)
        {
            JsonNode? response = Root[@"paths"]![path]?[method.ToLowerInvariant()]?[@"responses"]?[status.ToString(CultureInfo.InvariantCulture)];
            return response is null ? null : Resolve(response).AsObject();
        }

        // What is wrong with a JSON document, as a schema says it should be: nothing, when it is as it says. The schema is a node of
        // the description - a reference to a component, or one of its own - and a member that it does not name is wrong.
        public IReadOnlyList<string> Validate(
            JsonNode schema,
            JsonElement instance)
        {
            ArgumentNullException.ThrowIfNull(schema);

            ValidationResult result = Build(schema).Validate(instance, s_Validation);

            if (result.IsValid)
            {
                return [];
            }

            string[] errors = [.. result.ValidationErrors.Select(x => $@"{x.InstanceLocation} {x.Keyword}: {x.ErrorMessage}").Distinct()];
            return errors.Length > 0 ? errors : [@"does not fit the schema"];
        }

        public static OpenApiDescription FromFile(string path)
        {
            using var reader = new StreamReader(path);
            return new OpenApiDescription((JsonObject)(Parse(reader) ?? throw new InvalidOperationException()));
        }

        public static OpenApiDescription FromText(string yaml)
        {
            using var reader = new StringReader(yaml);
            return new OpenApiDescription((JsonObject)(Parse(reader) ?? throw new InvalidOperationException()));
        }

        // The document as the JSON it stands for.
        public static JsonNode? Parse(TextReader reader)
        {
            var yaml = new YamlStream();
            yaml.Load(reader);

            return ToJson(yaml.Documents[0].RootNode);
        }

        // The document as the JSON it stands for: a plain scalar is the null, the boolean or the number it spells, and any other is
        // the text it is, as YAML 1.2's core schema has it.
        private static JsonNode? ToJson(YamlNode node)
        {
            return node switch
            {
                YamlMappingNode mapping => new JsonObject(mapping.Children.Select(x => KeyValuePair.Create(((YamlScalarNode)x.Key).Value ?? string.Empty, ToJson(x.Value)))),
                YamlSequenceNode sequence => new JsonArray(sequence.Children.Select(ToJson).ToArray()),
                YamlScalarNode scalar => ToJsonScalar(scalar),
                _ => throw new InvalidOperationException(),
            };
        }

        private static JsonNode? ToJsonScalar(YamlScalarNode scalar)
        {
            string value = scalar.Value ?? string.Empty;

            if (scalar.Style != ScalarStyle.Plain)
            {
                return JsonValue.Create(value);
            }

            if (value is "" or "~" or "null" or "Null" or "NULL")
            {
                return null;
            }

            if (value is "true" or "True" or "TRUE")
            {
                return JsonValue.Create(true);
            }

            if (value is "false" or "False" or "FALSE")
            {
                return JsonValue.Create(false);
            }

            if (WholeNumber().IsMatch(value)
                && long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long whole))
            {
                // An int where it is one, as a reader of a status or a limit asks for.
                return whole is >= int.MinValue and <= int.MaxValue
                    ? JsonValue.Create((int)whole)
                    : JsonValue.Create(whole);
            }

            if (RealNumber().IsMatch(value)
                && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double real))
            {
                return JsonValue.Create(real);
            }

            return JsonValue.Create(value);
        }

        // A copy of a schema that refers to the schemas of the components as the registry has them, and - for a component that
        // is an object, and no other schema's base - refuses the members that nothing in it names.
        private static JsonNode? Rewrite(
            JsonNode? node,
            bool isComponent = false)
        {
            JsonNode? copy = node switch
            {
                JsonObject obj => new JsonObject(obj.Select(x => KeyValuePair.Create(
                    x.Key,
                    x.Key == @"$ref" && x.Value is JsonValue reference && reference.TryGetValue(out string? target) && target.StartsWith(c_SchemaReference, StringComparison.Ordinal)
                        ? JsonValue.Create(c_SchemaBase + target[c_SchemaReference.Length..])
                        : Rewrite(x.Value)))),
                JsonArray array => new JsonArray([.. array.Select(x => Rewrite(x))]),
                null => null,
                _ => node.DeepClone(),
            };

            if (isComponent
                && copy is JsonObject schema
                && (schema.ContainsKey(@"properties") || schema.ContainsKey(@"allOf") || IsObject(schema[@"type"])))
            {
                schema[@"unevaluatedProperties"] = false;
            }

            return copy;
        }

        private static bool IsObject(JsonNode? type)
        {
            return type switch
            {
                JsonValue value => value.TryGetValue(out string? name) && name == @"object",
                JsonArray array => array.Any(x => x is JsonValue value && value.TryGetValue(out string? name) && name == @"object"),
                _ => false,
            };
        }

        // A validator for a schema of the description, with the strict schema of each component that a reference can point to. A
        // schema that is checked again uses the validator that it had.
        private JsonValidator Build(JsonNode schema)
        {
            string key = (Rewrite(schema) ?? throw new InvalidOperationException()).ToJsonString();

            if (!m_Validators.TryGetValue(key, out JsonValidator? validator))
            {
                validator = new JsonValidator(key);

                foreach ((Uri id, string component) in m_Components)
                {
                    validator.AddExternalDocument(component, id);
                }

                m_Validators[key] = validator;
            }

            return validator;
        }

        [GeneratedRegex(@"^[-+]?[0-9]+$")]
        private static partial Regex WholeNumber();

        [GeneratedRegex(@"^[-+]?(\.[0-9]+|[0-9]+(\.[0-9]*)?)([eE][-+]?[0-9]+)?$")]
        private static partial Regex RealNumber();
    }
}
