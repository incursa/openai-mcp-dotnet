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

namespace Incursa.Mcp.Extensions.Events;

/// <summary>Controls wire-level differences between SEP-3415 Beta and OpenAI's webhook profile.</summary>
public enum EventCompatibilityProfile
{
    /// <summary>SEP-3415 Beta under the <c>io.modelcontextprotocol/events</c> extension identifier.</summary>
    Sep3415Beta,

    /// <summary>OpenAI's webhook-only compatibility profile, including legacy initialization.</summary>
    OpenAiWebhook,
}
