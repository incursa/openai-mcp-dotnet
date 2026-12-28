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
using System.Text.Json;
using System.Text.Json.Nodes;
using Incursa.OpenAI.Mcp.Extensions;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Incursa.OpenAI.Mcp.ReferenceApp;

internal sealed class ReferenceFormTool
{
    private const string FirstRound = "details";
    private const string SecondRound = "details-retry";
    private const string Prompt = "Enter a synthetic label and number of copies.";
    private const string Requirements = "Use 2 to 12 uppercase letters for the label and a whole number from 1 to 5 for copies.";

    private static readonly JsonObject Schema = new()
    {
        ["type"] = "object",
        ["properties"] = new JsonObject
        {
            ["label"] = new JsonObject { ["type"] = "string", ["pattern"] = "^[A-Z]{2,12}$" }
                .WithSuggestions(new OpenAiFormOption("ALPHA", "Alpha"), new OpenAiFormOption("BETA", "Beta")),
            ["copies"] = new JsonObject { ["type"] = "integer", ["minimum"] = 1, ["maximum"] = 5 },
        },
        ["required"] = new JsonArray("label", "copies"),
    };

    [McpServerTool(Name = "reference_collect_details", ReadOnly = true, UseStructuredContent = true)]
    [Description("Collects a synthetic label and copy count through a form or direct tool arguments.")]
    public static async Task<FormResult> CollectAsync(
        RequestContext<CallToolRequestParams> context,
        [Description("Optional label of 2 to 12 uppercase letters.")] string? label = null,
        [Description("Optional copy count from 1 to 5.")] int? copies = null,
        CancellationToken cancellationToken = default)
    {
        var round = context.Params.RequestState;
        var responses = context.Params.InputResponses;
        var validRound = round is null
            ? responses is null or { Count: 0 }
            : round is FirstRound or SecondRound && responses is { Count: 1 } && responses.ContainsKey(round);
        if (!validRound)
        {
            return new("invalid", "The form continuation is invalid. Start a new tool call.");
        }

        if (round is null && (label is not null || copies is not null))
        {
            return Validate(label, copies);
        }

        for (var attempt = round == SecondRound ? 2 : 1; attempt <= 2; attempt++)
        {
            var key = attempt == 1 ? FirstRound : SecondRound;
            ElicitResult? response;
            try
            {
                response = await OpenAiElicitationExecution.RequestFormAsync(
                    context,
                    key,
                    attempt == 1 ? Prompt : $"Try again. {Requirements}",
                    Schema,
                    requestState: key,
                    allowLegacyServerRequests: context.Server.SessionId is not null,
                    cancellationToken: cancellationToken);
            }
            catch (McpProtocolException exception) when (exception.ErrorCode == McpErrorCode.InvalidParams && exception.InnerException is ArgumentException)
            {
                // Retry a rejected submission once, using a distinct continuation key.
                continue;
            }

            if (response is null)
            {
                return new("arguments_required", $"Supply label and copies as tool arguments. {Requirements}");
            }

            switch (response.Action)
            {
                case "decline":
                    return new("declined", "The form was declined.");
                case "cancel":
                    return new("cancelled", "The form was cancelled.");
                case "accept" when response.Content is { } content:
                    var result = Validate(ReadLabel(content), ReadCopies(content));
                    if (result.Values is not null)
                    {
                        return result;
                    }

                    break;
            }
        }

        return new("invalid", Requirements);
    }

    private static FormResult Validate(string? label, int? copies)
    {
        if (label is { Length: >= 2 and <= 12 } && label.All(static c => c is >= 'A' and <= 'Z') &&
            copies is >= 1 and <= 5)
        {
            return new("accepted", "Details collected.", new(label, copies.Value));
        }

        return new("invalid", Requirements);
    }

    private static string? ReadLabel(IDictionary<string, JsonElement> content) =>
        content.TryGetValue("label", out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int? ReadCopies(IDictionary<string, JsonElement> content) =>
        content.TryGetValue("copies", out var value) && value.ValueKind == JsonValueKind.Number &&
        value.TryGetInt32(out var copies)
            ? copies
            : null;

    public sealed record FormResult(string Status, string Message, FormValues? Values = null);

    public sealed record FormValues(string Label, int Copies);
}
