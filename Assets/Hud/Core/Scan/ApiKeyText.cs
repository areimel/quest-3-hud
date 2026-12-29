using System;
using System.Text;

namespace Hud.Core
{
    /// <summary>Tidies a typed API key and hides it again for display.</summary>
    public static class ApiKeyText
    {
        private const string Prefix = "Bearer ";
        private const int ShownLength = 4;
        private const int MinLengthToShow = 12;
        private const string Hidden = "****";

        /// <summary>The bare key, holding only characters that are safe in an HTTP header.</summary>
        public static string Clean(string typed)
        {
            var text = (typed ?? "").Trim();
            if (text.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) text = text.Substring(Prefix.Length);

            var key = new StringBuilder(text.Length);
            foreach (var c in text)
            {
                if (c > ' ' && c <= '~') key.Append(c);
            }
            return key.ToString();
        }

        /// <summary>Stars, with the last four characters only when the key is long enough to spare them.</summary>
        public static string Mask(string key)
        {
            if (string.IsNullOrEmpty(key)) return "";
            return key.Length < MinLengthToShow ? Hidden : Hidden + key.Substring(key.Length - ShownLength);
        }
    }
}
