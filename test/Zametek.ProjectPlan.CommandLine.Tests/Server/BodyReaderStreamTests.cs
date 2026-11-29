using Shouldly;
using System.Buffers;
using System.IO.Pipelines;
using Xunit;

namespace Zametek.ProjectPlan.CommandLine.Tests
{
    /// <summary>
    /// The server reads the parts of a form through BodyReaderStream, and the time limit of a job stops that read with
    /// CancelPendingRead. The stream of the web server did not end such a read, and the reader stayed in it. After the answer,
    /// the web server then could not read the rest of the body, and on Linux the client got "Broken pipe" and not the answer
    /// (from the release checks of 0.11.0-beta.3 in WSL).
    /// </summary>
    public class BodyReaderStreamTests
    {
        [Fact]
        public async Task ReadAsync_Given_AReadThatCancelPendingReadStops_Then_OperationCanceledAndTheReaderCanReadAgain()
        {
            var pipe = new Pipe();
            await pipe.Writer.WriteAsync(new byte[] { 1, 2, 3 });
            using var stream = new BodyReaderStream(pipe.Reader);

            pipe.Reader.CancelPendingRead();

            await Should.ThrowAsync<OperationCanceledException>(() => stream.ReadAsync(new byte[8]).AsTask());

            // The read ended and used nothing. A reader that is still in a read throws "Reading is already in progress" here.
            pipe.Reader.TryRead(out ReadResult result).ShouldBeTrue();
            result.Buffer.ToArray().ShouldBe(new byte[] { 1, 2, 3 });
            pipe.Reader.AdvanceTo(result.Buffer.End);
        }

        [Fact]
        public async Task ReadAsync_Given_AReadThatWaitsForTheBodyWhenCancelPendingReadStopsIt_Then_OperationCanceledAndTheReaderCanReadAgain()
        {
            var pipe = new Pipe();
            using var stream = new BodyReaderStream(pipe.Reader);
            Task<int> read = stream.ReadAsync(new byte[8]).AsTask();

            // Nothing of the body has come.
            read.IsCompleted.ShouldBeFalse();

            pipe.Reader.CancelPendingRead();

            await Should.ThrowAsync<OperationCanceledException>(() => read);

            await pipe.Writer.WriteAsync(new byte[] { 4, 5 });
            ReadResult result = await pipe.Reader.ReadAsync();
            result.Buffer.ToArray().ShouldBe(new byte[] { 4, 5 });
            pipe.Reader.AdvanceTo(result.Buffer.End);
        }

        [Fact]
        public async Task ReadAsync_Given_ABodyInSeveralSegments_Then_EachByteInItsOrder()
        {
            byte[] body = [.. Enumerable.Range(0, 10_000).Select(x => (byte)(x % 251))];
            var pipe = new Pipe();
            await pipe.Writer.WriteAsync(body.AsMemory(0, 6_000));
            await pipe.Writer.WriteAsync(body.AsMemory(6_000));
            await pipe.Writer.CompleteAsync();

            // The pipe holds the body in more than one segment.
            pipe.Reader.TryRead(out ReadResult all).ShouldBeTrue();
            all.Buffer.IsSingleSegment.ShouldBeFalse();
            pipe.Reader.AdvanceTo(all.Buffer.Start);

            using var stream = new BodyReaderStream(pipe.Reader);
            using var read = new MemoryStream();

            // The buffer is smaller than a segment, and so the reads end in a segment and go across from one to the next.
            byte[] buffer = new byte[1_500];
            int count;

            while ((count = await stream.ReadAsync(buffer)) > 0)
            {
                read.Write(buffer, 0, count);
            }

            read.ToArray().ShouldBe(body);
        }

        [Fact]
        public async Task ReadAsync_Given_AnArrayAndAPlaceInIt_Then_TheBytesAtThatPlace()
        {
            var pipe = new Pipe();
            await pipe.Writer.WriteAsync(new byte[] { 7, 8, 9 });
            await pipe.Writer.CompleteAsync();
            using Stream stream = new BodyReaderStream(pipe.Reader);
            byte[] buffer = new byte[6];

            int count = await stream.ReadAsync(buffer, 2, 3, CancellationToken.None);

            count.ShouldBe(3);
            buffer.ShouldBe(new byte[] { 0, 0, 7, 8, 9, 0 });
        }

        [Fact]
        public async Task ReadAsync_Given_AReaderThatIsCompleted_Then_Zero()
        {
            var pipe = new Pipe();
            await pipe.Writer.CompleteAsync();
            using var stream = new BodyReaderStream(pipe.Reader);

            (await stream.ReadAsync(new byte[8])).ShouldBe(0);
            (await stream.ReadAsync(new byte[8])).ShouldBe(0);
        }

        // As the web server does for a body that is too large (BadHttpRequestException) or a client that went away.
        [Fact]
        public async Task ReadAsync_Given_AReaderThatFails_Then_TheExceptionOfTheReader()
        {
            var pipe = new Pipe();
            await pipe.Writer.CompleteAsync(new IOException(@"gone"));
            using var stream = new BodyReaderStream(pipe.Reader);

            IOException thrown = await Should.ThrowAsync<IOException>(() => stream.ReadAsync(new byte[8]).AsTask());

            thrown.Message.ShouldBe(@"gone");
        }

        // The web server owns the reader.
        [Fact]
        public async Task Dispose_Given_AStream_Then_TheReaderCanStillRead()
        {
            var pipe = new Pipe();
            var stream = new BodyReaderStream(pipe.Reader);

            await stream.DisposeAsync();
            await pipe.Writer.WriteAsync(new byte[] { 6 });

            pipe.Reader.TryRead(out ReadResult result).ShouldBeTrue();
            result.Buffer.ToArray().ShouldBe(new byte[] { 6 });
            pipe.Reader.AdvanceTo(result.Buffer.End);
        }
    }
}
