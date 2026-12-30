using System.Globalization;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace Hud.Core
{
    /// <summary>Makes the text of the wire in one pass.</summary>
    public static class LinkWire
    {
        /// <summary>The settings of <see cref="HudJson"/> that shape what is written, without the indenting.</summary>
        static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            Formatting = Formatting.None,
            NullValueHandling = NullValueHandling.Ignore,
            ContractResolver = new DefaultContractResolver
            {
                NamingStrategy = new CamelCaseNamingStrategy { ProcessDictionaryKeys = false }
            },
            Converters = { new StringEnumConverter() }
        };

        public static string Text(LinkMessage message)
        {
            var text = new StringWriter(new StringBuilder(256), CultureInfo.InvariantCulture);
            using (var writer = new WireWriter(text))
                JsonSerializer.CreateDefault(Settings).Serialize(writer, message);
            return text.ToString();
        }

        /// <summary>The UTF-8 size a document body has inside a message, found without building its text.</summary>
        public static int BodyBytes(JObject body)
        {
            var counter = new Utf8Counter();
            using (var writer = new WireWriter(counter))
                body.WriteTo(writer);
            return counter.Bytes;
        }

        /// <summary>
        /// Writes a float with the digits of the double nearest to its short form (10000000.0, not 1E+07),
        /// which is how floats have always gone over the wire.
        /// </summary>
        sealed class WireWriter : JsonTextWriter
        {
            public WireWriter(TextWriter text) : base(text) { }

            public override void WriteValue(float value)
            {
                string shortest = value.ToString("R", CultureInfo.InvariantCulture);
                base.WriteValue(double.Parse(shortest, NumberStyles.Float, CultureInfo.InvariantCulture));
            }

            public override void WriteValue(float? value)
            {
                if (value.HasValue) WriteValue(value.Value);
                else WriteNull();
            }
        }

        /// <summary>Counts the UTF-8 bytes of what is written and keeps none of it.</summary>
        sealed class Utf8Counter : TextWriter
        {
            bool afterHighSurrogate;

            public int Bytes { get; private set; }

            public override Encoding Encoding { get { return Encoding.UTF8; } }

            public override void Write(char value)
            {
                // A pair is 4 bytes; half a pair on its own becomes the 3-byte replacement character.
                if (afterHighSurrogate && char.IsLowSurrogate(value)) Bytes += 1;
                else Bytes += value < 0x80 ? 1 : value < 0x800 ? 2 : 3;
                afterHighSurrogate = char.IsHighSurrogate(value);
            }

            public override void Write(char[] buffer, int index, int count)
            {
                for (int i = 0; i < count; i++) Write(buffer[index + i]);
            }

            public override void Write(string value)
            {
                if (value == null) return;
                foreach (char c in value) Write(c);
            }
        }
    }
}
