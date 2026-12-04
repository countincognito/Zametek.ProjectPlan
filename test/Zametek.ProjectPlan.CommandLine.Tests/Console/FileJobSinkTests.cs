using Shouldly;
using System.Text;
using Xunit;
using Zametek.Engine.ProjectPlan;

namespace Zametek.ProjectPlan.CommandLine.Tests
{
    /// <summary>
    /// Tests for zpp's end of a job: each output goes to the file that the options name for it, and a write that throws,
    /// as the write of a cancelled job does, leaves no file and changes no file. Each message is printed on the console
    /// zpp gives the sink, as the desktop would show it in a dialog.
    /// </summary>
    public sealed class FileJobSinkTests
        : IDisposable
    {
        private readonly string m_TempDirectory;

        public FileJobSinkTests()
        {
            m_TempDirectory = Path.Combine(Path.GetTempPath(), $@"zpp-tests-{Guid.NewGuid():N}");
            Directory.CreateDirectory(m_TempDirectory);
        }

        public void Dispose()
        {
            Directory.Delete(m_TempDirectory, recursive: true);
        }

        private string Workbook => Path.Combine(m_TempDirectory, @"export.xlsx");

        private FileJobSink Sink() =>
            new(new Dictionary<JobOutput, string> { [JobOutput.ScenarioExport] = Workbook }, new RecordingJobConsole());

        // The write of a job that was cancelled while it rendered: the bytes are there, and then the check of the token
        // throws.
        private static async Task CancelledAfterItRendered(Stream stream)
        {
            await stream.WriteAsync(Encoding.UTF8.GetBytes(@"rendered after the cancel"));
            throw new OperationCanceledException();
        }

        [Fact]
        public async Task WriteOutputAsync_Given_AWrite_Then_WritesItsBytesToTheFile()
        {
            await Sink().WriteOutputAsync(JobOutput.ScenarioExport, async stream => await stream.WriteAsync(Encoding.UTF8.GetBytes(@"new")));

            (await File.ReadAllTextAsync(Workbook)).ShouldBe(@"new");
            Directory.GetFiles(m_TempDirectory).ShouldBe([Workbook]);
        }

        [Fact]
        public async Task WriteOutputAsync_Given_AWriteThatACancelStops_Then_ThrowsAndMakesNoFile()
        {
            await Should.ThrowAsync<OperationCanceledException>(() => Sink().WriteOutputAsync(JobOutput.ScenarioExport, CancelledAfterItRendered));

            Directory.GetFiles(m_TempDirectory).ShouldBeEmpty();
        }

        [Fact]
        public async Task WriteOutputAsync_Given_AWriteThatACancelStopsAndAFileFromBefore_Then_TheFileStaysAsItWas()
        {
            byte[] before = Encoding.UTF8.GetBytes(@"from before the run");
            await File.WriteAllBytesAsync(Workbook, before);
            DateTime writtenBefore = File.GetLastWriteTimeUtc(Workbook);

            await Should.ThrowAsync<OperationCanceledException>(() => Sink().WriteOutputAsync(JobOutput.ScenarioExport, CancelledAfterItRendered));

            (await File.ReadAllBytesAsync(Workbook)).ShouldBe(before);
            File.GetLastWriteTimeUtc(Workbook).ShouldBe(writtenBefore);
            Directory.GetFiles(m_TempDirectory).ShouldBe([Workbook]);
        }

        [Fact]
        public async Task ReportAsync_Given_AnError_Then_PrintsItOnTheConsolesStderr()
        {
            var console = new RecordingJobConsole();
            var sink = new FileJobSink(new Dictionary<JobOutput, string>(), console);

            await sink.ReportAsync(new JobMessage(JobMessageKind.Error, @"Error", string.Empty, @"The chart could not be saved"));

            console.Calls.ShouldHaveSingleItem().ShouldBe(RecordingJobConsole.ErrorLine(@"Error: The chart could not be saved"));
        }

        [Fact]
        public async Task ReportAsync_Given_Information_Then_PrintsItOnTheConsolesStdout()
        {
            var console = new RecordingJobConsole();
            var sink = new FileJobSink(new Dictionary<JobOutput, string>(), console);

            await sink.ReportAsync(new JobMessage(JobMessageKind.Information, @"Information", string.Empty, @"The plan was saved"));

            console.Calls.ShouldHaveSingleItem().ShouldBe(RecordingJobConsole.Line(@"Information: The plan was saved"));
        }
    }
}
