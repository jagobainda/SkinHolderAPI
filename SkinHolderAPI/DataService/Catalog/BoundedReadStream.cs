namespace SkinHolderAPI.DataService.Catalog;

internal sealed class BoundedReadStream(Stream inner, long maxBytes, IDisposable? owner = null) : Stream
{
    private readonly long _maxBytes = maxBytes >= 0 ? maxBytes : throw new ArgumentOutOfRangeException(nameof(maxBytes));
    private long _bytesRead;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override void Flush() => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override int Read(byte[] buffer, int offset, int count) =>
        Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        if (buffer.Length == 0)
            return 0;

        var toRead = ComputeReadCount(buffer.Length);
        var read = inner.Read(buffer[..toRead]);
        RecordBytesRead(read);
        return read;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (buffer.Length == 0)
            return 0;

        var toRead = ComputeReadCount(buffer.Length);
        var read = await inner.ReadAsync(buffer[..toRead], cancellationToken);
        RecordBytesRead(read);
        return read;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            inner.Dispose();
            owner?.Dispose();
        }

        base.Dispose(disposing);
    }

    public override async ValueTask DisposeAsync()
    {
        await inner.DisposeAsync();
        owner?.Dispose();
    }

    private int ComputeReadCount(int requested)
    {
        var remaining = _maxBytes - _bytesRead;
        if (remaining < 0)
            throw CreateLimitExceededException();

        return remaining < requested ? (int)remaining + 1 : requested;
    }

    private void RecordBytesRead(int read)
    {
        _bytesRead += read;
        if (_bytesRead > _maxBytes)
            throw CreateLimitExceededException();
    }

    private InvalidDataException CreateLimitExceededException() =>
        new($"El tamaño del documento supera el límite permitido de {_maxBytes} bytes.");
}
