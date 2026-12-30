using System.Text.Json;
using System.Text.Json.Nodes;

namespace StandardJsonConfiguration.Source;

internal static class JsonSerialization
{
    internal static ValueTask<T?> DeserializeAsync<T>(
        Stream utf8Json,
        JsonContract<T> contract,
        CancellationToken cancellationToken) =>
        contract.TypeInfo is not null
            ? JsonSerializer.DeserializeAsync(
                utf8Json,
                contract.TypeInfo,
                cancellationToken)
            : JsonSerializer.DeserializeAsync<T>(
                utf8Json,
                contract.Options,
                cancellationToken);

    internal static T? Deserialize<T>(JsonNode node, JsonContract<T> contract) =>
        contract.TypeInfo is not null
            ? node.Deserialize(contract.TypeInfo)
            : node.Deserialize<T>(contract.Options);

    internal static JsonObject SerializeToObject<T>(T value, JsonContract<T> contract) =>
        (contract.TypeInfo is not null
            ? JsonSerializer.SerializeToNode(value, contract.TypeInfo)
            : JsonSerializer.SerializeToNode(value, contract.Options)) as JsonObject
        ?? throw new NotSupportedException($"The configuration type '{typeof(T)}' is not a JSON object.");

    internal static async Task<JsonObject?> ReadObjectAsync<T>(
        Stream utf8Json,
        JsonContract<T> contract,
        CancellationToken cancellationToken) =>
        await JsonNode.ParseAsync(
            utf8Json,
            documentOptions: new()
            {
                AllowTrailingCommas = contract.Options.AllowTrailingCommas,
                CommentHandling = contract.Options.ReadCommentHandling,
                AllowDuplicateProperties = false
            },
            cancellationToken: cancellationToken).ConfigureAwait(false) as JsonObject;

    internal static Task SerializeAsync<T>(
        Stream utf8Json,
        T value,
        JsonContract<T> contract,
        CancellationToken cancellationToken) =>
        contract.TypeInfo is not null
            ? JsonSerializer.SerializeAsync(
                utf8Json,
                value,
                contract.TypeInfo,
                cancellationToken)
            : JsonSerializer.SerializeAsync(
                utf8Json,
                value,
                contract.Options,
                cancellationToken);
}