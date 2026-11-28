using Serilog;
using Serilog.Core;
using Serilog.Events;
using Shouldly;
using System.Net.Sockets;
using System.Text;
using Xunit;

namespace Zametek.ProjectPlan.CommandLine.Tests
{
    /// <summary>
    /// The time limit of a job stops the read of the body of a request, and the client can still send the rest of the body
    /// while the server answers. The server reads that rest and drops it, so that the client can read the answer, and then it
    /// closes the connection. Before, the web server could not read the rest ("automatic draining of the request body failed
    /// because the body reader is in an invalid state", event 67 of Kestrel), and it closed the connection at once. On Linux,
    /// the client then got "Broken pipe" and not the answer (from the release checks of 0.11.0-beta.3 in WSL). The log of the
    /// web server is the static log of Serilog, and so these tests run with the other tests that change it.
    /// </summary>
    [Collection(ProgramExitCodeTests.CollectionName)]
    public class UploadTimeLimitTests
        : IClassFixture<EngineFixture>, IDisposable
    {
        // The event of Kestrel when it cannot read the rest of the body after the answer.
        private const int c_DrainFailedEventId = 67;

        private readonly EngineFixture m_Engine;
        private readonly ILogger m_PreviousLogger;

        public UploadTimeLimitTests(EngineFixture engine)
        {
            m_Engine = engine;
            m_PreviousLogger = Log.Logger;
        }

        public void Dispose()
        {
            Log.Logger = m_PreviousLogger;
        }

        // What the web server logs when it cannot read the rest of the body after the answer.
        private sealed class DrainFailureSink
            : ILogEventSink
        {
            private readonly List<string> m_Failures = [];

            public IReadOnlyList<string> Failures
            {
                get
                {
                    lock (m_Failures)
                    {
                        return [.. m_Failures];
                    }
                }
            }

            public void Emit(LogEvent logEvent)
            {
                if (logEvent.Properties.TryGetValue(@"SourceContext", out LogEventPropertyValue? source)
                    && source is ScalarValue { Value: string context }
                    && context.StartsWith(@"Microsoft.AspNetCore.Server.Kestrel", StringComparison.Ordinal)
                    && logEvent.Properties.TryGetValue(@"EventId", out LogEventPropertyValue? eventId)
                    && eventId is StructureValue structure
                    && structure.Properties.Any(x => x.Name == @"Id" && x.Value is ScalarValue { Value: c_DrainFailedEventId }))
                {
                    lock (m_Failures)
                    {
                        m_Failures.Add(logEvent.RenderMessage());
                    }
                }
            }
        }

        [Theory]
        [InlineData(@"/v1/projects/compile")]
        [InlineData(@"/v1/projects/scenarios")]
        public async Task Post_Given_ABodyThatTheTimeLimitStopsAndItsRestAfterTheAnswer_Then_TheServerReadsTheRestAndTheConnectionEndsWithNoReset(string path)
        {
            // The web server takes the log when it starts. Thus, the log of this test is the static log only while this server
            // starts, and a server of a different test that starts later does not write to it.
            var drain = new DrainFailureSink();
            RunningServer server;
            Log.Logger = new LoggerConfiguration().MinimumLevel.Warning().WriteTo.Sink(drain).CreateLogger();

            try
            {
                // A limit of no time at all stops the read of the body at once.
                server = await RunningServer.StartAsync(
                    m_Engine.JobRunner,
                    new ServeSettings { Limits = new ServeLimits { JobTimeoutSeconds = 0 } });
            }
            finally
            {
                Log.Logger = m_PreviousLogger;
            }

            await using RunningServer _ = server;
            var address = new Uri(server.Address);
            using var tcp = new TcpClient();
            await tcp.ConnectAsync(address.Host, address.Port);
            NetworkStream stream = tcp.GetStream();
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));

            // The head of a request of 100,000 bytes, and the first bytes of its one part.
            const int length = 100_000;
            byte[] start = Encoding.ASCII.GetBytes("--x\r\nContent-Disposition: form-data; name=\"project\"; filename=\"plan.zpp\"\r\n\r\n{");
            await stream.WriteAsync(
                Encoding.ASCII.GetBytes(
                    $"POST {path} HTTP/1.1\r\nHost: {address.Authority}\r\nAccept: application/json\r\n"
                    + $"Content-Type: multipart/form-data; boundary=x\r\nContent-Length: {length}\r\n\r\n"),
                limit.Token);
            await stream.WriteAsync(start, limit.Token);

            // The head of the answer comes while the body is not complete.
            string head = await ReadHeadAsync(stream, limit.Token);

            head.ShouldStartWith(@"HTTP/1.1 503");
            head.ShouldContain("\r\nConnection: close\r\n");

            // The client sends the rest of the body after the answer, in four writes. The server reads it, and then it closes
            // the connection: the stream ends, and the connection is not reset.
            Exception? failure = await Record.ExceptionAsync(async () =>
            {
                byte[] rest = new byte[length - start.Length];
                int part = (rest.Length / 4) + 1;

                for (int sent = 0; sent < rest.Length; sent += part)
                {
                    await stream.WriteAsync(rest.AsMemory(sent, Math.Min(part, rest.Length - sent)), limit.Token);
                }

                byte[] buffer = new byte[8192];

                while (await stream.ReadAsync(buffer, limit.Token) > 0)
                {
                }
            });

            drain.Failures.ShouldBeEmpty();
            failure.ShouldBeNull();
        }

        // What the server sent up to the end of the head of its answer, and perhaps a part of the body after it.
        private static async Task<string> ReadHeadAsync(NetworkStream stream, CancellationToken cancellationToken)
        {
            var answer = new StringBuilder();
            byte[] buffer = new byte[8192];

            while (!answer.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
            {
                int read = await stream.ReadAsync(buffer, cancellationToken);

                if (read == 0)
                {
                    break;
                }

                answer.Append(Encoding.UTF8.GetString(buffer, 0, read));
            }

            return answer.ToString();
        }
    }
}
