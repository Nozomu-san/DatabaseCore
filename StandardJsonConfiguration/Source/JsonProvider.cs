using System.Text.Json;
using System.Text.Json.Nodes;
using StandardDataPipeline.Source;

namespace StandardJsonConfiguration.Source;

internal sealed class JsonProvider<T> : IDataProvider<T>
{
    private readonly JsonContract<T> _contract;
    private readonly long? _maximumFileBytes;
    private readonly Func<T>? _createDefault;

    internal JsonProvider(
        string path,
        JsonContract<T> contract,
        long? maximumFileBytes,
        Func<T>? createDefault = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        Name = Path.GetFullPath(path);
        _contract = contract ?? throw new ArgumentNullException(nameof(contract));
        _maximumFileBytes = maximumFileBytes;
        _createDefault = createDefault;
    }

    public string Name { get; }

    internal JsonObject? Normalized { get; private set; }

    private DataProviderResult<T> Missing()
    {
        if (_createDefault is not null)
        {
            Normalized = JsonSerialization.SerializeToObject(_createDefault(), _contract);
            foreach (string key in _contract.UnavailableKeys)
            {
                Normalized.Remove(key);
            }
        }

        return DataProviderResult<T>.Missing(Name);
    }

    private async Task<DataProviderResult<T>> ReadNormalizedAsync(
        Stream stream,
        Func<T> createDefault,
        CancellationToken cancellationToken)
    {
        if (await JsonSerialization.ReadObjectAsync(stream, _contract, cancellationToken)
            .ConfigureAwait(false) is not { } file)
        {
            return DataProviderResult<T>.Failure(
                DataProviderStatus.Invalid,
                Name,
                new DataValidationIssue(
                    DataValidationSeverity.Error,
                    $"JSON '{Name}' must be an object."));
        }

        JsonObject known = JsonSerialization.SerializeToObject(createDefault(), _contract);
        JsonObject written = [];
        List<DataValidationIssue> issues = [];
        bool isChanged = false;
        foreach (string key in known.Select(static item => item.Key).ToArray())
        {
            if (_contract.UnavailableKeys.Contains(key))
            {
                isChanged |= file.Remove(key);
                continue;
            }

            if (!file.TryGetPropertyValue(key, out JsonNode? value))
            {
                isChanged = true;
            }
            else if (IsUnderstood(known, key, value))
            {
                known[key] = value?.DeepClone();
            }
            else
            {
                isChanged = true;
                issues.Add(new(
                    DataValidationSeverity.Warning,
                    $"JSON '{Name}': the value of '{key}' is not understood, the default is used."));
            }

            written[key] = known[key]?.DeepClone();
        }

        foreach (var (key, value) in file)
        {
            if (!written.ContainsKey(key)) written[key] = value?.DeepClone();
        }

        Normalized = isChanged ? written : null;
        T? result = JsonSerialization.Deserialize(known, _contract);
        return result is null
            ? DataProviderResult<T>.Failure(
                DataProviderStatus.Invalid,
                Name,
                new DataValidationIssue(
                    DataValidationSeverity.Error,
                    $"JSON '{Name}' produced no value."))
            : new(DataProviderStatus.Success, result, Name, issues);
    }

    private bool IsUnderstood(JsonObject known, string key, JsonNode? value)
    {
        JsonObject trial = (JsonObject)known.DeepClone();
        trial[key] = value?.DeepClone();
        try
        {
            return JsonSerialization.Deserialize(trial, _contract) is not null;
        }
        catch (Exception exception) when (
            exception is JsonException or NotSupportedException)
        {
            return false;
        }
    }

    public async Task<DataProviderResult<T>> LoadAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            FileStream stream = await Task.Run(
                () => new FileStream(
                    Name,
                    new FileStreamOptions
                    {
                        Mode = FileMode.Open,
                        Access = FileAccess.Read,
                        Share = FileShare.Read | FileShare.Delete,
                        BufferSize = 64 * 1024,
                        Options = FileOptions.Asynchronous | FileOptions.SequentialScan
                    }),
                cancellationToken).ConfigureAwait(false);
            await using var closing = stream.ConfigureAwait(false);

            if (stream.Length == 0)
            {
                return Missing();
            }

            if (_maximumFileBytes is long maximum &&
                stream.Length > maximum)
            {
                return TooLarge(stream.Length, maximum);
            }

            if (_createDefault is { } createDefault)
            {
                return await ReadNormalizedAsync(stream, createDefault, cancellationToken)
                    .ConfigureAwait(false);
            }

            T? value = await JsonSerialization.DeserializeAsync(
                stream,
                _contract,
                cancellationToken).ConfigureAwait(false);

            if (_maximumFileBytes is long limit &&
                stream.Position > limit)
            {
                return TooLarge(stream.Position, limit);
            }

            if (value is IJsonSourced sourced)
            {
                sourced.Source = Name;
            }

            return value is null
                ? DataProviderResult<T>.Failure(
                    DataProviderStatus.Invalid,
                    Name,
                    new DataValidationIssue(
                        DataValidationSeverity.Error,
                        $"JSON '{Name}' produced no value."))
                : DataProviderResult<T>.Success(value, Name);
        }
        catch (Exception exception) when (
            exception is FileNotFoundException or
            DirectoryNotFoundException)
        {
            return Missing();
        }
        catch (Exception exception) when (
            exception is JsonException or NotSupportedException)
        {
            return DataProviderResult<T>.Failure(
                DataProviderStatus.Invalid,
                Name,
                new DataValidationIssue(
                    DataValidationSeverity.Error,
                    $"JSON '{Name}' is invalid: {exception.Message}"));
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            return DataProviderResult<T>.Failure(
                DataProviderStatus.Unavailable,
                Name,
                new DataValidationIssue(
                    DataValidationSeverity.Error,
                    $"JSON '{Name}' is unavailable: {exception.Message}"));
        }
    }

    private DataProviderResult<T> TooLarge(long bytes, long maximum) =>
        DataProviderResult<T>.Failure(
            DataProviderStatus.Invalid,
            Name,
            new DataValidationIssue(
                DataValidationSeverity.Error,
                $"JSON '{Name}' is {bytes} bytes and exceeds the configured limit of {maximum} bytes."));
}

internal sealed class FixedJsonProvider<T>(
    DataProviderResult<T> result) : IDataProvider<T>
{
    private readonly DataProviderResult<T> _result = result;

    public string Name { get; } = result.Source;

    public Task<DataProviderResult<T>> LoadAsync(
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(_result);
    }
}