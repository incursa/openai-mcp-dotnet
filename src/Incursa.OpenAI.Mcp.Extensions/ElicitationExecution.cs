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

using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Incursa.OpenAI.Mcp.Extensions;

/// <summary>Executes an extended form using the current MCP tool request.</summary>
public static class OpenAiElicitationExecution
{
    /// <summary>
    /// Requests an extended form, or returns its response when the tool is invoked again by MRTR.
    /// Returns null when extended forms are unavailable for the current client and transport.
    /// </summary>
    /// <param name="context">The tool's current request context, including per-request client capabilities.</param>
    /// <param name="inputKey">The key for this prompt. Use a distinct key for each round.</param>
    /// <param name="message">The prompt shown to the user.</param>
    /// <param name="requestedSchema">The extended form schema.</param>
    /// <param name="requestState">Optional application state for the client to echo on the next MRTR call.</param>
    /// <param name="allowLegacyServerRequests">Whether the current transport can send server-to-client requests.</param>
    /// <param name="cancellationToken">Cancellation for the current request.</param>
    /// <remarks>
    /// For modern clients, the first call throws <see cref="InputRequiredException"/> for the SDK to handle.
    /// The adapter checks submit actions and resource choices. The caller verifies state, authorization and field constraints.
    /// Enable legacy server requests only on a bidirectional transport, such as stateful Streamable HTTP.
    /// </remarks>
    public static async ValueTask<ElicitResult?> RequestFormAsync(
        RequestContext<CallToolRequestParams> context,
        string inputKey,
        string message,
        JsonObject requestedSchema,
        string? requestState = null,
        bool allowLegacyServerRequests = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(inputKey);
        cancellationToken.ThrowIfCancellationRequested();

        var server = context.Server;
        if (OpenAiProtocolProfile.SupportsModernExtensions(server.NegotiatedProtocolVersion))
        {
            // The SDK also normalizes elicitation:{} to form support. Extended MRTR requires an explicit form object.
            var capabilities = context.Params.Meta?[MetaKeys.ClientCapabilities] as JsonObject;
            if (!server.IsMrtrSupported || !OpenAiClientCapabilityReader.SupportsModernFormElicitation(capabilities))
            {
                return null;
            }

            if (context.Params.InputResponses?.TryGetValue(inputKey, out var response) == true)
            {
                return CheckResponse(response.Deserialize(InputResponse.ElicitResultJsonTypeInfo), requestedSchema);
            }

            var request = OpenAiElicitation.CreateModernRequest(message, requestedSchema);
            var parameters = request["params"]!.Deserialize<ElicitRequestParams>(McpJsonUtilities.DefaultOptions)!;
            throw new InputRequiredException(
                new Dictionary<string, InputRequest> { [inputKey] = InputRequest.ForElicitation(parameters) },
                requestState);
        }

        if (!allowLegacyServerRequests || server.NegotiatedProtocolVersion is null ||
            server.ClientCapabilities?.Extensions?.TryGetValue(OpenAiMcpConstants.ElicitationCapability, out var extension) != true ||
            !OpenAiClientCapabilityReader.HasExtendedForm(JsonSerializer.SerializeToNode(extension, McpJsonUtilities.DefaultOptions)))
        {
            return null;
        }

        var legacy = OpenAiElicitation.CreateLegacyRequest(message, requestedSchema);
        var reply = await server.SendRequestAsync(
            new JsonRpcRequest
            {
                Method = legacy["method"]!.GetValue<string>(),
                Params = legacy["params"]!.DeepClone(),
            },
            cancellationToken).ConfigureAwait(false);

        return CheckResponse(reply.Result?.Deserialize(InputResponse.ElicitResultJsonTypeInfo), requestedSchema);
    }

    private static ElicitResult CheckResponse(ElicitResult? result, JsonObject schema)
    {
        if (result is null)
        {
            throw new McpProtocolException("The form response is missing.", McpErrorCode.InvalidParams);
        }

        if (result.Action == "accept")
        {
            try
            {
                OpenAiElicitation.ValidateSelections(schema, result.Content!);
            }
            catch (ArgumentException exception)
            {
                throw new McpProtocolException("Invalid form selection.", exception, McpErrorCode.InvalidParams);
            }
        }

        return result;
    }
}
