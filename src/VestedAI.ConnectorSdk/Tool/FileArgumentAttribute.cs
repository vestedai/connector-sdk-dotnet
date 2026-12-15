namespace VestedAI.ConnectorSdk.Tool;

/// <summary>
/// Marks an Args property as a <b>conversation file reference</b>: the model
/// passes the file's id (the id shown in the conversation's
/// <c>[Files attached…]</c> list), and the platform delivers the file's
/// original bytes to the handler in <see cref="ToolContext.Files"/>.
/// </summary>
/// <remarks>
/// <para>
/// Use it whenever a tool needs a file the user uploaded. A model cannot pass
/// the file itself — it never holds the original bytes, and writing them out
/// as base64 costs about one output token per three bytes, so anything but a
/// tiny file runs past the model's output limit (and the bytes it does write
/// are not the file).
/// </para>
/// <para>
/// The property must be a <see cref="string"/> (one file) or a list/array of
/// strings (several). <see cref="Reflection.DeclarationFactory"/> emits
/// <c>"x-vested-file": true</c> on it in the input schema; the runtime then:
/// accepts only an id that belongs to the run's own conversation (and so the
/// caller's tenant) — anything else is refused before the connector is called;
/// fetches the original bytes; and sends them on the tool call, never inside
/// the arguments. The property itself still receives the id the model passed.
/// </para>
/// <para>
/// Requires a hub that resolves file arguments. On an older hub the id arrives
/// but <see cref="ToolContext.Files"/> is empty —
/// <see cref="ToolContext.RequireFile"/> then fails with a clear message
/// instead of the handler working on nothing.
/// </para>
/// <example>
/// <code>
/// public class Args
/// {
///     [JsonPropertyName("fileId")]
///     [FileArgument]
///     [Description("Id of the attached file to upload.")]
///     public string? FileId { get; set; }
/// }
///
/// var file = ctx.RequireFile(args.FileId!);   // name, mime type, bytes
/// </code>
/// </example>
/// </remarks>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class FileArgumentAttribute : Attribute
{
    /// <summary>The JSON-schema keyword the attribute emits.</summary>
    public const string SchemaKeyword = "x-vested-file";
}
