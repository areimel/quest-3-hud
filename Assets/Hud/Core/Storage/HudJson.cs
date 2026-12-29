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
        public const string TempSuffix = ".tmp";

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
            string error;
            return TryRead(json, out value, out error);
        }

        /// <param name="error">Why reading failed, for the log; null on success.</param>
        public static bool TryRead<T>(string json, out T value, out string error) where T : class
        {
            value = null;
            error = "The file is empty.";
            if (string.IsNullOrWhiteSpace(json)) return false;
            try { value = JsonConvert.DeserializeObject<T>(json, Settings); }
            catch (JsonException e) { error = e.Message; return false; }
            catch (ArgumentException e) { error = e.Message; return false; }
            if (value == null) return false;
            error = null;
            return true;
        }

        public static bool TryReadFile<T>(string path, out T value) where T : class
        {
            string error;
            return TryReadFile(path, out value, out error);
        }

        /// <summary>
        /// Reads a saved file. If only the temporary file of an interrupted save exists, that is read
        /// instead; a temporary file beside a real one is ignored.
        /// </summary>
        public static bool TryReadFile<T>(string path, out T value, out string error) where T : class
        {
            value = null;
            error = "The file does not exist.";
            try
            {
                string source = File.Exists(path) ? path : path + TempSuffix;
                return File.Exists(source) && TryRead(File.ReadAllText(source), out value, out error);
            }
            catch (IOException e) { error = e.Message; return false; }
            catch (UnauthorizedAccessException e) { error = e.Message; return false; }
        }

        /// <summary>Writes through a temporary file so a crash mid-save cannot corrupt the old copy.</summary>
        public static bool TryWriteFile<T>(string path, T value)
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string tmp = path + TempSuffix;
                using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write))
                using (var writer = new StreamWriter(stream))
                {
                    writer.Write(Write(value));
                    writer.Flush();
                    stream.Flush(true);
                }
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (PlatformNotSupportedException) { return false; }
        }
    }
}
