namespace VestedAI.ConnectorSdk.Tool;

/// <summary>
/// Per-invocation context provided by the hub on each ToolCallRequest.
/// Use for tenant scoping, audit fields, and run/conversation correlation.
/// </summary>
/// <remarks>
/// ERP-identity fields (<see cref="EmployeeNo"/>, <see cref="ErpIdentifier"/>,
/// <see cref="ErpDepartmentIdentifiers"/>) are init-only properties rather than
/// positional record parameters because C# 12 positional parameters cannot default
/// to collection literals. This keeps <c>TreatWarningsAsErrors</c> clean (no
/// <c>null!</c> suppression) while remaining backward-compatible for callers that
/// use positional or named construction with the existing six parameters.
/// </remarks>
public sealed record ToolContext(
    int OrgId,
    string AgentKey,
    string RunId,
    string ConversationId,
    string UserEmail = "",
    int UserId = 0)
{
    /// <summary>
    /// The caller's ERP employee number. Empty string when unset.
    /// Source: <c>ToolCallRequest.employee_no</c> (proto field 10).
    /// </summary>
    public string EmployeeNo { get; init; } = "";

    /// <summary>
    /// The caller's primary ERP identifier (e.g. SAP user ID). Empty string when unset.
    /// Source: <c>ToolCallRequest.erp_identifier</c> (proto field 11).
    /// </summary>
    public string ErpIdentifier { get; init; } = "";

    /// <summary>
    /// ERP identifiers of every department the caller belongs to.
    /// Empty list when unset. Never null.
    /// Source: <c>ToolCallRequest.erp_department_identifiers</c> (proto field 12, repeated).
    /// </summary>
    public IReadOnlyList<string> ErpDepartmentIdentifiers { get; init; } = Array.Empty<string>();

    /// <summary>
    /// What the core's SQL gate resolved for this call, or null when it sent
    /// none. ⚠ Null is NOT an empty table list — see <see cref="SchemaContext"/>.
    /// Source: <c>ToolCallRequest.schema_context</c> (proto field 16).
    /// </summary>
    public SchemaContext? SchemaContext { get; init; }

    /// <summary>
    /// Lazy access to the caller's sealed credential. Null for connectors that
    /// declare no credential schema.
    /// </summary>
    public VestedAI.ConnectorSdk.Credential.CredentialResolver? Credentials { get; init; }

    /// <summary>
    /// True when the platform forwarded a sealed credential for this caller.
    /// False for a connector that declares no credential schema.
    /// </summary>
    public bool HasCredential() => Credentials?.HasCredential() ?? false;

    /// <summary>
    /// Conversation files the platform resolved for this call: one per file id
    /// the model passed in a <see cref="FileArgumentAttribute"/> argument, with
    /// the original bytes. Empty for a tool without file arguments, when the
    /// model left them empty, or on a hub that does not resolve files. Never null.
    /// Source: <c>ToolCallRequest.files</c> (proto field 18).
    /// </summary>
    /// <remarks>
    /// Every entry has already been checked by the platform: the id belongs to
    /// the calling run's own conversation (and so the caller's tenant), and the
    /// bytes are that file's. A connector never fetches files itself.
    /// </remarks>
    public IReadOnlyList<ToolFile> Files { get; init; } = Array.Empty<ToolFile>();

    /// <summary>
    /// The resolved file with this id, or null when the platform sent none
    /// (an empty id included).
    /// </summary>
    public ToolFile? FindFile(string? fileId)
    {
        if (string.IsNullOrWhiteSpace(fileId))
        {
            return null;
        }

        var id = fileId.Trim();
        foreach (var file in Files)
        {
            if (string.Equals(file.FileId, id, StringComparison.Ordinal))
            {
                return file;
            }
        }

        return null;
    }

    /// <summary>
    /// The resolved file with this id. Throws
    /// <see cref="VestedAI.ConnectorSdk.Errors.ConnectorException"/> — whose
    /// message reaches the model as the tool error — when the platform did not
    /// deliver it: the argument is not marked <see cref="FileArgumentAttribute"/>,
    /// or the hub predates file arguments. (An id the platform refused never
    /// reaches the handler at all.)
    /// </summary>
    public ToolFile RequireFile(string fileId)
    {
        return FindFile(fileId) ?? throw new VestedAI.ConnectorSdk.Errors.ConnectorException(
            $"File '{fileId}' was not delivered with this tool call. The platform delivers a file only for an " +
            "argument marked [FileArgument], and only from a hub that supports file arguments (connector SDK 0.11.0+).");
    }

    /// <summary>
    /// The calling user's credentials for this integration, decrypted.
    ///
    /// The envelope is opened and its identity binding verified inside the SDK,
    /// so a connector author cannot skip the check that makes per-user auth mean
    /// anything: an envelope sealed for another user throws rather than
    /// returning someone else's secrets.
    /// </summary>
    public IReadOnlyDictionary<string, string> Credential()
    {
        if (Credentials is null)
        {
            throw new VestedAI.ConnectorSdk.Credential.CredentialUnavailableException(
                "No user credential was supplied for this tool call. Either this connector " +
                "declares no credential schema, or the platform refused the call before dispatch.");
        }

        return Credentials.Credential();
    }
}
