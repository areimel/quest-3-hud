using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Hud.Core
{
    /// <summary>
    /// URLs, request body and response parsing for an OpenAI-compatible description server.
    /// Does no network access itself.
    /// </summary>
    public static class DescriberApi
    {
        private const int MaxTokens = 400;
        private const double Temperature = 0.2;
        private const int MaxReasonLength = 100;

        private const string Instruction =
            "You identify the main object in a photo for a heads-up display. "
            + "Reply only with JSON holding name, category, summary and details. "
            + "Use plain, factual language. The summary is at most two sentences. "
            + "Details are up to four short lines of practical facts, such as material, "
            + "typical use, safety or care. If you are unsure, say so.";

        /// <summary>The chat completions URL, or null when the address is empty or unusable.</summary>
        public static string Endpoint(string serverUrl)
        {
            var root = BaseUrl(serverUrl);
            return root == null ? null : root + "/v1/chat/completions";
        }

        /// <summary>The model list URL, for a connection test; null like <see cref="Endpoint"/>.</summary>
        public static string ModelsUrl(string serverUrl)
        {
            var root = BaseUrl(serverUrl);
            return root == null ? null : root + "/v1/models";
        }

        public static string BuildRequest(string model, string jpegBase64, string detectorLabel)
        {
            var name = (model ?? "").Trim();
            var label = (detectorLabel ?? "").Trim();
            var question = "Identify the main object in this photo.";
            if (label.Length > 0)
            {
                question += " The on-device detector guessed \"" + label
                    + "\". Treat that as a hint which may be wrong.";
            }

            var image = new JObject
            {
                ["type"] = "image_url",
                ["image_url"] = new JObject { ["url"] = "data:image/jpeg;base64," + (jpegBase64 ?? "") }
            };
            var text = new JObject { ["type"] = "text", ["text"] = question };

            var body = new JObject
            {
                ["model"] = name.Length > 0 ? name : ScanSettings.DefaultModel,
                ["messages"] = new JArray
                {
                    new JObject { ["role"] = "system", ["content"] = Instruction },
                    new JObject { ["role"] = "user", ["content"] = new JArray { image, text } }
                },
                ["response_format"] = new JObject
                {
                    ["type"] = "json_schema",
                    ["json_schema"] = new JObject
                    {
                        ["name"] = "scan_description",
                        ["strict"] = true,
                        ["schema"] = Schema()
                    }
                },
                ["max_tokens"] = MaxTokens,
                ["temperature"] = Temperature,
                ["stream"] = false
            };
            return body.ToString(Formatting.None);
        }

        /// <summary>
        /// Reads a chat completions response. Never throws; on failure the description is null and
        /// error is a short reason fit to show the wearer.
        /// </summary>
        public static bool TryParseResponse(string body, out ScanDescription description, out string error)
        {
            description = null;
            error = null;
            if (string.IsNullOrWhiteSpace(body)) return Fail("Empty response", out error);

            try
            {
                var root = JObject.Parse(body);
                string reason;
                if (TryReadError(root, out reason)) return Fail(reason, out error);

                var choices = root["choices"] as JArray;
                var choice = choices != null && choices.Count > 0 ? choices[0] as JObject : null;
                var message = choice == null ? null : choice["message"] as JObject;
                if (message == null) return Fail("No reply in response", out error);

                var cutOff = Scalar(choice["finish_reason"]) == "length";
                var parsed = ReadDescription(ContentText(message["content"]));
                if (parsed != null) parsed.Normalise();
                if (parsed == null || parsed.IsEmpty)
                {
                    return Fail(cutOff ? "Reply was cut off" : "No description in the reply", out error);
                }

                description = parsed;
                return true;
            }
            catch (Exception)
            {
                return Fail("Unreadable response", out error);
            }
        }

        /// <summary>True when the body is a server's error report; reason is then short and readable.</summary>
        public static bool TryParseError(string body, out string reason)
        {
            reason = null;
            if (string.IsNullOrWhiteSpace(body)) return false;
            try
            {
                return TryReadError(JObject.Parse(body), out reason);
            }
            catch (Exception)
            {
                return false;
            }
        }

        public const string BadAddress = "That address cannot be used.";

        /// <summary>Scheme, host and port of a usable address ("http://192.168.1.20:8888"), or null.</summary>
        public static string Origin(string serverUrl)
        {
            var root = BaseUrl(serverUrl);
            Uri uri;
            if (root == null || !Uri.TryCreate(root, UriKind.Absolute, out uri)) return null;
            return (uri.Scheme + "://" + uri.Host + ":" + uri.Port).ToLowerInvariant();
        }

        /// <summary>Why an address cannot be used, as a sentence for the wearer, or null when it can.</summary>
        public static string AddressProblem(string serverUrl)
        {
            bool needsHttps;
            return BaseUrl(serverUrl, out needsHttps) != null ? null : needsHttps ? LocalNetwork.NeedsHttps : BadAddress;
        }

        /// <summary>True when requests to this address travel over https.</summary>
        public static bool IsEncrypted(string serverUrl)
        {
            var root = BaseUrl(serverUrl);
            return root != null && root.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        }

        private static string BaseUrl(string serverUrl)
        {
            bool needsHttps;
            return BaseUrl(serverUrl, out needsHttps);
        }

        // The server root, without any trailing "/v1" or "/v1/chat/completions". Plain http is
        // accepted only for a host on the wearer's own network: it carries the picture and the key.
        private static string BaseUrl(string serverUrl, out bool needsHttps)
        {
            needsHttps = false;
            var text = (serverUrl ?? "").Trim();
            if (text.Length == 0 || Regex.IsMatch(text, @"\s|\\")) return null;
            if (text.IndexOf("://", StringComparison.Ordinal) < 0) text = "http://" + text;

            Uri uri;
            if (!Uri.TryCreate(text, UriKind.Absolute, out uri)) return null;
            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return null;
            if (uri.Host.Length == 0 || uri.UserInfo.Length > 0) return null;
            if (uri.Query.Length > 0 || uri.Fragment.Length > 0) return null;
            if (uri.Scheme == Uri.UriSchemeHttp && !LocalNetwork.IsLocalHost(uri.Host))
            {
                needsHttps = true;
                return null;
            }

            var root = uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
            root = Without(root, "/chat/completions");
            return Without(root, "/v1");
        }

        private static string Without(string url, string suffix)
        {
            return url.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
                ? url.Substring(0, url.Length - suffix.Length).TrimEnd('/')
                : url;
        }

        private static JObject Schema()
        {
            var text = new JObject { ["type"] = "string" };
            return new JObject
            {
                ["type"] = "object",
                ["properties"] = new JObject
                {
                    ["name"] = text,
                    ["category"] = text.DeepClone(),
                    ["summary"] = text.DeepClone(),
                    ["details"] = new JObject { ["type"] = "array", ["items"] = text.DeepClone() }
                },
                ["required"] = new JArray("name", "category", "summary", "details"),
                ["additionalProperties"] = false
            };
        }

        // Covers {"error":{"message":..}}, {"error":".."} and FastAPI's {"detail":..}.
        private static bool TryReadError(JObject root, out string reason)
        {
            reason = null;
            var token = root["error"];
            if (token == null || token.Type == JTokenType.Null) token = root["detail"];
            if (token == null || token.Type == JTokenType.Null) return false;

            var list = token as JArray;
            if (list != null) token = list.Count > 0 ? list[0] : null;

            var nested = token as JObject;
            if (nested != null) token = nested["message"] ?? nested["msg"];

            var text = Regex.Replace(Scalar(token), @"\s+", " ").Trim();
            if (text.Length == 0) text = "Server error";
            reason = text.Length > MaxReasonLength
                ? text.Substring(0, MaxReasonLength - 3).TrimEnd() + "..."
                : text;
            return true;
        }

        // Content is either a string or an array of parts, some of which carry text.
        private static string ContentText(JToken content)
        {
            var parts = content as JArray;
            if (parts == null) return Scalar(content);

            var text = "";
            foreach (var item in parts)
            {
                var part = item as JObject;
                if (part != null) text += Scalar(part["text"]);
            }
            return text;
        }

        // Models wrap JSON in code fences, chatter or a reasoning block; keep only the object.
        private static ScanDescription ReadDescription(string content)
        {
            var thought = content.LastIndexOf("</think>", StringComparison.OrdinalIgnoreCase);
            if (thought >= 0) content = content.Substring(thought + "</think>".Length);

            var start = content.IndexOf('{');
            var end = content.LastIndexOf('}');
            if (start < 0 || end <= start) return null;

            JObject json;
            try { json = JObject.Parse(content.Substring(start, end - start + 1)); }
            catch (JsonException) { return null; }

            var details = new List<string>();
            var token = Field(json, "details");
            var list = token as JArray;
            if (list != null)
            {
                foreach (var item in list) AddLine(details, item);
            }
            else
            {
                AddLine(details, token);
            }

            return new ScanDescription
            {
                Name = Scalar(Field(json, "name")),
                Category = Scalar(Field(json, "category")),
                Summary = Scalar(Field(json, "summary")),
                Details = details
            };
        }

        private static void AddLine(List<string> lines, JToken token)
        {
            var line = Scalar(token).Trim();
            if (line.Length > 0) lines.Add(line);
        }

        private static JToken Field(JObject json, string name)
        {
            return json.GetValue(name, StringComparison.OrdinalIgnoreCase);
        }

        // The text of a plain value; "" for null, objects and arrays.
        private static string Scalar(JToken token)
        {
            var value = token as JValue;
            if (value == null || value.Value == null) return "";
            return Convert.ToString(value.Value, System.Globalization.CultureInfo.InvariantCulture);
        }

        private static bool Fail(string message, out string error)
        {
            error = message;
            return false;
        }
    }
}
