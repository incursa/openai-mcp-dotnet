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

namespace Incursa.OpenAI.Mcp.Extensions;

/// <summary>Names defined by the OpenAI MCP Extensions specification.</summary>
public static class OpenAiMcpConstants
{
    public const string UiMetadata = "openai/ui";
    public const string PreviewMetadata = "openai/preview";
    public const string ThumbnailMetadata = "openai/thumbnail";
    public const string ResourceMetadata = "openai/resource";
    public const string DeepLinkContext = "openai/deepLink";
    public const string NavigateMethod = "openai/notifications/navigate";
    public const string DeepLinkNotificationMethod = "openai/notifications/deepLink";
    public const string SetReusePatternsMethod = "openai/deepLink/setReusePatterns";
    public const string OccludingRectsContext = "openai/occludingRects";
    public const string FilesCapability = "openai/files";
    public const string SettingsCapability = "openai/settings";
    public const string MentionsCapability = "openai/mentions";
    public const string ElicitationCapability = "openai/elicitation";
    public const string MessageCapability = "openai/message";
    public const string ModelContextCapability = "openai/modelContext";
    public const string FormElicitationMethod = "openai/elicitation/create";
    public const string ResourceWriteMethod = "openai/resources/write";
    public const string FileOpenMethod = "openai/files/open";
    public const string ModernProtocolVersion = "2026-07-28";
}
