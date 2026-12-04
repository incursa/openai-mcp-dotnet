namespace Incursa.OpenAI.Mcp.ReferenceApp;

public sealed record CustomerRecord(string Id, string TenantId, string Name);

public sealed record ProjectRecord(string Id, string TenantId, string CustomerId, string Name, string Status);

public sealed record TaskRecord(string Id, string TenantId, string ProjectId, string Title, bool Completed, int Version);

public sealed record ReferenceSnapshot(
    IReadOnlyList<CustomerRecord> Customers,
    IReadOnlyList<ProjectRecord> Projects,
    IReadOnlyList<TaskRecord> Tasks);

public sealed record MentionResult(string Id, string Type, string Label, string DeepLink);
