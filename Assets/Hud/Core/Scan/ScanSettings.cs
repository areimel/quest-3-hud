using Newtonsoft.Json;

namespace Hud.Core
{
    /// <summary>The optional description server, saved with the rest of <see cref="AppState"/>.</summary>
    public sealed class ScanSettings
    {
        public const string DefaultModel = "default";

        public bool ServerEnabled { get; set; }
        public string ServerUrl { get; set; } = "";
        public string Model { get; set; } = DefaultModel;

        /// <summary>True when the server is switched on and its address can be used.</summary>
        [JsonIgnore]
        public bool IsConfigured
        {
            get { return ServerEnabled && DescriberApi.Endpoint(ServerUrl) != null; }
        }

        public void Normalise()
        {
            ServerUrl = (ServerUrl ?? "").Trim();
            Model = (Model ?? "").Trim();
            if (Model.Length == 0) Model = DefaultModel;
        }
    }

    /// <summary>Kept in its own file, never in state.json.</summary>
    public sealed class ScanSecrets
    {
        public string ApiKey { get; set; } = "";
        /// <summary>The server (scheme, host and port) the key was typed for. It is sent nowhere else.</summary>
        public string Origin { get; set; } = "";
    }
}
