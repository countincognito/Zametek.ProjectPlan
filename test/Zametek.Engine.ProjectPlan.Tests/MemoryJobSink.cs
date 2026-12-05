namespace Zametek.Engine.ProjectPlan.Tests
{
    // Keeps a job's outputs and messages in memory, in the order the job hands them over - bytes in, bytes out, the
    // way a service would keep them for its response. An output named in FailingOutputs is refused, as a file that
    // cannot be written refuses zpp's. OnWrite sees each output as the job hands it over, before the sink takes it, so
    // a test can act on the job while that output is being produced. OnRender sees it when its render writes the first
    // bytes, and so a test can act while the render runs. OnRendered sees it after the render ends, before the sink
    // keeps it.
    internal class MemoryJobSink
        : IJobSink
    {
        public List<(JobOutput Output, byte[] Content)> Outputs { get; } = [];

        public List<JobMessage> Messages { get; } = [];

        public HashSet<JobOutput> FailingOutputs { get; } = [];

        public Action<JobOutput>? OnWrite { get; init; }

        public Action<JobOutput>? OnRender { get; init; }

        public Action<JobOutput>? OnRendered { get; init; }

        public byte[] this[JobOutput output] => Outputs.Single(x => x.Output == output).Content;

        public async Task WriteOutputAsync(JobOutput output, Func<Stream, Task> write)
        {
            OnWrite?.Invoke(output);

            if (FailingOutputs.Contains(output))
            {
                throw new IOException($@"{output} refused");
            }

            using var stream = new FirstWriteStream(() => OnRender?.Invoke(output));
            await write(stream);
            OnRendered?.Invoke(output);
            Outputs.Add((output, stream.ToArray()));
        }

        public Task ReportAsync(JobMessage message)
        {
            Messages.Add(message);
            return Task.CompletedTask;
        }

        // A stream in memory that calls an action one time, at the first write to it.
        private sealed class FirstWriteStream(Action onFirstWrite)
            : MemoryStream
        {
            private Action? m_OnFirstWrite = onFirstWrite;

            public override void Write(byte[] buffer, int offset, int count)
            {
                Written();
                base.Write(buffer, offset, count);
            }

            public override void Write(ReadOnlySpan<byte> buffer)
            {
                Written();
                base.Write(buffer);
            }

            public override void WriteByte(byte value)
            {
                Written();
                base.WriteByte(value);
            }

            public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            {
                Written();
                return base.WriteAsync(buffer, offset, count, cancellationToken);
            }

            public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
            {
                Written();
                return base.WriteAsync(buffer, cancellationToken);
            }

            private void Written()
            {
                Action? onFirstWrite = m_OnFirstWrite;
                m_OnFirstWrite = null;
                onFirstWrite?.Invoke();
            }
        }
    }
}
