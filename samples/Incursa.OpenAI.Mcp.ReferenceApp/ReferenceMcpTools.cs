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

using System.ComponentModel;
using System.Security.Claims;
using ModelContextProtocol.Server;

namespace Incursa.OpenAI.Mcp.ReferenceApp;

[McpServerToolType]
public sealed class ReferenceMcpTools(ReferenceStore store, IHttpContextAccessor httpContextAccessor)
{
    [McpServerTool(Name = "reference_list_projects", ReadOnly = true)]
    [Description("Lists synthetic projects visible to the authenticated tenant.")]
    public async Task<IReadOnlyList<ProjectRecord>> ListProjectsAsync(CancellationToken cancellationToken)
    {
        ClaimsPrincipal principal = GetPrincipal();
        ReferenceSnapshot snapshot = await store.GetSnapshotAsync(principal, cancellationToken);
        return snapshot.Projects;
    }

    [McpServerTool(Name = "reference_search_mentions", ReadOnly = true)]
    [Description("Searches synthetic project mentions and returns stable deep links.")]
    public Task<IReadOnlyList<MentionResult>> SearchMentionsAsync(
        [Description("Case-insensitive project name fragment.")] string? query,
        CancellationToken cancellationToken) => store.SearchAsync(query, GetPrincipal(), cancellationToken);

    [McpServerTool(Name = "reference_complete_task", Destructive = false, Idempotent = true)]
    [Description("Completes one synthetic task after the caller has explicit reference.write scope.")]
    public async Task<TaskRecord> CompleteTaskAsync(
        [Description("Stable synthetic task identifier.")] string taskId,
        CancellationToken cancellationToken)
    {
        ClaimsPrincipal principal = GetPrincipal();
        if (!principal.HasClaim("scope", "reference.write"))
        {
            throw new UnauthorizedAccessException("reference.write scope is required.");
        }

        return await store.CompleteTaskAsync(taskId, principal, cancellationToken)
            ?? throw new KeyNotFoundException($"Task '{taskId}' was not found for the current tenant.");
    }

    private ClaimsPrincipal GetPrincipal() =>
        httpContextAccessor.HttpContext?.User ?? throw new InvalidOperationException("An authenticated HTTP request is required.");
}
