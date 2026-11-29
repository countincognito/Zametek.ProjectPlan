using System.Buffers;
using System.IO.Pipelines;

namespace Zametek.ProjectPlan.CommandLine
{
    // The body of a request as a stream over the reader that the web server gives, for the read of the parts of a form. Each
    // read of the reader ends here, also a read that CancelPendingRead stops (the time limit of a job). The stream of the web
    // server does not end such a read. The reader then stayed in its read, and after the answer the web server could not read
    // the rest of the body and drop it ("Reading is already in progress"). It closed the connection while the client still
    // sent, and on Linux the client then got "Broken pipe" and not the answer. The stream does not complete the reader: the web
    // server owns it.
    internal sealed class BodyReaderStream
        : Stream
    {
        private readonly PipeReader m_Reader;

        public BodyReaderStream(PipeReader reader)
        {
            ArgumentNullException.ThrowIfNull(reader);
            m_Reader = reader;
        }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            while (true)
            {
                ReadResult result = await m_Reader.ReadAsync(cancellationToken);
                ReadOnlySequence<byte> sequence = result.Buffer;

                if (result.IsCanceled)
                {
                    // Nothing of it is used, but the read ends, so that the reader can read again.
                    m_Reader.AdvanceTo(sequence.Start);
                    throw new OperationCanceledException();
                }

                if (!sequence.IsEmpty)
                {
                    // The length before the advance: after it, the reader can use the memory of the sequence again.
                    int length = (int)Math.Min(sequence.Length, buffer.Length);
                    ReadOnlySequence<byte> used = sequence.Slice(0, length);
                    used.CopyTo(buffer.Span);
                    m_Reader.AdvanceTo(used.End);
                    return length;
                }

                m_Reader.AdvanceTo(sequence.End);

                if (result.IsCompleted)
                {
                    return 0;
                }
            }
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            ValidateBufferArguments(buffer, offset, count);
            return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        }

        // The web server does not allow a read that waits for the body, and the read of the parts does not do one.
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
