using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.IO.Pipelines;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Zametek.Common.ProjectPlan;
using Zametek.Engine.ProjectPlan;
using Zametek.ViewModel.ProjectPlan;

namespace Zametek.ProjectPlan.CommandLine
{
    // zpp serve's API. A request to compile a project - POST /v1/projects/compile - comes as multipart/form-data: the
    // project as a file named project, as zpp's --input takes it, or named import, as its --import does, with the options as
    // JSON in a part named options (see CompileOptions). It is answered with the project's metrics, what its simulation
    // found if the request asked for one, and the outputs it produced (see CompileResponse): as JSON, or - when the request
    // accepts application/zip - as a zip of the outputs, with the rest in result.json. Asked to include the console, it
    // also says what zpp would have printed and exited with. POST /v1/projects/scenarios lists a project's scenarios, as
    // --list-scenarios does, GET /v1/info says what the server is, and GET /v1/openapi gives the description of the API.
    // What cannot be answered is a problem (see ProblemResponse), with the status that says why: a request that cannot be
    // understood is 400, one whose content is not valid, or whose project cannot be processed, is 422, and whatever the
    // server did not expect, or cannot do now, is 500 or 503.
    internal class ProjectEndpoints
    {
        #region Fields

        private const string c_ProjectPart = @"project";
        private const string c_ImportPart = @"import";
        private const string c_OptionsPart = @"options";

        // The most problems of a workbook that a response lists, in its errors and in its console. A workbook can have thousands,
        // and a response is not the place for them: the total is said, and the caller has the file to look at.
        private const int c_MaximumImportProblems = 100;
        private const string c_IncludeParameter = @"include";
        private const string c_ConsoleInclusion = @"console";
        private const string c_JsonMediaType = @"application/json";
        private const string c_ZipMediaType = @"application/zip";
        private const string c_AcceptHeader = @"Accept";
        private const string c_AcceptPostHeader = @"Accept-Post";
        private const string c_AcceptEncodingHeader = @"Accept-Encoding";
        private const string c_BrotliEncoding = @"br";
        private const string c_GzipEncoding = @"gzip";
        private const string c_AnyEncoding = @"*";
        private const string c_InfoCacheControl = @"private, max-age=60";
        private const string c_InfoContentType = @"application/json; charset=utf-8";
        private const string c_DescriptionCacheControl = @"public, max-age=3600";
        private const string c_DescriptionResourceName = @"openapi.yaml";
        private const string c_ProjectSchemaResourceName = @"zpp.schema.json";
        private const string c_ResultFilename = @"result.json";

        // Where the parts of a request are, as a JSON pointer: the request, as OpenAPI models a multipart body, is an object
        // whose properties are its parts.
        private const string c_RequestPointer = @"#";

        // The media types that the description of the API is offered as, the first being the answer to a request that asks for
        // none in particular: that of a description of OpenAPI in YAML, and then YAML as such (RFC 9512).
        internal const string DescriptionMediaType = @"application/openapi+yaml";
        internal const string YamlMediaType = @"application/yaml";

        // The media types that the schema of the project file is offered as: that of a JSON Schema, and then JSON as such.
        internal const string ProjectSchemaMediaType = @"application/schema+json";

        // The media type of the body of each POST.
        internal const string MultipartMediaType = @"multipart/form-data";

        // The earliest and latest times a zip can stamp on its files.
        private static readonly DateTime s_EarliestZipTime = new(1980, 1, 1);
        private static readonly DateTime s_LatestZipTime = new(2107, 12, 31, 23, 59, 58);

        // What ends a path in the name of a file that a client sent, on any system.
        private static readonly char[] s_UploadNameSeparators = ['/', '\\', ':'];

        private static readonly string[] s_DescriptionMediaTypes = [DescriptionMediaType, YamlMediaType];

        // The description of the API as it was embedded when the server was built, and its compressed forms, each with its strong
        // ETag: read when first asked for, and each form compressed when first asked for.
        private static readonly Lazy<FixedBody> s_Description = new(() => new FixedBody(ReadResource(c_DescriptionResourceName)));

        private static readonly string[] s_ProjectSchemaMediaTypes = [ProjectSchemaMediaType, c_JsonMediaType];

        // The schema of the project file as it was embedded when the server was built, and its compressed forms, each with its
        // strong ETag: read when first asked for, and each form compressed when first asked for.
        private static readonly Lazy<FixedBody> s_ProjectSchema = new(() => new FixedBody(ReadResource(c_ProjectSchemaResourceName)));

        // The part of the path of a job that is its id.
        private const string c_RequestIdRoute = @"requestId";
        private const int c_RequestIdLength = 32;

        // The route of the status of a job, as the log says it: the template, and not the path of a request.
        private const string c_JobRoute = JobServer.ApiPath + JobServer.JobRoute;

        private readonly JobRunner m_JobRunner;
        private readonly ServeLimits m_Limits;
        private readonly RunningJobs m_RunningJobs;
        private readonly TimeProvider m_TimeProvider;
        private readonly ILogger<ProjectEndpoints> m_Logger;

        #endregion

        #region Ctors

        public ProjectEndpoints(
            JobRunner jobRunner,
            ServeLimits limits,
            RunningJobs runningJobs,
            TimeProvider timeProvider,
            ILogger<ProjectEndpoints> logger)
        {
            ArgumentNullException.ThrowIfNull(jobRunner);
            ArgumentNullException.ThrowIfNull(limits);
            ArgumentNullException.ThrowIfNull(runningJobs);
            ArgumentNullException.ThrowIfNull(timeProvider);
            ArgumentNullException.ThrowIfNull(logger);
            m_JobRunner = jobRunner;
            m_Limits = limits;
            m_RunningJobs = runningJobs;
            m_TimeProvider = timeProvider;
            m_Logger = logger;
        }

        #endregion

        #region Properties

        // How requests are read and responses written (see JobJsonHelper).
        public static JsonSerializerOptions JsonOptions => JobJsonHelper.ServerOptions;

        // The media types that the description of the API is offered as.
        public static IReadOnlyList<string> DescriptionMediaTypes => s_DescriptionMediaTypes;

        // The media types that the schema of the project file is offered as.
        public static IReadOnlyList<string> ProjectSchemaMediaTypes => s_ProjectSchemaMediaTypes;

        #endregion

        #region Public Members

        public async Task CompileAsync(HttpContext context)
        {
            ArgumentNullException.ThrowIfNull(context);

            var stopwatch = Stopwatch.StartNew();
            Answer answer = await CompileAnswerAsync(context);
            Log(context, answer, stopwatch);
            await answer.Result.ExecuteAsync(context);
        }

        public async Task ListScenariosAsync(HttpContext context)
        {
            ArgumentNullException.ThrowIfNull(context);

            var stopwatch = Stopwatch.StartNew();
            Answer answer = await ListScenariosAnswerAsync(context);
            Log(context, answer, stopwatch);
            await answer.Result.ExecuteAsync(context);
        }

        // How far a job that runs now has got: GET /v1/jobs/{requestId}, where the id is the id of the request that began the
        // job - the trace id the caller gave it, in a traceparent. The server answers a request with the job's result when the
        // job ends, and a caller who waits for it asks here, as often as Retry-After says, what the job has done so far. The
        // status is there only while the job runs; the server keeps nothing of a job after it.
        public async Task GetJobAsync(HttpContext context)
        {
            ArgumentNullException.ThrowIfNull(context);

            Answer answer = GetJobAnswer(context);

            // A caller asks again and again for as long as its job runs: a line in the log for each would bury the rest. The line says
            // the route and not the path, as the last part of the path is whatever the caller sent, and nothing in it may end a line
            // of the log.
            m_Logger.LogDebug("{Method} {Route}: {StatusCode}", HttpMethods.Get, c_JobRoute, answer.Status);
            await answer.Result.ExecuteAsync(context);
        }

        // What the server is. It cannot change while it runs, so it has an ETag of its own, which a client that asks
        // again says it has - and is answered 304.
        public async Task GetInfoAsync(HttpContext context)
        {
            ArgumentNullException.ThrowIfNull(context);

            if (AcceptHelper.Choose(context.Request, [c_JsonMediaType]) is null)
            {
                Answer refusal = NotAcceptable(context, [c_JsonMediaType]);
                Log(context, refusal, Stopwatch.StartNew());
                await refusal.Result.ExecuteAsync(context);
                return;
            }

            var info = new InfoResponse(
                AppVersion.Text,
                CultureInfo.CurrentCulture.Name,
                TimeZoneHelper.GetIanaId(TimeZoneInfo.Local),
                LimitsResponse.From(m_Limits));

            // The form that the request gets is compressed here, and not by the middleware, which kept the ETag of the form with no
            // encoding (from the review of the branch).
            byte[] body = JsonSerializer.SerializeToUtf8Bytes(info, JsonOptions);
            await WriteFixedAsync(context, new FixedBody(body), c_InfoCacheControl, c_InfoContentType);
        }

        // The description of the API: docs/openapi.yaml, as it was when the server was built. It holds nothing that is not in the
        // repository, so that anyone may have it, and the API key is not asked for; and it cannot change while the server runs,
        // so it has an ETag of its own, and may be kept for an hour by whoever asked.
        public async Task GetDescriptionAsync(HttpContext context)
        {
            ArgumentNullException.ThrowIfNull(context);

            // What it is answered with depends on what the request accepts.
            context.Response.Headers.Vary = c_AcceptHeader;

            if (AcceptHelper.Choose(context.Request, s_DescriptionMediaTypes) is not string mediaType)
            {
                Answer refusal = NotAcceptable(context, s_DescriptionMediaTypes);
                Log(context, refusal, Stopwatch.StartNew());
                await refusal.Result.ExecuteAsync(context);
                return;
            }

            await WriteFixedAsync(context, s_Description.Value, c_DescriptionCacheControl, mediaType);
        }

        // The JSON Schema of the project file: docs/zpp.schema.json, as it was when the server was built. A program that writes a
        // plan checks it against the schema before it sends it. Like the description, it holds nothing that is not in the
        // repository, and so the API key is not asked for, and it cannot change while the server runs.
        public async Task GetProjectSchemaAsync(HttpContext context)
        {
            ArgumentNullException.ThrowIfNull(context);

            // What it is answered with depends on what the request accepts.
            context.Response.Headers.Vary = c_AcceptHeader;

            if (AcceptHelper.Choose(context.Request, s_ProjectSchemaMediaTypes) is not string mediaType)
            {
                Answer refusal = NotAcceptable(context, s_ProjectSchemaMediaTypes);
                Log(context, refusal, Stopwatch.StartNew());
                await refusal.Result.ExecuteAsync(context);
                return;
            }

            await WriteFixedAsync(context, s_ProjectSchema.Value, c_DescriptionCacheControl, mediaType);
        }

        // What an endpoint takes, as OPTIONS says it: no content, the methods it answers, and - for a POST - the media type
        // of what it takes.
        public static Task GetOptionsAsync(
            HttpContext context,
            string allow,
            string? acceptPost = null)
        {
            ArgumentNullException.ThrowIfNull(context);
            ArgumentNullException.ThrowIfNull(allow);

            context.Response.StatusCode = StatusCodes.Status204NoContent;
            context.Response.Headers.Allow = allow;

            if (acceptPost is not null)
            {
                context.Response.Headers[c_AcceptPostHeader] = acceptPost;
            }

            return Task.CompletedTask;
        }

        #endregion

        #region Private Members

        // What a request is answered with, and what the log says of it.
        private sealed record Answer(
            IResult Result,
            int Status,
            string? Problem = null,
            ExitCode? ExitCode = null);

        // The strong ETag of a body: a hash of it, which two bodies share only if they are the same.
        private static EntityTagHeaderValue GetStrongTag(byte[] body)
        {
            return new EntityTagHeaderValue($@"""{Convert.ToHexStringLower(SHA256.HashData(body))[..32]}""");
        }

        // A body that cannot change while the server runs, in the encoding that the request accepts, with the strong ETag of that
        // form: answered 304, and without the body, to a client that has it. The middleware of compression compressed the
        // description again for each request (from the review of src, test and pkg). The middleware does not compress an answer
        // that has a Content-Encoding. As with the middleware, the answer to a request with Accept-Encoding says that it varies
        // with it.
        // RFC 9110 (8.8.1) asks for a different strong validator for each content coding, and each form has the ETag of its own
        // bytes (from the review of the branch). If-None-Match is compared with the ETag of the form that the request gets, as
        // RFC 9110 (13.1.2) says: a cache that keeps more than one form sends the ETag of each, and the 304 gives the ETag of the
        // form that is current for the request. A 304 has no content, and so it has no Content-Encoding.
        private static async Task WriteFixedAsync(
            HttpContext context,
            FixedBody body,
            string cacheControl,
            string contentType)
        {
            if (!StringValues.IsNullOrEmpty(context.Request.Headers.AcceptEncoding))
            {
                context.Response.Headers.Append(HeaderNames.Vary, c_AcceptEncodingHeader);
            }

            string? encoding = ChooseEncoding(context.Request);
            FixedBody.Form form = body.In(encoding);
            IHeaderDictionary headers = context.Response.Headers;
            headers.ETag = form.Tag.ToString();
            headers.CacheControl = cacheControl;

            if (context.Request.GetTypedHeaders().IfNoneMatch.Any(x => x.Equals(EntityTagHeaderValue.Any) || x.Compare(form.Tag, useStrongComparison: false)))
            {
                context.Response.StatusCode = StatusCodes.Status304NotModified;
                return;
            }

            if (encoding is not null)
            {
                headers.ContentEncoding = encoding;
            }

            context.Response.ContentType = contentType;
            context.Response.ContentLength = form.Content.Length;
            await context.Response.Body.WriteAsync(form.Content, context.RequestAborted);
        }

        // Brotli or gzip, whichever the request accepts with the higher quality, and brotli at the same quality, as the
        // middleware of compression chooses; or null, for a request that accepts neither.
        internal static string? ChooseEncoding(HttpRequest request)
        {
            ArgumentNullException.ThrowIfNull(request);

            IList<StringWithQualityHeaderValue> accepted = request.GetTypedHeaders().AcceptEncoding;
            double brotli = QualityOf(accepted, c_BrotliEncoding);
            double gzip = QualityOf(accepted, c_GzipEncoding);

            if (brotli > 0
                && brotli >= gzip)
            {
                return c_BrotliEncoding;
            }

            return gzip > 0 ? c_GzipEncoding : null;
        }

        // The quality that a request gives an encoding: by its name, or else by *, or 0 when it gives neither.
        private static double QualityOf(
            IList<StringWithQualityHeaderValue> accepted,
            string encoding)
        {
            StringWithQualityHeaderValue? value = accepted.FirstOrDefault(x => StringSegment.Equals(x.Value, encoding, StringComparison.OrdinalIgnoreCase))
                ?? accepted.FirstOrDefault(x => StringSegment.Equals(x.Value, c_AnyEncoding, StringComparison.Ordinal));

            return value is null ? 0 : value.Quality ?? 1;
        }

        private static byte[] Compress(byte[] body, bool brotli)
        {
            using var memory = new MemoryStream();

            using (Stream compressor = brotli
                ? new BrotliStream(memory, CompressionLevel.Optimal, leaveOpen: true)
                : new GZipStream(memory, CompressionLevel.Optimal, leaveOpen: true))
            {
                compressor.Write(body);
            }

            return memory.ToArray();
        }

        private static byte[] ReadResource(string name)
        {
            Type type = typeof(ProjectEndpoints);
            using Stream stream = type.Assembly.GetManifestResourceStream(name)
                ?? throw new InvalidOperationException($@"{name} is not embedded in {type.Assembly.GetName().Name}");
            using var memory = new MemoryStream();
            stream.CopyTo(memory);

            return memory.ToArray();
        }

        // A body that cannot change while the server runs, with its forms in brotli and in gzip. Each form has the strong ETag of
        // its own bytes, and each compressed form is made when it is first asked for.
        private sealed class FixedBody(byte[] identity)
        {
            private readonly Lazy<Form> m_Brotli = new(() => Form.Of(Compress(identity, brotli: true)));
            private readonly Lazy<Form> m_Gzip = new(() => Form.Of(Compress(identity, brotli: false)));
            private readonly Form m_Identity = Form.Of(identity);

            // The form for an encoding that ChooseEncoding gives: brotli, gzip, or null for the form with no encoding.
            public Form In(string? encoding) =>
                encoding switch
                {
                    c_BrotliEncoding => m_Brotli.Value,
                    c_GzipEncoding => m_Gzip.Value,
                    _ => m_Identity,
                };

            public sealed record Form(
                byte[] Content,
                EntityTagHeaderValue Tag)
            {
                public static Form Of(byte[] content) => new(content, GetStrongTag(content));
            }
        }

        private Answer GetJobAnswer(HttpContext context)
        {
            // What it is answered with depends on what the request accepts.
            context.Response.Headers.Vary = c_AcceptHeader;

            if (AcceptHelper.Choose(context.Request, [c_JsonMediaType]) is null)
            {
                return NotAcceptable(context, [c_JsonMediaType]);
            }

            string id = Convert.ToString(context.Request.RouteValues[c_RequestIdRoute], CultureInfo.InvariantCulture) ?? string.Empty;

            if (id.Length != c_RequestIdLength
                || !id.All(Uri.IsHexDigit))
            {
                var problems = new ProblemCollector();
                problems.AddMalformed(new ProblemError
                {
                    Parameter = c_RequestIdRoute,
                    Code = ProblemCodes.InvalidFormat,
                    Detail = Resource.ProjectPlan.Messages.Message_ServeErrorJobIdNotValid,
                });
                return Invalid(context, problems);
            }

            JobStatusResponse? status = m_RunningJobs.Find(id.ToLowerInvariant());

            if (status is null)
            {
                return Refuse(context, StatusCodes.Status404NotFound, Resource.ProjectPlan.Messages.Message_ServeJobNotRunning);
            }

            // How often it is worth asking again.
            context.Response.Headers.RetryAfter = JobServer.PollAfterSeconds.ToString(CultureInfo.InvariantCulture);
            return new Answer(Results.Json(status, JsonOptions), StatusCodes.Status200OK);
        }

        private async Task<Answer> CompileAnswerAsync(HttpContext context)
        {
            var problems = new ProblemCollector();
            bool includeConsole = ReadInclude(context.Request, problems);

            // What it is answered with depends on what the request accepts.
            context.Response.Headers.Vary = c_AcceptHeader;

            string? mediaType = AcceptHelper.Choose(context.Request, [c_JsonMediaType, c_ZipMediaType]);
            if (mediaType is null)
            {
                return NotAcceptable(context, [c_JsonMediaType, c_ZipMediaType]);
            }

            // The time limit of the job starts here, before the server reads the body of the request. A request has its
            // place of a job from this moment, and a client that sends its body slowly holds the place. The limit thus
            // bounds the upload and the job together.
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(m_Limits.JobTimeoutSeconds));
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, timeout.Token);

            (IFormCollection? form, Answer? refusal) = await ReadFormAsync(context, Resource.ProjectPlan.Messages.Message_ServeRequestNotMultipartCompile, timeout);
            if (form is null)
            {
                return refusal!;
            }

            ReadParts(form, [c_ProjectPart, c_ImportPart, c_OptionsPart], [c_ProjectPart, c_ImportPart], problems);

            IFormFile? project = form.Files.GetFile(c_ProjectPart);
            IFormFile? import = form.Files.GetFile(c_ImportPart);

            if (project is null
                && import is null
                && !form.ContainsKey(c_ProjectPart)
                && !form.ContainsKey(c_ImportPart))
            {
                problems.AddInvalid(PartError(c_ProjectPart, ProblemCodes.Required, Resource.ProjectPlan.Messages.Message_ServeErrorProjectRequired));
            }

            if (project is not null
                && import is not null)
            {
                problems.AddInvalid(PartError(c_ImportPart, ProblemCodes.NotAllowed, Resource.ProjectPlan.Messages.Message_ServeErrorProjectOrImport));
            }

            // The one file sent as the plan, if one was.
            IFormFile? plan = (project is null) == (import is null) ? null : project ?? import;
            string part = import is not null ? c_ImportPart : c_ProjectPart;
            string projectTitle = string.Empty;
            ProjectScenarioImportFormat? importFormat = null;

            if (plan is not null)
            {
                // Only the name: a path that came with it says nothing about where the server is.
                string filename = UploadFileName(plan.FileName);
                projectTitle = FileFormatHelper.GetProjectTitle(filename);

                if (projectTitle.Length == 0)
                {
                    problems.AddInvalid(PartError(part, ProblemCodes.Required, Resource.ProjectPlan.Messages.Message_ServeErrorFileNeedsName));
                }

                if (import is not null)
                {
                    // Workbooks only: zpp serve does not import MS Project's files, which need the Java runtime that MPXJ
                    // brings with it.
                    if (!string.Equals(Path.GetExtension(filename).TrimStart('.'), Resource.ProjectPlan.Filters.Filter_ProjectXlsxFileExtension, StringComparison.OrdinalIgnoreCase))
                    {
                        return Refuse(
                            context,
                            StatusCodes.Status415UnsupportedMediaType,
                            string.Format(CultureInfo.CurrentCulture, Resource.ProjectPlan.Messages.Message_ServeCannotImport, filename),
                            [PartError(c_ImportPart, ProblemCodes.UnsupportedFormat, Resource.ProjectPlan.Messages.Message_ServeErrorMustBeAWorkbook)]);
                    }

                    importFormat = ProjectScenarioImportFormat.Xlsx;
                }
            }

            (string? optionsJson, Answer? tooLarge) = await ReadOptionsJsonAsync(context, form);
            if (tooLarge is not null)
            {
                return tooLarge;
            }

            CompileOptions? options = CompileOptionsHelper.Read(optionsJson, import is not null, m_Limits, problems);

            if (problems.HasErrors
                || plan is null
                || options is null)
            {
                return Invalid(context, problems);
            }

            await using Stream stream = plan.OpenReadStream();

            // The job is in the list of the jobs that run, under the id of the request, for as long as it takes: a caller who
            // waits can ask how far it has got. It reports there.
            using RunningJobs.Registration running = m_RunningJobs.Begin(RequestIdHelper.Get(context));
            JobRequest request = CompileOptionsHelper.ToJobRequest(options, stream, importFormat, m_Limits) with { Progress = running };

            // The time the job's files are stamped with in a zip: the time it runs at.
            DateTimeOffset runsAt = request.Now ?? m_TimeProvider.GetLocalNow();

            var console = new BufferedConsole();
            var sink = new MemoryJobSink(console);
            JobResult result;
            ExitCode exitCode;

            try
            {
                result = await m_JobRunner.RunAsync(request, sink, cancellation.Token);
                exitCode = await JobConsoleHelper.WriteResultAsync(console, result, options.MetricsFormat);
            }
            catch (OperationCanceledException) when (HasTimedOut(context, timeout))
            {
                return TimedOut(context);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellation.IsCancellationRequested)
            {
                // Whatever zpp would have printed and exited with. A job the caller gave up on, nobody hears about.
                return await FailedAsync(context, ex, console, includeConsole, part);
            }

            ConsoleResponse? consoleResponse = includeConsole ? ToConsoleResponse(console, exitCode) : null;
            List<OutputResponse> outputs = [.. sink.Outputs.Select(x => ToOutputResponse(x.Output, x.Content, options, projectTitle))];

            switch (result.Status)
            {
                case JobStatus.CompilationErrors:
                    return CompilationFailed(context, result, part, exitCode, consoleResponse);
                case JobStatus.CompletedWithErrors:
                    return OutputFailed(context, result, options, sink, outputs, exitCode, consoleResponse);
            }

            var response = new CompileResponse(
                MetricsResponse.From(result.Metrics ?? throw new InvalidOperationException()),
                result.Simulation is null ? null : SimulationResponse.From(result.Simulation),
                TrackedScenarioResponse.From(result.TrackedScenarios),
                ScenarioChartResponse.From(result.ScenarioChart),
                outputs,
                Warnings(result),
                consoleResponse);

            return new Answer(
                mediaType == c_ZipMediaType ? Zip(response, projectTitle, runsAt) : Results.Json(response, JsonOptions),
                StatusCodes.Status200OK,
                ExitCode: exitCode);
        }

        private async Task<Answer> ListScenariosAnswerAsync(HttpContext context)
        {
            var problems = new ProblemCollector();
            bool includeConsole = ReadInclude(context.Request, problems);

            if (AcceptHelper.Choose(context.Request, [c_JsonMediaType]) is null)
            {
                return NotAcceptable(context, [c_JsonMediaType]);
            }

            // The time limit of the job starts here, before the server reads the body of the request. A request has its
            // place of a job from this moment, and a client that sends its body slowly holds the place. The limit thus
            // bounds the upload and the job together.
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(m_Limits.JobTimeoutSeconds));
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, timeout.Token);

            (IFormCollection? form, Answer? refusal) = await ReadFormAsync(context, Resource.ProjectPlan.Messages.Message_ServeRequestNotMultipartScenarios, timeout);
            if (form is null)
            {
                return refusal!;
            }

            // A project's, as --list-scenarios is only valid with --input.
            ReadParts(form, [c_ProjectPart], [c_ProjectPart], problems);

            IFormFile? project = form.Files.GetFile(c_ProjectPart);

            if (project is null
                && !form.ContainsKey(c_ProjectPart))
            {
                problems.AddInvalid(PartError(c_ProjectPart, ProblemCodes.Required, Resource.ProjectPlan.Messages.Message_ServeErrorProjectRequiredForScenarios));
            }

            if (problems.HasErrors
                || project is null)
            {
                return Invalid(context, problems);
            }

            await using Stream stream = project.OpenReadStream();

            var console = new BufferedConsole();
            IReadOnlyList<ScenarioSummary> scenarios;

            try
            {
                scenarios = await m_JobRunner.ListScenariosAsync(stream, cancellation.Token);
                await JobConsoleHelper.WriteScenariosAsync(console, scenarios);
            }
            catch (OperationCanceledException) when (HasTimedOut(context, timeout))
            {
                return TimedOut(context);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellation.IsCancellationRequested)
            {
                return await FailedAsync(context, ex, console, includeConsole, c_ProjectPart);
            }

            return new Answer(
                Results.Json(new ScenariosResponse(scenarios, includeConsole ? ToConsoleResponse(console, ExitCode.Success) : null), JsonOptions),
                StatusCodes.Status200OK,
                ExitCode: ExitCode.Success);
        }

        // Whether the request asks for the console, which it does with include=console. Anything else it asks to include, and
        // any other parameter, is a problem with the request: a misspelt one must not be ignored.
        private static bool ReadInclude(
            HttpRequest request,
            ProblemCollector problems)
        {
            bool includeConsole = false;

            foreach (string key in request.Query.Keys)
            {
                if (!string.Equals(key, c_IncludeParameter, StringComparison.Ordinal))
                {
                    problems.AddMalformed(new ProblemError
                    {
                        Parameter = key,
                        Code = ProblemCodes.UnknownProperty,
                        Detail = Resource.ProjectPlan.Messages.Message_ServeErrorParameterNotKnown,
                    });
                    continue;
                }

                foreach (string? value in request.Query[key])
                {
                    foreach (string inclusion in (value ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        if (string.Equals(inclusion, c_ConsoleInclusion, StringComparison.Ordinal))
                        {
                            includeConsole = true;
                        }
                        else
                        {
                            problems.AddMalformed(new ProblemError
                            {
                                Parameter = c_IncludeParameter,
                                Code = ProblemCodes.NotAllowed,
                                Detail = string.Format(CultureInfo.CurrentCulture, Resource.ProjectPlan.Messages.Message_ServeErrorIncludeNotKnown, inclusion),
                            });
                        }
                    }
                }
            }

            return includeConsole;
        }

        // The request's parts, or why they cannot be read. The time limit of the job bounds the read: the server waits for
        // the body of a request no longer than it lets a job run.
        private async Task<(IFormCollection? Form, Answer? Refusal)> ReadFormAsync(
            HttpContext context,
            string notMultipart,
            CancellationTokenSource timeout)
        {
            // Only multipart/form-data, before the read of the body. The framework also reads a body of
            // application/x-www-form-urlencoded as a form, but with a reader that does not stop at the time limit.
            if (!IsMultipartForm(context.Request))
            {
                return (null, Refuse(context, StatusCodes.Status415UnsupportedMediaType, notMultipart));
            }

            // The reader of the body, as the server gives it, before the read of the parts puts a stream of its own in the
            // place of the body. At the time limit, the read of the body stops and the read of the parts ends with an
            // exception. The connection stays open, and the client gets the answer. A cancellation of ReadFormAsync is not
            // used for this: it closes the connection, and the client gets no answer.
            PipeReader body = context.Request.BodyReader;

            // The parts are read through a stream that ends each read of the reader, also the read that the time limit stops
            // (see BodyReaderStream). After the answer, the web server can then read the rest of the body and drop it before
            // it closes the connection, and the client can read the answer.
            context.Request.Body = new BodyReaderStream(body);

            try
            {
                using (timeout.Token.Register(static x => ((PipeReader)x!).CancelPendingRead(), body))
                {
                    return (await context.Request.ReadFormAsync(context.RequestAborted), null);
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException && HasTimedOut(context, timeout))
            {
                // The job reads no more of the body. After the answer, the web server reads the rest of the body and drops it,
                // for 5 s at most, and then it closes the connection. The answer says so (RFC 9112, section 9.6). Without it, a
                // client sent its next request on the connection that the server closed, and got no answer. For a body that is
                // too large, the web server says it itself.
                context.Response.Headers.Connection = @"close";
                return (null, TimedOut(context, Resource.ProjectPlan.Messages.Message_ServeUploadTimedOut));
            }
            catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
            {
                return (null, Refuse(context, StatusCodes.Status413PayloadTooLarge, string.Format(CultureInfo.CurrentCulture, Resource.ProjectPlan.Messages.Message_ServeRequestTooLarge, m_Limits.MaxUploadMegabytes)));
            }
            catch (Exception ex) when (ex is BadHttpRequestException or InvalidDataException or IOException)
            {
                // What the framework says of a body it cannot read is its own: the detail says it in ours. A body that ends
                // before its closing boundary is an IOException of the reader of the parts.
                return (null, Problem(
                    context,
                    ProblemHelper.Create(
                        context,
                        ProblemKind.MalformedRequest,
                        Resource.ProjectPlan.Messages.Message_ServeRequestNotReadable,
                        [new ProblemError { Pointer = c_RequestPointer, Code = ProblemCodes.InvalidFormat, Detail = Resource.ProjectPlan.Messages.Message_ServeErrorMustBeMultipart }])));
            }
        }

        // Whether the body of the request is multipart/form-data. The case of the letters of a media type is not important.
        private static bool IsMultipartForm(HttpRequest request) =>
            MediaTypeHeaderValue.TryParse(request.ContentType, out MediaTypeHeaderValue? type)
            && type.MediaType.Equals(MultipartMediaType, StringComparison.OrdinalIgnoreCase);

        // The parts that are not ones the endpoint takes, the parts that are files and were sent as fields, and the parts that
        // were sent more than once. The endpoint reads only the first of a part, and so a second one is probably a mistake of
        // the client.
        private static void ReadParts(
            IFormCollection form,
            IReadOnlyList<string> known,
            IReadOnlyList<string> files,
            ProblemCollector problems)
        {
            IEnumerable<string> twice = form.Files
                .GroupBy(x => x.Name, StringComparer.Ordinal)
                .Where(x => x.Count() > 1)
                .Select(x => x.Key)
                .Concat(form.Where(x => x.Value.Count > 1).Select(x => x.Key));

            foreach (string name in twice.Where(known.Contains).Distinct(StringComparer.Ordinal))
            {
                problems.AddInvalid(PartError(name, ProblemCodes.NotAllowed, Resource.ProjectPlan.Messages.Message_ServeErrorPartSentMoreThanOnce));
            }

            foreach (string name in form.Keys.Concat(form.Files.Select(x => x.Name)).Distinct(StringComparer.Ordinal))
            {
                if (!known.Contains(name))
                {
                    problems.AddInvalid(PartError(name, ProblemCodes.UnknownProperty, string.Format(CultureInfo.CurrentCulture, Resource.ProjectPlan.Messages.Message_ServeErrorPartNotKnown, name)));
                }
                else if (files.Contains(name)
                    && form.ContainsKey(name))
                {
                    problems.AddInvalid(PartError(name, ProblemCodes.WrongType, Resource.ProjectPlan.Messages.Message_ServeErrorMustBeAFile));
                }
            }
        }

        // The JSON of the options - zpp's defaults when there is none - or a refusal, when the part is larger than options
        // are.
        private async Task<(string? Json, Answer? Refusal)> ReadOptionsJsonAsync(
            HttpContext context,
            IFormCollection form)
        {
            string? json;

            if (form.Files.GetFile(c_OptionsPart) is IFormFile file)
            {
                if (file.Length > CompileOptionsHelper.MaxOptionsBytes)
                {
                    return (null, OptionsTooLarge(context));
                }

                using var reader = new StreamReader(file.OpenReadStream());
                json = await reader.ReadToEndAsync(context.RequestAborted);
            }
            else
            {
                json = form.TryGetValue(c_OptionsPart, out StringValues value) ? value.ToString() : null;

                if (json is not null
                    && Encoding.UTF8.GetByteCount(json) > CompileOptionsHelper.MaxOptionsBytes)
                {
                    return (null, OptionsTooLarge(context));
                }
            }

            return (json, null);
        }

        private static ProblemError PartError(
            string part,
            string code,
            string detail)
        {
            return new ProblemError { Pointer = CompileOptionsHelper.GetPointer(c_RequestPointer, part), Code = code, Detail = detail };
        }

        private static Answer OptionsTooLarge(HttpContext context)
        {
            return Refuse(
                context,
                StatusCodes.Status413PayloadTooLarge,
                string.Format(CultureInfo.CurrentCulture, Resource.ProjectPlan.Messages.Message_ServeOptionsTooLarge, CompileOptionsHelper.MaxOptionsBytes / 1024),
                [PartError(c_OptionsPart, ProblemCodes.TooLarge, string.Format(CultureInfo.CurrentCulture, Resource.ProjectPlan.Messages.Message_ServeErrorOptionsTooLarge, CompileOptionsHelper.MaxOptionsBytes / 1024))]);
        }

        // Whether the job stopped because it ran out of time, rather than because the caller went away.
        private static bool HasTimedOut(
            HttpContext context,
            CancellationTokenSource timeout)
        {
            return timeout.IsCancellationRequested
                && !context.RequestAborted.IsCancellationRequested;
        }

        #endregion

        #region Answers

        // A request that cannot be answered as it asks to be: the problem lists every error found in it, and is the more
        // general of the statuses of those there are - 400 when any is about the request as it was sent.
        private static Answer Invalid(
            HttpContext context,
            ProblemCollector problems)
        {
            int count = problems.Errors.Count;
            string detail = count == 1
                ? Resource.ProjectPlan.Messages.Message_ServeRequestHasAProblem
                : string.Format(CultureInfo.CurrentCulture, Resource.ProjectPlan.Messages.Message_ServeRequestHasProblems, count);

            return Problem(
                context,
                ProblemHelper.Create(
                    context,
                    problems.IsMalformed ? ProblemKind.MalformedRequest : ProblemKind.ValidationFailed,
                    detail,
                    problems.Errors));
        }

        private static Answer Refuse(
            HttpContext context,
            int status,
            string detail,
            IReadOnlyList<ProblemError>? errors = null)
        {
            return Problem(context, ProblemHelper.CreateForStatus(context, status, detail, errors));
        }

        private static Answer NotAcceptable(
            HttpContext context,
            IReadOnlyList<string> offered)
        {
            return Problem(
                context,
                ProblemHelper.CreateForStatus(
                    context,
                    StatusCodes.Status406NotAcceptable,
                    string.Format(CultureInfo.CurrentCulture, Resource.ProjectPlan.Messages.Message_ServeNotAcceptable, string.Join(@", ", offered))));
        }

        private static Answer Problem(
            HttpContext context,
            ProblemResponse problem,
            ExitCode? exitCode = null)
        {
            // What the server tells the caller to do about it: wait, for a problem that is a matter of waiting.
            if (problem.Status == StatusCodes.Status503ServiceUnavailable)
            {
                context.Response.Headers.RetryAfter = JobServer.RetryAfterSeconds.ToString(CultureInfo.InvariantCulture);
            }

            return new Answer(
                ProblemHelper.ToResult(problem),
                problem.Status,
                ProblemHelper.TryGetKind(problem.Type, out ProblemKind kind) ? ProblemHelper.GetSlug(kind) : null,
                exitCode);
        }

        // The answer to a request that the time limit of a job stopped: in the job, or before the whole request arrived.
        private Answer TimedOut(
            HttpContext context,
            string? detail = null)
        {
            m_Logger.LogWarning("{Path}: stopped after running for {JobTimeoutSeconds} s", context.Request.Path, m_Limits.JobTimeoutSeconds);

            return Problem(
                context,
                ProblemHelper.Create(
                    context,
                    ProblemKind.JobTimeout,
                    string.Format(CultureInfo.CurrentCulture, detail ?? Resource.ProjectPlan.Messages.Message_ServeJobTimedOut, m_Limits.JobTimeoutSeconds)));
        }

        // A job that stopped on an exception, as the problem it is: a file that cannot be read, a scenario that cannot be
        // selected, a compilation that ran out of time - each as zpp says it on stderr - or something nothing expected, which
        // is logged here, with the request's trace id, and said only generally to the caller, whom the exception's own words
        // are not for.
        private async Task<Answer> FailedAsync(
            HttpContext context,
            Exception exception,
            BufferedConsole console,
            bool includeConsole,
            string part)
        {
            ProblemKind kind;
            string detail;
            List<ProblemError> errors = [];
            ExitCode exitCode;

            switch (exception)
            {
                // A workbook that has problems in its cells: each problem is an error. A file that is not a workbook at all is the one
                // problem that is not in a cell, and the answer to it is the one that a file that is not a project has.
                case ProjectNotReadableException { ImportProblems: ScenarioImportException { Issues: not [{ Code: ImportIssueCodes.UnreadableWorkbook }] } import }:
                    exitCode = await JobConsoleHelper.WriteFailureAsync(console, exception, c_MaximumImportProblems);
                    kind = ProblemKind.ProjectNotReadable;
                    detail = import.TotalCount > c_MaximumImportProblems
                        ? $@"{ImportIssueText.BuildHeader(import.TotalCount)} {ImportIssueText.BuildListed(c_MaximumImportProblems)}"
                        : ImportIssueText.BuildHeader(import.TotalCount);

                    // Each problem is an error with the code of its kind and the place in the sheets in its words.
                    errors.AddRange(import.Issues.Take(c_MaximumImportProblems).Select(x => PartError(part, x.Code, ImportIssueText.Describe(x))));
                    break;
                // A project that the check before the load refuses: each problem is an error, at its place in the project.
                case ProjectNotReadableException { PlanProblems: { Count: > 0 } planProblems }:
                    exitCode = await JobConsoleHelper.WriteFailureAsync(console, exception, c_MaximumImportProblems);
                    kind = ProblemKind.ProjectNotReadable;
                    detail = planProblems.Count > c_MaximumImportProblems
                        ? $@"{exception.Message} {ImportIssueText.BuildListed(c_MaximumImportProblems)}"
                        : exception.Message;
                    errors.AddRange(planProblems.Take(c_MaximumImportProblems).Select(x => new ProblemError
                    {
                        Pointer = $@"{CompileOptionsHelper.GetPointer(c_RequestPointer, part)}{x.Pointer}",
                        Code = x.Code,
                        Detail = x.Detail,
                    }));
                    break;
                case ProjectNotReadableException:
                    LogIfNotFromAReader(m_Logger, context, exception);
                    exitCode = await JobConsoleHelper.WriteFailureAsync(console, exception);
                    kind = ProblemKind.ProjectNotReadable;
                    detail = part == c_ImportPart
                        ? Resource.ProjectPlan.Messages.Message_ServeWorkbookNotReadable
                        : Resource.ProjectPlan.Messages.Message_ServeProjectNotReadable;
                    errors.Add(PartError(part, ProblemCodes.Unreadable, detail));
                    break;
                case ScenarioSelectionException selection:
                    exitCode = await JobConsoleHelper.WriteFailureAsync(console, exception);
                    kind = ProblemKind.ScenarioNotSelectable;
                    (string code, detail) = DescribeSelection(selection);
                    errors.Add(new ProblemError
                    {
                        Pointer = CompileOptionsHelper.GetPointer(CompileOptionsHelper.OptionsPointer, @"scenario"),
                        Code = code,
                        Detail = detail,
                    });
                    break;
                case SimulationException simulation:
                    exitCode = await JobConsoleHelper.WriteFailureAsync(console, exception);

                    // A project with more iterations than the server runs is a request that the server refuses, as one with a limit
                    // that is too high is; the others are a job that ran as far as it could, and failed, as zpp does here.
                    kind = simulation.Failure == SimulationFailure.IterationsAboveLimit
                        ? ProblemKind.ValidationFailed
                        : ProblemKind.SimulationNotPossible;
                    (string pointer, string simulationCode) = DescribeSimulation(simulation);
                    detail = simulation.Message;
                    errors.Add(new ProblemError { Pointer = pointer, Code = simulationCode, Detail = simulation.Message });
                    break;
                case GraphCompilationTimeoutException:
                    exitCode = await JobConsoleHelper.WriteFailureAsync(console, exception);
                    kind = ProblemKind.CompilationTimedOut;
                    detail = Resource.ProjectPlan.Messages.Message_ServeCompilationTimedOut;
                    break;
                default:
                    m_Logger.LogError(exception, "{Path}: failed unexpectedly", context.Request.Path);
                    await console.WriteErrorLineAsync(string.Format(CultureInfo.CurrentCulture, Resource.ProjectPlan.Messages.Message_ServeUnexpectedErrorConsole, RequestIdHelper.Get(context)));
                    exitCode = ExitCode.Failure;
                    kind = ProblemKind.UnexpectedError;
                    detail = Resource.ProjectPlan.Messages.Message_ServeUnexpectedError;
                    break;
            }

            return Problem(
                context,
                ProblemHelper.Create(
                    context,
                    kind,
                    detail,
                    errors.Count > 0 ? errors : null,
                    includeConsole ? ToConsoleResponse(console, exitCode) : null),
                exitCode);
        }

        // The engine takes each exception of a read for a file that it cannot read (JobRunner.IsUnreadable), also one that is
        // a defect and not a bad file, for example a NullReferenceException in a mapper. The answer is then 422, and nothing
        // was logged. An exception that is not of a reader now goes to the log as a warning, with the path of the request.
        internal static void LogIfNotFromAReader(
            ILogger logger,
            HttpContext context,
            Exception exception)
        {
            if (exception.InnerException is Exception inner
                && !IsFromAReader(inner))
            {
                // The path holds no line break here. The two routes that come here are fixed, and PathString gives CR and LF
                // as %0D and %0A. Also, the text log escapes control characters (LogEscapeSink). But the code scanning of
                // GitHub (CodeQL, cs/log-forging) needs the removal of CR and LF from a value of a request before a log line.
                string sanitizedPath = context.Request.Path.ToString()
                    .Replace("\r", string.Empty, StringComparison.Ordinal)
                    .Replace("\n", string.Empty, StringComparison.Ordinal);
                logger.LogWarning(inner, "{Path}: the project was not readable, because of an exception that is not of a reader", sanitizedPath);
            }
        }

        // The exceptions with which a reader says that a file is not what it reads: JSON, a ZIP package, XML, a workbook, or text.
        private static bool IsFromAReader(Exception exception) =>
            exception is Newtonsoft.Json.JsonException
                or JsonException
                or InvalidDataException
                or System.Xml.XmlException
                or ScenarioImportException
                or DecoderFallbackException
                or EndOfStreamException;

        // Where in the request a simulation that cannot be done comes from, and its code. The settings of a run are the project's, and
        // thus what the caller can change is whether to run it (runSimulation): the project that has too many iterations is run
        // by a server that allows more, or is not run. The outputs of a simulation come from a result, and a project without one
        // needs a run.
        private static (string Pointer, string Code) DescribeSimulation(SimulationException exception)
        {
            return exception.Failure switch
            {
                SimulationFailure.NoResult => (CompileOptionsHelper.GetPointer(CompileOptionsHelper.GetPointer(CompileOptionsHelper.OptionsPointer, @"outputs"), @"simulation"), ProblemCodes.NoResult),
                _ => (CompileOptionsHelper.GetPointer(CompileOptionsHelper.OptionsPointer, @"runSimulation"), ProblemCodes.OutOfRange),
            };
        }

        // What a scenario that cannot be selected is, as a code, and what is wrong with it, in the API's words and not zpp's,
        // which point at an option of its own.
        private static (string Code, string Detail) DescribeSelection(ScenarioSelectionException exception)
        {
            return exception.Failure switch
            {
                ScenarioSelectionFailure.NoMatch => (ProblemCodes.NotFound, string.Format(CultureInfo.CurrentCulture, Resource.ProjectPlan.Messages.Message_NoScenarioMatchesSelector, exception.Selector)),
                ScenarioSelectionFailure.SeveralMatches => (ProblemCodes.Ambiguous, string.Format(CultureInfo.CurrentCulture, Resource.ProjectPlan.Messages.Message_SeveralScenariosMatchSelector, exception.Selector, exception.MatchCount)),
                ScenarioSelectionFailure.NoScenarioData => (ProblemCodes.HasNoData, string.Format(CultureInfo.CurrentCulture, Resource.ProjectPlan.Messages.Message_ScenarioHasNoScenarioData, exception.Selector)),
                _ => (ProblemCodes.NotFound, exception.Message),
            };
        }

        // A project that did not compile: each of the compiler's errors, with its own code, where the project is. Its message
        // is the compiler's, built with the system's line end, which the response says as it says every other: with \n.
        private static Answer CompilationFailed(
            HttpContext context,
            JobResult result,
            string part,
            ExitCode exitCode,
            ConsoleResponse? console)
        {
            List<ProblemError> errors =
            [
                .. result.CompilationErrors.Select(x => PartError(part, x.Code, NewLineHelper.NormalizeNewLines(x.Message.TrimEnd()))),
            ];

            string detail = errors.Count == 1
                ? Resource.ProjectPlan.Messages.Message_ServeProjectHasACompilationError
                : string.Format(CultureInfo.CurrentCulture, Resource.ProjectPlan.Messages.Message_ServeProjectHasCompilationErrors, errors.Count);

            return Problem(
                context,
                ProblemHelper.Create(context, ProblemKind.CompilationFailed, detail, errors, console, warnings: Warnings(result)),
                exitCode);
        }

        // The warnings of the check before the load, each at its place in the project, for the answer and for the problems of a
        // job that loaded the project. Null when the project has none, and so the member is not there.
        private static List<ProblemError>? Warnings(JobResult result) =>
            result.Warnings.Count == 0
                ? null
                : [.. result.Warnings.Select(x => new ProblemError
                {
                    Pointer = $@"{CompileOptionsHelper.GetPointer(c_RequestPointer, c_ProjectPart)}{x.Pointer}",
                    Code = x.Code,
                    Detail = x.Detail,
                })];

        // A project that compiled, whose outputs the job went on to produce - those it could - one or more of which could
        // not be: the problem has the metrics and the outputs that were produced, which a caller may still want.
        private static Answer OutputFailed(
            HttpContext context,
            JobResult result,
            CompileOptions options,
            MemoryJobSink sink,
            IReadOnlyList<OutputResponse> outputs,
            ExitCode exitCode,
            ConsoleResponse? console)
        {
            HashSet<JobOutput> produced = [.. sink.Outputs.Select(x => x.Output)];
            string outputsPointer = CompileOptionsHelper.GetPointer(CompileOptionsHelper.OptionsPointer, @"outputs");

            List<ProblemError> errors =
            [
                .. CompileOptionsHelper.GetRequestedOutputs(options)
                    .Where(x => !produced.Contains(x))
                    .Select(x => new ProblemError
                    {
                        Pointer = CompileOptionsHelper.GetPointer(outputsPointer, CompileOptionsHelper.GetOutputName(x)),
                        Code = ProblemCodes.Failed,
                        Detail = string.Format(CultureInfo.CurrentCulture, Resource.ProjectPlan.Messages.Message_ServeOutputFailed, Words(CompileOptionsHelper.GetOutputName(x))),
                    }),
            ];

            string detail = errors.Count switch
            {
                0 => Resource.ProjectPlan.Messages.Message_ServeAnOutputFailed,
                1 => errors[0].Detail,
                _ => string.Format(CultureInfo.CurrentCulture, Resource.ProjectPlan.Messages.Message_ServeOutputsFailed, errors.Count),
            };

            return Problem(
                context,
                ProblemHelper.Create(
                    context,
                    ProblemKind.OutputFailed,
                    detail,
                    errors.Count > 0 ? errors : null,
                    console,
                    MetricsResponse.From(result.Metrics ?? throw new InvalidOperationException()),
                    outputs,
                    result.Simulation is null ? null : SimulationResponse.From(result.Simulation),
                    TrackedScenarioResponse.From(result.TrackedScenarios),
                    ScenarioChartResponse.From(result.ScenarioChart),
                    Warnings(result)),
                exitCode);
        }

        // An output's name - ganttChart - as words: gantt chart.
        private static string Words(string name)
        {
            var words = new StringBuilder();

            foreach (char c in name)
            {
                if (char.IsUpper(c))
                {
                    words.Append(' ');
                }

                words.Append(char.ToLowerInvariant(c));
            }

            return words.ToString();
        }

        private static ConsoleResponse ToConsoleResponse(
            BufferedConsole console,
            ExitCode exitCode)
        {
            return new ConsoleResponse((int)exitCode, console.Output, console.Error, console.Transcript);
        }

        // The name of a file that a client sent, without the path that came with it. Path.GetFileName takes only the
        // separators of the system that the server runs on. Thus, on Linux it kept ..\..\plan.zpp whole, and the outputs
        // had names that start with ..\ in the answer and in the zip. The name is what follows the last / , \ or : on
        // each system, as Path.GetFileName gives it on Windows.
        internal static string UploadFileName(string fileName)
        {
            ArgumentNullException.ThrowIfNull(fileName);
            int separator = fileName.LastIndexOfAny(s_UploadNameSeparators);
            return separator < 0 ? fileName : fileName[(separator + 1)..];
        }

        private static OutputResponse ToOutputResponse(
            JobOutput output,
            byte[] content,
            CompileOptions options,
            string projectTitle)
        {
            string filename = CompileOptionsHelper.BuildOutputFilename(output, options, projectTitle);
            return new OutputResponse(output, filename, CompileOptionsHelper.GetContentType(filename), content);
        }

        // The outputs, each in the file zpp would have written, with the rest of the response in result.json. Every
        // file is stamped with the time the job ran at - the time now gave it, if it was given one - rather than the
        // time the zip was made.
        private static IResult Zip(
            CompileResponse response,
            string projectTitle,
            DateTimeOffset runsAt)
        {
            DateTimeOffset lastWriteTime = runsAt.DateTime < s_EarliestZipTime
                ? new DateTimeOffset(s_EarliestZipTime, runsAt.Offset)
                : runsAt.DateTime > s_LatestZipTime ? new DateTimeOffset(s_LatestZipTime, runsAt.Offset) : runsAt;

            using var stream = new MemoryStream();

            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (OutputResponse output in response.Outputs)
                {
                    AddZipEntry(zip, output.FileName, lastWriteTime, output.Content ?? []);
                }

                CompileResponse result = response with { Outputs = [.. response.Outputs.Select(x => x with { Content = null })] };
                AddZipEntry(zip, c_ResultFilename, lastWriteTime, JsonSerializer.SerializeToUtf8Bytes(result, JsonOptions));
            }

            return Results.File(stream.ToArray(), c_ZipMediaType, $@"{projectTitle}.zip");
        }

        private static void AddZipEntry(
            ZipArchive zip,
            string name,
            DateTimeOffset lastWriteTime,
            byte[] content)
        {
            ZipArchiveEntry entry = zip.CreateEntry(name);
            entry.LastWriteTime = lastWriteTime;

            using Stream entryStream = entry.Open();
            entryStream.Write(content);
        }

        // One line of the log for a request: what it was answered with - the problem, if it was one - and, if a job ran, how it
        // ended. The request's trace id is on it, with every line of the log.
        private void Log(
            HttpContext context,
            Answer answer,
            Stopwatch stopwatch)
        {
            if (answer.ExitCode is ExitCode exitCode)
            {
                m_Logger.LogInformation(
                    "{Method} {Path}: {StatusCode} {Problem}, exit code {ExitCode}, after {ElapsedMilliseconds} ms",
                    context.Request.Method,
                    context.Request.Path,
                    answer.Status,
                    answer.Problem ?? @"ok",
                    (int)exitCode,
                    stopwatch.ElapsedMilliseconds);
            }
            else
            {
                m_Logger.LogInformation(
                    "{Method} {Path}: {StatusCode} {Problem}, after {ElapsedMilliseconds} ms",
                    context.Request.Method,
                    context.Request.Path,
                    answer.Status,
                    answer.Problem ?? @"refused",
                    stopwatch.ElapsedMilliseconds);
            }
        }

        #endregion
    }
}
