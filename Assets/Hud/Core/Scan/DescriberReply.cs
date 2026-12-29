using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Hud.Core
{
    /// <summary>
    /// Turns a description server's status and body into a result or a sentence for the wearer.
    /// </summary>
    public static class DescriberReply
    {
        public const string BadKey = "The server refused the API key.";
        public const string NotFound = "The server has no such address or model.";
        public const string Moved = "The server redirected. Check the address.";
        public const string NotAModelServer = "That address is not a model server.";

        private const string Connected = "Connected.";
        private const string ModelFound = "Connected. Model found.";
        private const string ModelMissing = "Connected, but that model is not listed.";

        /// <summary>Reads the reply to a description request; on failure the description is null.</summary>
        public static bool Read(long status, string body, out ScanDescription description, out string error)
        {
            if (IsSuccess(status)) return DescriberApi.TryParseResponse(body, out description, out error);

            description = null;
            error = Failure(status, body);
            return false;
        }

        /// <summary>Reads the reply to a connection test. Never throws.</summary>
        public static bool ReadModels(long status, string body, string model, out string message)
        {
            if (!IsSuccess(status))
            {
                message = Failure(status, body);
                return false;
            }

            var models = ModelList(body);
            if (models == null)
            {
                message = NotAModelServer;
                return false;
            }

            if (string.IsNullOrEmpty(model) || model == ScanSettings.DefaultModel)
            {
                message = Connected;
                return true;
            }

            foreach (var item in models)
            {
                var entry = item as JObject;
                var id = entry == null ? null : entry["id"] as JValue;
                if (id != null && string.Equals(id.Value as string, model, StringComparison.Ordinal))
                {
                    message = ModelFound;
                    return true;
                }
            }

            message = ModelMissing;
            return false;
        }

        private static bool IsSuccess(long status)
        {
            return status >= 200 && status <= 299;
        }

        private static string Failure(long status, string body)
        {
            if (status == 401 || status == 403) return BadKey;
            if (status >= 300 && status <= 399) return Moved;

            string reason;
            if (DescriberApi.TryParseError(body, out reason)) return reason;

            return status == 404 ? NotFound : "Server error " + status + ".";
        }

        // The "data" array of a model list, or null when the body is not one.
        private static JArray ModelList(string body)
        {
            if (string.IsNullOrWhiteSpace(body)) return null;
            try
            {
                return JObject.Parse(body)["data"] as JArray;
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }
}
