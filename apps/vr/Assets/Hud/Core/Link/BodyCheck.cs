using System;
using Newtonsoft.Json.Linq;

namespace Hud.Core
{
    /// <summary>
    /// Field by field checks of an arriving body (protocol 5.2). The first fault is kept, except that
    /// <c>invalid</c> replaces <c>limit</c>. Every method returns something usable after a fault.
    /// </summary>
    sealed class BodyCheck
    {
        const double MaxInteger = 9007199254740991d;

        public string Code { get; private set; }
        public string Message { get; private set; }

        public void Invalid(string path, string problem = "missing, wrong type or out of range")
        {
            if (Code == RejectCodes.Invalid) return;
            Code = RejectCodes.Invalid;
            Message = path + ": " + problem;
        }

        public void TooLong(string path, int max) { Limit(path, "longer than " + max); }

        public void TooMany(string path, int max) { Limit(path, "more than " + max); }

        /// <summary>Only when nothing else is wrong with the body.</summary>
        public void Mismatched()
        {
            if (Code != null) return;
            Code = RejectCodes.IdMismatch;
            Message = "id: differs from the document id";
        }

        void Limit(string path, string problem)
        {
            if (Code != null) return;
            Code = RejectCodes.Limit;
            Message = path + ": " + problem;
        }

        /// <summary>A property that is null counts as absent.</summary>
        public static JToken Get(JObject json, string name)
        {
            JToken token = json[name];
            return token == null || token.Type == JTokenType.Null ? null : token;
        }

        public string Text(JObject json, string name, string path, int max, int min = 0, char[] breaks = null)
        {
            return TextOf(Get(json, name), path, max, min, breaks);
        }

        public string TextOf(JToken token, string path, int max, int min = 0, char[] breaks = null)
        {
            if (token == null || token.Type != JTokenType.String) { Invalid(path); return ""; }
            var text = (string)token;
            if (text.Length < min) Invalid(path, "too short");
            else if (text.Length > max) TooLong(path, max);
            else if (breaks != null && text.IndexOfAny(breaks) >= 0) Invalid(path, "holds a line break");
            return text;
        }

        public string SafeId(JObject json, string name, string path)
        {
            string id = Text(json, name, path, int.MaxValue);
            if (!ProfileStore.IsSafeId(id)) Invalid(path, "not a usable id");
            return id;
        }

        public bool Bool(JObject json, string name, string path)
        {
            JToken token = Get(json, name);
            if (token != null && token.Type == JTokenType.Boolean) return (bool)token;
            Invalid(path);
            return false;
        }

        public double Number(JObject json, string name, string path, double min, double max)
        {
            var value = Get(json, name) as JValue;
            if (value != null && (value.Type == JTokenType.Integer || value.Type == JTokenType.Float))
            {
                double number = double.NaN;
                if (value.Value is long whole) number = whole;
                else if (value.Value is double real) number = real;
                if (number >= min && number <= max) return number;    // false for NaN
            }
            Invalid(path);
            return min > 0 ? min : 0;
        }

        /// <summary>A whole number; <c>10.0</c> counts as one, as it does in JavaScript.</summary>
        public long Integer(JObject json, string name, string path, long min, long max)
        {
            double number = Number(json, name, path, min, Math.Min(max, MaxInteger));
            if (number != Math.Floor(number)) Invalid(path, "not a whole number");
            return (long)number;
        }

        public T Choice<T>(JObject json, string name, string path) where T : struct
        {
            string text = Text(json, name, path, int.MaxValue);
            if (Array.IndexOf(Enum.GetNames(typeof(T)), text) < 0)
            {
                Invalid(path, "unknown value");
                return default(T);
            }
            return (T)Enum.Parse(typeof(T), text);
        }

        public JObject Child(JToken token, string path)
        {
            if (token is JObject child) return child;
            Invalid(path);
            return new JObject();
        }

        public JObject Child(JObject json, string name, string path) { return Child(Get(json, name), path); }

        public JArray List(JObject json, string name, string path, int max)
        {
            var array = Get(json, name) as JArray;
            if (array == null) { Invalid(path); return new JArray(); }
            if (array.Count > max)
            {
                TooMany(path, max);
                return new JArray();
            }
            return array;
        }
    }
}
