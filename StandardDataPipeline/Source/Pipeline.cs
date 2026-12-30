namespace StandardDataPipeline.Source;

public static class DataPipeline
{
    public static async Task<DataPipelineResult<T>> RunAsync<T>(
        IDataModule<T> module,
        IEnumerable<IDataProvider<T>> providers,
        DataPipelinePolicy? policy = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(providers);

        DataPipelinePolicy effectivePolicy = policy ?? new DataPipelinePolicy();
        ValidatePolicy(effectivePolicy);
        cancellationToken.ThrowIfCancellationRequested();

        IDataProvider<T>[] orderedProviders = [.. providers];
        for (int index = 0; index < orderedProviders.Length; ++index)
        {
            if (orderedProviders[index] is null)
            {
                throw new ArgumentException(
                    $"Provider at index {index} is null.",
                    nameof(providers));
            }
        }

        bool hasCurrent = effectivePolicy.StartWithDefault;
        T current = hasCurrent ? module.CreateDefault() : default!;
        bool completed = true;
        List<string> applied = [];
        List<DataValidationIssue> issues = [];
        List<DataProviderReport> reports = [];

        if (hasCurrent)
        {
            applied.Add("BuiltInDefault");
        }

        if (orderedProviders.Length != 0)
        {
            int concurrency = Math.Min(
                orderedProviders.Length,
                ResolveConcurrency(effectivePolicy.MaximumConcurrentProviders));
            Dictionary<int, Task<DataProviderResult<T>>> inFlight =
                [with(concurrency)];
            DataProviderResult<T>?[] ready =
                new DataProviderResult<T>?[orderedProviders.Length];
            using CancellationTokenSource pipelineCancellation =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            int nextProvider = 0;
            int nextToApply = 0;

            void StartProvider(int index)
            {
                pipelineCancellation.Token.ThrowIfCancellationRequested();
                Task<DataProviderResult<T>> task = LoadProviderAsync(
                    orderedProviders[index],
                    effectivePolicy.ProviderTimeout,
                    pipelineCancellation.Token);
                inFlight.Add(index, task);
            }

            try
            {
                for (; nextProvider < concurrency; ++nextProvider)
                {
                    StartProvider(nextProvider);
                }

                providerLoop:
                while (inFlight.Count != 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    Task<DataProviderResult<T>> finished =
                        await Task.WhenAny(inFlight.Values).ConfigureAwait(false);
                    int finishedIndex = inFlight.First(pair => ReferenceEquals(pair.Value, finished)).Key;
                    inFlight.Remove(finishedIndex);

                    ready[finishedIndex] = NormalizeResult(
                        orderedProviders[finishedIndex],
                        await finished.ConfigureAwait(false));

                    while (nextToApply < ready.Length &&
                           ready[nextToApply] is DataProviderResult<T> result)
                    {
                        ready[nextToApply] = null;
                        reports.Add(new(
                            result.Source,
                            result.Status,
                            result.Issues));
                        issues.AddRange(result.Issues);

                        if (!result.HasValue)
                        {
                            if (ResolveFailureMode(
                                    effectivePolicy,
                                    result.Status) is ProviderFailureMode.Stop)
                            {
                                completed = false;
                                break providerLoop;
                            }
                        }
                        else
                        {
                            T incoming = result.Value!;
                            if (!hasCurrent)
                            {
                                current = incoming;
                                hasCurrent = true;
                            }
                            else
                            {
                                current = module.Merge(current, incoming);
                            }

                            applied.Add(result.Source);
                        }

                        ++nextToApply;
                    }

                    while (nextProvider < orderedProviders.Length &&
                           nextProvider - nextToApply < concurrency)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        StartProvider(nextProvider);
                        ++nextProvider;
                    }
                }
            }
            finally
            {
                try
                {
                    await pipelineCancellation.CancelAsync().ConfigureAwait(false);
                }
                finally
                {
                    await Task.WhenAll(inFlight.Values.Select(
                        static pending => ObserveCompletionAsync(pending))).ConfigureAwait(false);
                }
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!hasCurrent)
        {
            completed = false;
            issues.Add(new(DataValidationSeverity.Error, "No data source was applied and built-in defaults were disabled."));
            current = module.CreateDefault();
        }
        else
        {
            DataValidationResult validation = module.Validate(current);
            issues.AddRange(validation.Issues);
        }

        return new(
            current,
            applied.AsReadOnly(),
            reports.AsReadOnly(),
            issues.AsReadOnly(),
            completed);
    }

    private static async Task<DataProviderResult<T>> LoadProviderAsync<T>(
        IDataProvider<T> provider,
        TimeSpan? timeout,
        CancellationToken cancellationToken)
    {
        using CancellationTokenSource deadline =
            CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        CancellationToken providerToken = deadline.Token;
        try
        {
            deadline.CancelAfter(timeout ?? Timeout.InfiniteTimeSpan);
            providerToken.ThrowIfCancellationRequested();
            Task<DataProviderResult<T>>? task = provider.LoadAsync(providerToken);
            if (task is null)
            {
                return DataProviderResult<T>.Failure(
                    DataProviderStatus.Invalid, provider.Name,
                    new DataValidationIssue(DataValidationSeverity.Error,
                        $"Data provider '{provider.Name}' returned no task."));
            }
            DataProviderResult<T> result = await task.ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            providerToken.ThrowIfCancellationRequested();
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string detail = deadline.IsCancellationRequested
                ? "exceeded its configured timeout."
                : $"failed: {exception.Message}";
            return DataProviderResult<T>.Failure(
                DataProviderStatus.Unavailable, provider.Name,
                new DataValidationIssue(DataValidationSeverity.Error,
                    $"Data provider '{provider.Name}' {detail}"));
        }
    }

    private static async Task ObserveCompletionAsync<T>(Task<DataProviderResult<T>> task)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
        }
    }

    private static DataProviderResult<T> NormalizeResult<T>(
        IDataProvider<T> provider,
        DataProviderResult<T> result)
    {
        string source = string.IsNullOrWhiteSpace(result.Source)
            ? provider.Name
            : result.Source;

        if (result.Status is DataProviderStatus.Success && !result.HasValue)
        {
            return DataProviderResult<T>.Failure(
                DataProviderStatus.Invalid,
                source,
                new DataValidationIssue(
                    DataValidationSeverity.Error,
                    $"Data provider '{provider.Name}' reported success without a value."));
        }

        return result with
        {
            Source = string.IsNullOrWhiteSpace(source)
                ? "Unknown"
                : source.Trim(),
            Issues = result.Issues ?? []
        };
    }

    private static ProviderFailureMode ResolveFailureMode(
        DataPipelinePolicy policy,
        DataProviderStatus status) =>
        status switch
        {
            DataProviderStatus.Missing => policy.MissingProvider,
            DataProviderStatus.Invalid => policy.InvalidProvider,
            _ => policy.UnavailableProvider
        };

    private static int ResolveConcurrency(int? configured)
    {
        if (configured is int explicitValue)
        {
            return explicitValue;
        }

        return Math.Max(1, Environment.ProcessorCount);
    }

    private static void ValidatePolicy(DataPipelinePolicy policy)
    {
        if (policy.MaximumConcurrentProviders is int configured &&
            configured <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(policy),
                configured,
                $"{nameof(policy.MaximumConcurrentProviders)} must be greater than zero when specified.");
        }

        if (policy.ProviderTimeout is TimeSpan timeout &&
            timeout != Timeout.InfiniteTimeSpan &&
            (timeout <= TimeSpan.Zero || timeout.TotalMilliseconds > uint.MaxValue - 1d))
        {
            throw new ArgumentOutOfRangeException(
                nameof(policy),
                timeout,
                $"{nameof(policy.ProviderTimeout)} must be a positive supported timer duration or Timeout.InfiniteTimeSpan.");
        }
    }
}