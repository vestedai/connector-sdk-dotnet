using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Google.Protobuf;
using Vested.V1;
using VestedAI.ConnectorSdk.Errors;
using VestedAI.ConnectorSdk.Reflection;
using VestedAI.ConnectorSdk.Runtime;
using VestedAI.ConnectorSdk.Tool;
using Xunit;
using ToolFile = VestedAI.ConnectorSdk.Tool.ToolFile;

namespace VestedAI.ConnectorSdk.Tests.Tool;

// File arguments (SDK 0.11.0). What these pin down:
//   - [FileArgument] emits "x-vested-file": true on exactly the marked
//     property, under the property's wire name, for one id or a list of ids;
//   - a tool without [FileArgument] publishes the schema it always did;
//   - a misplaced attribute fails at declaration time, not at the first call;
//   - ToolCallRequest.files (proto field 18) reaches the handler as
//     ToolContext.Files, bytes unchanged; an older hub's request yields an
//     empty list, never null;
//   - the channel accepts hub frames carrying files larger than gRPC's 4 MB default.

public class FileArgumentFixtures
{
    public class AttachArgs
    {
        [JsonPropertyName("recordNo")]
        public string RecordNo { get; set; } = "";

        [JsonPropertyName("fileId")]
        [FileArgument]
        public string? FileId { get; set; }
    }

    [Tool(Key = "files.attach", Description = "Attach a file.", Sensitivity = "write")]
    public class AttachTool : ToolHandler<AttachArgs, EchoResult>
    {
        public override Task<EchoResult> HandleAsync(AttachArgs args, ToolContext ctx)
        {
            var file = ctx.FindFile(args.FileId);
            return Task.FromResult(new EchoResult
            {
                FileCount = ctx.Files.Count,
                Name = file?.Name ?? "",
                MimeType = file?.MimeType ?? "",
                Argument = file?.Argument ?? "",
                ContentBase64 = file is null ? "" : Convert.ToBase64String(file.Content.Span),
                Size = file?.Size ?? -1,
            });
        }
    }

    public class EchoResult
    {
        public int FileCount { get; set; }
        public string Name { get; set; } = "";
        public string MimeType { get; set; } = "";
        public string Argument { get; set; } = "";
        public string ContentBase64 { get; set; } = "";
        public long Size { get; set; }
    }

    public class ManyArgs
    {
        [FileArgument]
        public List<string> Attachments { get; set; } = new();

        [FileArgument]
        public string[] More { get; set; } = Array.Empty<string>();
    }

    [Tool(Key = "files.many", Description = "Several files.")]
    public class ManyTool : ToolHandler<ManyArgs, EchoResult>
    {
        public override Task<EchoResult> HandleAsync(ManyArgs args, ToolContext ctx) => Task.FromResult(new EchoResult());
    }

    public abstract class BaseArgs
    {
        [JsonPropertyName("documentId")]
        [FileArgument]
        public string DocumentId { get; set; } = "";
    }

    public class DerivedArgs : BaseArgs
    {
        [JsonPropertyName("note")]
        public string Note { get; set; } = "";
    }

    [Tool(Key = "files.inherited", Description = "Inherited file argument.")]
    public class InheritedTool : ToolHandler<DerivedArgs, EchoResult>
    {
        public override Task<EchoResult> HandleAsync(DerivedArgs args, ToolContext ctx) => Task.FromResult(new EchoResult());
    }

    public class PlainArgs
    {
        [JsonPropertyName("fileId")]
        public string FileId { get; set; } = "";
    }

    [Tool(Key = "files.plain", Description = "No file argument.")]
    public class PlainTool : ToolHandler<PlainArgs, EchoResult>
    {
        public override Task<EchoResult> HandleAsync(PlainArgs args, ToolContext ctx) => Task.FromResult(new EchoResult());
    }

    public class WrongTypeArgs
    {
        [FileArgument]
        public int FileNumber { get; set; }
    }

    [Tool(Key = "files.wrong", Description = "Wrong type.")]
    public class WrongTypeTool : ToolHandler<WrongTypeArgs, EchoResult>
    {
        public override Task<EchoResult> HandleAsync(WrongTypeArgs args, ToolContext ctx) => Task.FromResult(new EchoResult());
    }
}

public class FileArgumentTests
{
    private static JsonElement Properties(Type tool) =>
        JsonDocument.Parse(DeclarationFactory.FromToolType(tool).InputSchemaJson).RootElement.GetProperty("properties");

    private static bool Marked(JsonElement property) =>
        property.TryGetProperty("x-vested-file", out var v) && v.ValueKind == JsonValueKind.True;

    [Fact]
    public void Marks_exactly_the_file_argument_under_its_wire_name()
    {
        var properties = Properties(typeof(FileArgumentFixtures.AttachTool));

        Assert.True(Marked(properties.GetProperty("fileId")));
        Assert.False(Marked(properties.GetProperty("recordNo")));
    }

    [Fact]
    public void Marks_lists_and_arrays_of_ids()
    {
        var properties = Properties(typeof(FileArgumentFixtures.ManyTool));

        Assert.True(Marked(properties.GetProperty("Attachments")));
        Assert.True(Marked(properties.GetProperty("More")));
    }

    [Fact]
    public void Marks_an_inherited_file_argument()
    {
        var properties = Properties(typeof(FileArgumentFixtures.InheritedTool));

        Assert.True(Marked(properties.GetProperty("documentId")));
        Assert.False(Marked(properties.GetProperty("note")));
    }

    [Fact]
    public void A_tool_without_file_arguments_publishes_the_same_schema_as_before()
    {
        var decl = DeclarationFactory.FromToolType(typeof(FileArgumentFixtures.PlainTool));
        var raw = DeclarationFactory.NormalizeSchemaDialect(
            NJsonSchema.JsonSchema.FromType(typeof(FileArgumentFixtures.PlainArgs),
                new NJsonSchema.Generation.SystemTextJsonSchemaGeneratorSettings { FlattenInheritanceHierarchy = true }).ToJson());

        Assert.Equal(raw, decl.InputSchemaJson);
        Assert.DoesNotContain("x-vested-file", decl.InputSchemaJson);
    }

    [Fact]
    public void A_file_argument_that_is_not_a_string_fails_at_declaration()
    {
        var ex = Assert.Throws<ConnectorException>(() => DeclarationFactory.FromToolType(typeof(FileArgumentFixtures.WrongTypeTool)));

        Assert.Contains("FileNumber", ex.Message);
        Assert.Contains("string", ex.Message);
    }

    // --- ToolContext ----------------------------------------------------------

    private static ToolContext ContextWith(params ToolFile[] files) =>
        new(OrgId: 1, AgentKey: "a", RunId: "", ConversationId: "c") { Files = files };

    [Fact]
    public void Files_is_empty_not_null_by_default()
    {
        var ctx = new ToolContext(1, "a", "", "c");

        Assert.NotNull(ctx.Files);
        Assert.Empty(ctx.Files);
        Assert.Null(ctx.FindFile("f1"));
    }

    [Fact]
    public void FindFile_matches_the_id_exactly_and_ignores_blank_ids()
    {
        var pdf = new ToolFile("f_pdf", "a.pdf", "application/pdf", new byte[] { 1, 2 }, "fileId");
        var ctx = ContextWith(pdf);

        Assert.Same(pdf, ctx.FindFile("f_pdf"));
        Assert.Same(pdf, ctx.FindFile("  f_pdf "));
        Assert.Null(ctx.FindFile("F_PDF"));
        Assert.Null(ctx.FindFile(""));
        Assert.Null(ctx.FindFile(null));
        Assert.Equal(2, pdf.Size);
    }

    [Fact]
    public void RequireFile_explains_a_missing_file()
    {
        var ex = Assert.Throws<ConnectorException>(() => ContextWith().RequireFile("f_x"));

        Assert.Contains("f_x", ex.Message);
        Assert.Contains("[FileArgument]", ex.Message);
    }

    // --- Dispatcher: proto field 18 → ToolContext.Files -------------------

    private sealed class Capture
    {
        private readonly ConcurrentQueue<ConnectorMsg> _q = new();
        public IReadOnlyCollection<ConnectorMsg> Messages => _q;
        public Task SendAsync(ConnectorMsg m) { _q.Enqueue(m); return Task.CompletedTask; }
    }

    private static async Task<JsonElement> Dispatch(ToolCallRequest request)
    {
        var decl = DeclarationFactory.FromToolType(typeof(FileArgumentFixtures.AttachTool));
        var tools = new Dictionary<string, ToolDeclaration>(StringComparer.Ordinal) { [decl.Key] = decl };
        var capture = new Capture();
        new Dispatcher(tools, capture.SendAsync).Dispatch(request);

        var deadline = DateTime.UtcNow.AddSeconds(3);
        while (capture.Messages.Count == 0 && DateTime.UtcNow < deadline)
            await Task.Delay(10);

        var response = Assert.Single(capture.Messages).ToolCallResponse;
        Assert.Equal(ToolCallResponse.ResultOneofCase.ResultJson, response.ResultCase);
        return JsonDocument.Parse(response.ResultJson.ToStringUtf8()).RootElement.Clone();
    }

    public static TheoryData<string, string, byte[]> Bodies() => new()
    {
        { "invoice.pdf", "application/pdf", Encoding.ASCII.GetBytes("%PDF-1.7\n").Concat(new byte[] { 0x00, 0xff, 0xfe, 0x0d, 0x0a }).ToArray() },
        { "stock.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", new byte[] { 0x50, 0x4b, 0x03, 0x04, 0x00, 0x8b } },
        { "scan.png", "image/png", new byte[] { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a, 0x00 } },
    };

    [Theory]
    [MemberData(nameof(Bodies))]
    public async Task Dispatcher_delivers_resolved_files_on_the_context_byte_for_byte(string name, string mime, byte[] body)
    {
        var request = new ToolCallRequest
        {
            ToolKey = "files.attach",
            InvocationId = "inv-" + name,
            ArgsJson = ByteString.CopyFromUtf8("{\"recordNo\":\"PI-1\",\"fileId\":\"f_1\"}"),
            OrganizationId = "1",
        };
        request.Files.Add(new Vested.V1.ToolFile
        {
            FileId = "f_1", Name = name, MimeType = mime, Content = ByteString.CopyFrom(body), Size = body.Length, Argument = "fileId",
        });

        var result = await Dispatch(request);

        Assert.Equal(1, result.GetProperty("FileCount").GetInt32());
        Assert.Equal(name, result.GetProperty("Name").GetString());
        Assert.Equal(mime, result.GetProperty("MimeType").GetString());
        Assert.Equal("fileId", result.GetProperty("Argument").GetString());
        Assert.Equal(body.Length, result.GetProperty("Size").GetInt64());
        Assert.Equal(Convert.ToBase64String(body), result.GetProperty("ContentBase64").GetString());
    }

    [Fact]
    public async Task A_request_without_files_gives_an_empty_list()
    {
        var result = await Dispatch(new ToolCallRequest
        {
            ToolKey = "files.attach",
            InvocationId = "inv-none",
            ArgsJson = ByteString.CopyFromUtf8("{\"recordNo\":\"PI-1\",\"fileId\":\"f_1\"}"),
            OrganizationId = "1",
        });

        Assert.Equal(0, result.GetProperty("FileCount").GetInt32());
        Assert.Equal(-1, result.GetProperty("Size").GetInt64());
    }

    [Fact]
    public void The_channel_accepts_frames_larger_than_the_grpc_default()
    {
        var options = GrpcClient.BuildChannelOptions(insecure: true);

        Assert.Equal(32 * 1024 * 1024, options.MaxReceiveMessageSize);
        Assert.True(options.MaxReceiveMessageSize > 20 * 1024 * 1024, "must exceed the runtime's 20 MB per-call file cap");
    }
}
