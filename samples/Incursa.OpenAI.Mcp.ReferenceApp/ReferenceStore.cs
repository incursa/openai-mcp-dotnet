// Copyright (c) Incursa
//
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
//
//     http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

using System.Security.Claims;

namespace Incursa.OpenAI.Mcp.ReferenceApp;

public sealed class ReferenceStore
{
    private const string ProjectResourcePrefix = "incursa-reference://project/";
    internal const string ProjectResourceTemplate = ProjectResourcePrefix + "{projectId}";

    private readonly Lock gate = new();
    private readonly List<CustomerRecord> customers =
    [
        new("customer_alpine", "demo", "Alpine Workshop"),
        new("customer_harbor", "demo", "Harbor & Pine"),
        new("customer_isolated", "other", "Other Tenant Record"),
    ];

    private readonly List<ProjectRecord> projects =
    [
        new("project_launch", "demo", "customer_alpine", "Spring launch", "active"),
        new("project_refresh", "demo", "customer_harbor", "Store refresh", "planning"),
        new("project_private", "other", "customer_isolated", "Other tenant project", "active"),
    ];

    private readonly List<TaskRecord> tasks =
    [
        new("task_copy", "demo", "project_launch", "Approve homepage copy", false, 1),
        new("task_photos", "demo", "project_launch", "Select product photos", true, 2),
        new("task_layout", "demo", "project_refresh", "Review floor layout", false, 1),
        new("task_isolated", "other", "project_private", "Private tenant task", false, 1),
    ];

    public Task<ReferenceSnapshot> GetSnapshotAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string tenant = GetTenant(principal);
        lock (gate)
        {
            return Task.FromResult(new ReferenceSnapshot(
                customers.Where(item => item.TenantId == tenant).ToArray(),
                projects.Where(item => item.TenantId == tenant).ToArray(),
                tasks.Where(item => item.TenantId == tenant).ToArray()));
        }
    }

    public Task<TaskRecord?> CompleteTaskAsync(string taskId, ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string tenant = GetTenant(principal);
        lock (gate)
        {
            int index = tasks.FindIndex(item => item.Id == taskId && item.TenantId == tenant);
            if (index < 0)
            {
                return Task.FromResult<TaskRecord?>(null);
            }

            TaskRecord current = tasks[index];
            if (current.Completed)
            {
                return Task.FromResult<TaskRecord?>(current);
            }

            TaskRecord updated = current with { Completed = true, Version = current.Version + 1 };
            tasks[index] = updated;
            return Task.FromResult<TaskRecord?>(updated);
        }
    }

    public Task<IReadOnlyList<MentionResult>> SearchAsync(string? query, ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string tenant = GetTenant(principal);
        string term = query?.Trim() ?? string.Empty;
        lock (gate)
        {
            IReadOnlyList<MentionResult> results = projects
                .Where(item => item.TenantId == tenant && item.Name.Contains(term, StringComparison.OrdinalIgnoreCase))
                .Take(10)
                .Select(item => new MentionResult(item.Id, "project", item.Name, ProjectResourcePrefix + Uri.EscapeDataString(item.Id)))
                .ToArray();
            return Task.FromResult(results);
        }
    }

    private static string GetTenant(ClaimsPrincipal principal) =>
        principal.FindFirstValue("tenant_id") ?? throw new InvalidOperationException("Tenant claim is required.");
}
