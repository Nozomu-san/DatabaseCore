using System.Buffers;

namespace StandardJsonConfiguration.Source;

public static class JsonStore
{
    private const int BufferSize = 64 * 1024;
    private static readonly byte[] TrailingNewLine = [(byte)'\n'];

    public static Task<bool> WriteIfChangedAsync<T>(
        string path,
        T value,
        JsonContract<T> contract,
        CancellationToken cancellationToken = default) =>
        WriteCoreAsync(path, value, contract, false, cancellationToken);

    public static Task<bool> CreateIfMissingAsync<T>(
        string path,
        T value,
        JsonContract<T> contract,
        CancellationToken cancellationToken = default) =>
        WriteCoreAsync(path, value, contract, true, cancellationToken);

    private static async Task<bool> WriteCoreAsync<T>(
        string path,
        T value,
        JsonContract<T> contract,
        bool missingOnly,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(contract);

        cancellationToken.ThrowIfCancellationRequested();
        string target = Path.GetFullPath(path);
        if (missingOnly && File.Exists(target))
        {
            return false;
        }

        string? directory = Path.GetDirectoryName(target);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            await Task.Run(
                () => Directory.CreateDirectory(directory),
                cancellationToken).ConfigureAwait(false);
        }

        string fileName = Path.GetFileName(target);
        string temporary = Path.Combine(
            directory ?? Directory.GetCurrentDirectory(),
            $".{fileName}.{Guid.NewGuid():N}.tmp");

        try
        {
            FileStream output = new(
                temporary,
                new FileStreamOptions
                {
                    Mode = FileMode.CreateNew,
                    Access = FileAccess.Write,
                    Share = FileShare.None,
                    BufferSize = BufferSize,
                    Options = FileOptions.Asynchronous | FileOptions.SequentialScan
                });
            await using (output.ConfigureAwait(false))
            {
                await JsonSerialization.SerializeAsync(
                    output,
                    value,
                    contract,
                    cancellationToken).ConfigureAwait(false);
                await output.WriteAsync(
                    TrailingNewLine.AsMemory(),
                    cancellationToken).ConfigureAwait(false);
                await output.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            if (!missingOnly && await ContentsEqualAsync(
                target,
                temporary,
                cancellationToken).ConfigureAwait(false))
            {
                return false;
            }

            try
            {
                await Task.Run(
                    () => File.Move(temporary, target, overwrite: !missingOnly),
                    cancellationToken).ConfigureAwait(false);
                return true;
            }
            catch (IOException) when (missingOnly && File.Exists(target))
            {
                return false;
            }
        }
        finally
        {
            try
            {
                if (File.Exists(temporary))
                {
                    File.Delete(temporary);
                }
            }
            catch
            {
            }
        }
    }

    private static async Task<bool> ContentsEqualAsync(
        string leftPath,
        string rightPath,
        CancellationToken cancellationToken)
    {
        try
        {
            FileStream left = OpenSequentialRead(leftPath);
            await using var closingLeft = left.ConfigureAwait(false);
            FileStream right = OpenSequentialRead(rightPath);
            await using var closingRight = right.ConfigureAwait(false);

            if (left.Length != right.Length)
            {
                return false;
            }

            byte[] leftBuffer = ArrayPool<byte>.Shared.Rent(BufferSize);
            byte[] rightBuffer = ArrayPool<byte>.Shared.Rent(BufferSize);
            try
            {
                long remaining = left.Length;
                while (remaining > 0)
                {
                    int count = (int)Math.Min(BufferSize, remaining);
                    await left.ReadExactlyAsync(
                        leftBuffer.AsMemory(0, count),
                        cancellationToken).ConfigureAwait(false);
                    await right.ReadExactlyAsync(
                        rightBuffer.AsMemory(0, count),
                        cancellationToken).ConfigureAwait(false);
                    if (!leftBuffer.AsSpan(0, count)
                        .SequenceEqual(rightBuffer.AsSpan(0, count)))
                    {
                        return false;
                    }

                    remaining -= count;
                }

                return left.Position == left.Length && right.Position == right.Length;
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(leftBuffer);
                ArrayPool<byte>.Shared.Return(rightBuffer);
            }
        }
        catch (Exception exception) when (
            exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
    }

    private static FileStream OpenSequentialRead(string path) =>
        new(
            path,
            new FileStreamOptions
            {
                Mode = FileMode.Open,
                Access = FileAccess.Read,
                Share = FileShare.Read | FileShare.Delete,
                BufferSize = BufferSize,
                Options = FileOptions.Asynchronous | FileOptions.SequentialScan
            });
}