namespace VestedAI.ConnectorSdk.Tool;

/// <summary>
/// A conversation file the platform resolved for this tool call — the original
/// bytes of a file the model named in a <see cref="FileArgumentAttribute"/>
/// argument. Read it from <see cref="ToolContext.Files"/>, or with
/// <see cref="ToolContext.RequireFile"/>.
/// </summary>
/// <param name="FileId">The id the model passed (as it appears in the arguments).</param>
/// <param name="Name">The original file name, e.g. <c>invoice.pdf</c>.</param>
/// <param name="MimeType">The file's MIME type, e.g. <c>application/pdf</c>.</param>
/// <param name="Content">The original bytes, unchanged.</param>
/// <param name="Argument">The argument that referenced it, e.g. <c>fileId</c>.</param>
public sealed record ToolFile(
    string FileId,
    string Name,
    string MimeType,
    ReadOnlyMemory<byte> Content,
    string Argument)
{
    /// <summary>Size of <see cref="Content"/> in bytes.</summary>
    public long Size => Content.Length;
}
