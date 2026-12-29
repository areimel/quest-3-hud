using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Serialization;

namespace Hud.Core
{
    /// <summary>The one JSON configuration used for themes, profiles and saved state.</summary>
    public static class HudJson
    {
        static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            Formatting = Formatting.Indented,
            NullValueHandling = NullValueHandling.Ignore,
            MissingMemberHandling = MissingMemberHandling.Ignore,
            ObjectCreationHandling = ObjectCreationHandling.Replace,
            ContractResolver = new DefaultContractResolver
            {
                NamingStrategy = new CamelCaseNamingStrategy { ProcessDictionaryKeys = false }
            },
            Converters = { new StringEnumConverter() }
        };

        public static string Write<T>(T value) { return JsonConvert.SerializeObject(value, Settings); }

        public static bool TryRead<T>(string json, out T value) where T : class
        {
            value = null;
            if (string.IsNullOrWhiteSpace(json)) return false;
            try { value = JsonConvert.DeserializeObject<T>(json, Settings); }
            catch (JsonException) { return false; }
            catch (ArgumentException) { return false; }
            return value != null;
        }

        public static bool TryReadFile<T>(string path, out T value) where T : class
        {
            value = null;
            try { return File.Exists(path) && TryRead(File.ReadAllText(path), out value); }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        /// <summary>Writes through a temporary file so a crash mid-save cannot corrupt the old copy.</summary>
        public static bool TryWriteFile<T>(string path, T value)
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, Write(value));
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
    }
}
