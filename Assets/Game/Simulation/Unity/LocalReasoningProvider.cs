using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Game.Simulation.Core;
using UnityEngine;

namespace Game.Simulation.Unity
{
    public interface ILocalReasoningProvider
    {
        Task<LocalReasoningResult> RequestAsync(string prompt, CancellationToken cancellation);
    }

    public readonly struct LocalReasoningResult
    {
        public LocalReasoningResult(string status, int option = 0, int evidence = 0, string rationale = "",
            int promptTokens = 0, int outputTokens = 0, long durationMs = 0, string model = "",
            double promptMs = 0, double generationMs = 0, string request = null, string response = null)
        {
            Status = status; Option = option; Evidence = evidence; Rationale = rationale;
            PromptTokens = promptTokens; OutputTokens = outputTokens; DurationMs = durationMs; Model = model;
            PromptMs = promptMs; GenerationMs = generationMs;
            RequestPayload = request; ResponsePayload = response;
        }
        public string Status { get; }
        public int Option { get; }
        public int Evidence { get; }
        public string Rationale { get; }
        public int PromptTokens { get; }
        public int OutputTokens { get; }
        public long DurationMs { get; }
        public string Model { get; }
        public double PromptMs { get; }
        public double GenerationMs { get; }
        public string RequestPayload { get; }
        public string ResponsePayload { get; }
    }

    public sealed class LocalReasoningProvider : ILocalReasoningProvider
    {
        private const int MaxResponseBytes = 32768;
        private static readonly HttpClient Client = new HttpClient(new HttpClientHandler
        {
            UseProxy = false, AllowAutoRedirect = false, UseCookies = false
        });
        private static readonly Regex Field = new Regex(
            @"\G\s*""(?<key>option|evidence|rationale)""\s*:\s*(?:(?<number>[0-4])|""(?<text>[A-Za-z0-9 .,!?'-]{1,100})"")\s*(?<end>[,}])",
            RegexOptions.CultureInvariant);
        private static readonly SemaphoreSlim TransportSlot = new SemaphoreSlim(1, 1);
        private readonly Uri endpoint;
        private readonly string model;
        private readonly string key;

        // DTO fields are populated by JsonUtility from the llama.cpp response envelope.
#pragma warning disable 0649
        [Serializable] private sealed class Envelope { public Choice[] choices; public Usage usage; public Timing timings; public string model; }
        [Serializable] private sealed class Choice { public string finish_reason; public Message message; }
        [Serializable] private sealed class Message { public string content; }
        [Serializable] private sealed class Usage { public int prompt_tokens; public int completion_tokens; }
        [Serializable] private sealed class Timing { public double prompt_ms; public double predicted_ms; }
#pragma warning restore 0649
        [Serializable] private sealed class Instruction { public string role = "user"; public string content; }
        [Serializable] private sealed class ModelAlias { public string model; }

        public LocalReasoningProvider(string endpoint, string model, string key)
        {
            if (!IsPrivateEndpoint(endpoint, out var uri) || string.IsNullOrWhiteSpace(key) || key.Length > 1024 ||
                key.IndexOfAny(new[] { '\r', '\n' }) >= 0)
                throw new ArgumentException("An explicit private endpoint and a local API key are required.");
            this.endpoint = new Uri(uri, "/v1/chat/completions");
            this.model = model?.Trim();
            this.key = key;
        }

        public static bool IsPrivateEndpoint(string setting, out Uri uri)
        {
            if (!Uri.TryCreate(setting, UriKind.Absolute, out uri) || (uri.Scheme != "http" && uri.Scheme != "https") ||
                uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0 ||
                (uri.AbsolutePath != "/" && uri.AbsolutePath != "/v1/chat/completions") ||
                !IPAddress.TryParse(uri.Host, out var ip))
                return false;
            var bytes = ip.GetAddressBytes();
            return bytes.Length == 4 && (bytes[0] == 127 || bytes[0] == 10 ||
                (bytes[0] == 192 && bytes[1] == 168) || (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31));
        }

        public static string Setting(string name)
        {
            var process = Environment.GetEnvironmentVariable(name);
            return string.IsNullOrEmpty(process) && Environment.OSVersion.Platform == PlatformID.Win32NT
                ? Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User) : process;
        }

        public Task<LocalReasoningResult> RequestAsync(string prompt, CancellationToken cancellation) =>
            Task.Run(async () =>
            {
                await TransportSlot.WaitAsync(cancellation).ConfigureAwait(false);
                try { return await SendAsync(prompt, cancellation).ConfigureAwait(false); }
                finally { TransportSlot.Release(); }
            }, cancellation);

        private async Task<LocalReasoningResult> SendAsync(string prompt, CancellationToken cancellation)
        {
            var timer = Stopwatch.StartNew();
            if (prompt.Length > 2400)
                return new LocalReasoningResult("Input exceeds prompt budget");

            string schema = @"{""type"":""object"",""properties"":{""option"":{""type"":""integer"",""enum"":[0,1,2,3,4]},
                ""evidence"":{""type"":""integer"",""enum"":[0,1,2,3,4]},""rationale"":{""type"":""string"",
                ""pattern"":""^[A-Za-z0-9 .,!?'-]{1,100}$""}},""required"":[""option"",""evidence"",""rationale""],""additionalProperties"":false}";
            string prefix = "";
            if (!string.IsNullOrEmpty(model))
            {
                var aliasJson = JsonUtility.ToJson(new ModelAlias { model = model });
                prefix = aliasJson.Substring(1, aliasJson.Length - 2) + ",";
            }
            string json = "{" + prefix + "\"messages\":[" + JsonUtility.ToJson(new Instruction { content = prompt }) +
                "],\"max_tokens\":192,\"temperature\":0,\"chat_template_kwargs\":{\"enable_thinking\":false}," +
                "\"response_format\":{\"type\":\"json_object\",\"schema\":" + schema + "}}";

            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellation).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return new LocalReasoningResult("HTTP " + (int)response.StatusCode, durationMs: timer.ElapsedMilliseconds,
                    request: ObservatoryText.Redact(json, key));
            using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            using var body = new MemoryStream();
            var buffer = new byte[2048];
            int received;
            while ((received = await stream.ReadAsync(buffer, 0, buffer.Length, cancellation).ConfigureAwait(false)) != 0)
            {
                if (body.Length + received > MaxResponseBytes)
                    return new LocalReasoningResult("Response exceeds byte budget", durationMs: timer.ElapsedMilliseconds);
                body.Write(buffer, 0, received);
            }
            var envelope = JsonUtility.FromJson<Envelope>(Encoding.UTF8.GetString(body.ToArray()));
            var choice = envelope?.choices?.Length == 1 ? envelope.choices[0] : null;
            int option = 0, evidence = 0;
            string rationale = "";
            bool valid = choice?.finish_reason == "stop" && TryParseProposal(choice.message?.content, out option, out evidence, out rationale);
            string status = valid ? "Validated JSON" : choice?.finish_reason == "length" ? "Truncated" : "Invalid schema or finish state";
            return new LocalReasoningResult(status, option, evidence, rationale.Replace(key, "[redacted]"),
                envelope?.usage?.prompt_tokens ?? 0, envelope?.usage?.completion_tokens ?? 0,
                timer.ElapsedMilliseconds, CleanAlias(envelope?.model, key), envelope?.timings?.prompt_ms ?? 0,
                envelope?.timings?.predicted_ms ?? 0, ObservatoryText.Redact(json, key),
                ObservatoryText.Redact(choice?.message?.content, key));
        }

        private static string CleanAlias(string value, string secret)
        {
            if (string.IsNullOrEmpty(value))
                return "(not returned)";
            var alias = value.Replace('\\', '/');
            alias = alias.Substring(alias.LastIndexOf('/') + 1).Replace(secret, "[redacted]");
            return Regex.IsMatch(alias, @"\A[A-Za-z0-9_.-]{1,100}\z") ? alias : "(redacted)";
        }

        public static bool TryParseProposal(string json, out int option, out int evidence, out string rationale)
        {
            option = evidence = 0;
            rationale = "";
            if (json == null || json.Length > 512)
                return false;
            json = json.Trim();
            if (!json.StartsWith("{", StringComparison.Ordinal))
                return false;
            int position = 1;
            var seen = new HashSet<string>();
            for (int i = 0; i < 3; i++)
            {
                var match = Field.Match(json, position);
                if (!match.Success || !seen.Add(match.Groups["key"].Value) ||
                    match.Groups["end"].Value != (i == 2 ? "}" : ","))
                    return false;
                string key = match.Groups["key"].Value;
                if (key == "rationale")
                {
                    rationale = match.Groups["text"].Value;
                    if (string.IsNullOrWhiteSpace(rationale))
                        return false;
                }
                else
                {
                    var number = match.Groups["number"];
                    if (!number.Success)
                        return false;
                    int value = number.Value[0] - '0';
                    if (key == "option") option = value;
                    else evidence = value;
                }
                position += match.Length;
            }
            return position == json.Length && option == evidence;
        }

        internal static string FormatPrompt(ReasoningContext context)
        {
            var t = context.Trace;
            var f = CultureInfo.InvariantCulture;
            var prompt = new StringBuilder("Choose one already evaluated resource action for this resident, or option 0 for no change. " +
                "A choice only temporarily boosts its score. Respect needs, outcome and uncertain memories. " +
                "Return JSON with option, evidence (same offered number), and a short English rationale using letters and simple punctuation.\n");
            prompt.AppendLine(string.Format(f, "Resident {0} at tick {1}. Hunger {2:F2}, fatigue {3:F2}, safety {4:F2}. " +
                "Hunger weight {5:F2}, fatigue weight {6:F2}, risk tolerance {7:F2}. Pack food {8}, fuel {9}. " +
                "Goal {10}, chose {11}/{12}, observed {13}, expected {14} actual {15}.",
                t.AgentId, t.Tick, t.NeedAfter.Hunger, t.NeedAfter.Fatigue, t.NeedAfter.PerceivedSafety,
                t.Weights.HungerWeight, t.Weights.FatigueWeight, t.Weights.RiskTolerance, t.InventoryAfter.Food,
                t.InventoryAfter.Fuel, t.GoalAfter.Kind, t.Decision.Action, t.Decision.TargetEntityId,
                t.Outcome, t.ExpectedAmount, t.ActualAmount));
            for (int i = 0; i < context.Options.Count; i++)
            {
                var o = context.Options[i];
                prompt.AppendLine(string.Format(f, "{0}: {1} {2}/{3}@{4}, known units {5:F1}, confidence {6:F2}, supply reliability {7:F2}, score {8:F2}",
                    i + 1, o.Action, o.Evidence.Kind, o.Evidence.EntityId, o.Evidence.LastObservedTick,
                    o.Evidence.LastKnownValue, o.Evidence.Confidence, o.Reliability, o.Score));
            }
            return prompt.ToString();
        }
    }
}
