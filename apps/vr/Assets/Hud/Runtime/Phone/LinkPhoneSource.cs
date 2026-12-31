using System;
using System.Collections.Generic;
using System.Linq;
using Hud.Core;
using Newtonsoft.Json.Linq;

namespace Hud
{
    /// <summary>
    /// The paired phone's readings, taken from its link. What arrives is read at once and only the typed
    /// reading is kept; a message it cannot use is dropped without a log line, as it says where the
    /// wearer is.
    /// </summary>
    public sealed class LinkPhoneSource : IPhoneSource
    {
        const int Capacity = 16;
        const string SlowRate = "slow", LiveRate = "live";

        readonly Func<PhoneLink> find;
        readonly Queue<PhoneMessage> queue = new Queue<PhoneMessage>();
        PhoneLink link;
        int session;
        bool up, disposed;

        /// <param name="find">
        /// Gives the phone's link, or null while there is none: the source is made before the link service.
        /// </param>
        public LinkPhoneSource(Func<PhoneLink> find) { this.find = find; }

        public PhoneLinkState State
        {
            get
            {
                PhoneLink phone = Phone();
                if (phone == null || phone.Name == null) return PhoneLinkState.NotPaired;
                return up ? PhoneLinkState.Connected : PhoneLinkState.Offline;
            }
        }

        public int Session
        {
            get
            {
                Phone();
                return session;
            }
        }

        public bool Subscribe(PhoneWants wants)
        {
            PhoneLink phone = Phone();
            if (phone == null || !up) return false;
            string rate = wants.Slow ? SlowRate : wants.Groups.Contains(PhoneGroups.Location) ? LiveRate : null;
            return phone.SendSensorSub(wants.Groups, rate);
        }

        public bool TryReceive(out PhoneMessage next)
        {
            Phone();
            if (queue.Count == 0)
            {
                next = default(PhoneMessage);
                return false;
            }
            next = queue.Dequeue();
            return true;
        }

        public void Dispose()
        {
            disposed = true;
            up = false;
            queue.Clear();
            if (link == null) return;
            link.Connected -= Opened;
            link.Disconnected -= Closed;
            link.SensorData -= Data;
            link.AlignRequested -= Align;
            link = null;
        }

        /// <summary>The link, listened to from the first time it is there.</summary>
        PhoneLink Phone()
        {
            if (link != null || disposed) return link;
            link = find();
            if (link == null) return null;
            link.Connected += Opened;
            link.Disconnected += Closed;
            link.SensorData += Data;
            link.AlignRequested += Align;
            // Already up: there is no event to wait for.
            if (link.State == LinkStatus.Connected) Opened();
            return link;
        }

        void Opened()
        {
            up = true;
            session++;
        }

        void Closed()
        {
            up = false;
            queue.Clear();
        }

        void Data(JObject message)
        {
            PhoneSnapshot snapshot;
            if (PhoneSensorReader.TryRead(message, out snapshot))
                Add(new PhoneMessage { Data = snapshot, ReceivedMs = link.ReceivedMs });
        }

        void Align(JObject message)
        {
            if (IsTime(message["atMs"])) Add(new PhoneMessage { Align = true, ReceivedMs = link.ReceivedMs });
        }

        /// <summary>A whole number from 0 up; 10.0 counts as one, as it does in JavaScript.</summary>
        static bool IsTime(JToken token)
        {
            object value = (token as JValue)?.Value;
            if (value is long whole) return whole >= 0;
            return value is double real && real >= 0 && real == Math.Floor(real);
        }

        void Add(PhoneMessage message)
        {
            if (queue.Count >= Capacity) queue.Dequeue();
            queue.Enqueue(message);
        }
    }
}
