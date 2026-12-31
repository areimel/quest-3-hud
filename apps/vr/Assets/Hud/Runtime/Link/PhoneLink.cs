using System;
using System.Collections.Generic;
using Hud.Core;
using Newtonsoft.Json.Linq;

namespace Hud
{
    /// <summary>
    /// The phone's peer, with the way to its sensors (protocol section 12). The messages are passed on
    /// unchecked, and never logged: they hold where the wearer is.
    /// </summary>
    public sealed class PhoneLink : LinkPeer
    {
        bool subscribed;    // this link's latest subscription asks for something

        internal PhoneLink(LinkConnection connection, LinkSync sync) : base(PeerKind.Phone, connection, sync) { }

        /// <summary>When the message of the event being raised came in (UTC ms).</summary>
        public long ReceivedMs { get; private set; }

        /// <summary>A whole <c>sensors.data</c> message, while something is subscribed. Do not change it.</summary>
        public event Action<JObject> SensorData;

        /// <summary>A whole <c>sensors.align</c> message, subscribed or not. Do not change it.</summary>
        public event Action<JObject> AlignRequested;

        /// <summary>
        /// Replaces the earlier subscription; an empty list stops the feed. Every new link starts
        /// unsubscribed.
        /// </summary>
        /// <param name="locationRate">"live", "slow", or null to leave it out, which means "live".</param>
        /// <returns>False when the link is not up: send again on <see cref="LinkPeer.Connected"/>.</returns>
        public bool SendSensorSub(IReadOnlyList<string> groups, string locationRate = null)
        {
            if (!IsLinked) return false;
            var message = new SensorsSubMessage { Groups = new List<string>(groups), LocationRate = locationRate };
            if (!Send(message)) return false;
            subscribed = message.Groups.Count > 0;
            return true;
        }

        protected override void LinkReset() { subscribed = false; }

        protected override bool Handle(LinkMessage message)
        {
            ReceivedMs = message.ReceivedMs;
            switch (message)
            {
                case SensorsDataMessage data:
                    if (subscribed) SensorData?.Invoke(data.Body);
                    return true;
                case SensorsAlignMessage align:
                    AlignRequested?.Invoke(align.Body);
                    return true;
                default:
                    return false;
            }
        }
    }
}
