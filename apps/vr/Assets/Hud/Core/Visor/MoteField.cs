using System;

namespace Hud.Core
{
    /// <summary>A speck on the glass, as seen from the eye. Angles and size are in degrees.</summary>
    public struct Mote
    {
        public float Yaw, Pitch, Size;
        /// <summary>0 (unseen) to 1.</summary>
        public float Alpha;
        /// <summary>Changes when a slot is given a new speck.</summary>
        public int Serial;
    }

    /// <summary>
    /// The drifting motes and event sparks on the visor glass. They live in the ring between the clear
    /// centre of the view and the helmet's opening, and the same seed gives the same motion.
    /// </summary>
    public sealed class MoteField
    {
        public const int MaxMotes = 24, MaxSparks = 16;

        /// <summary>The clear ellipse in the middle of the view: half extents and centre pitch.</summary>
        public const float InnerYaw = 28f, InnerPitch = 24f, CentrePitch = -10f;
        /// <summary>How far the glass reaches.</summary>
        public const float OuterYaw = 58f, TopPitch = 45f, BottomPitch = -62f;

        /// <summary>Degrees a second.</summary>
        public const float MaxDrift = 1.2f, MaxSparkSpeed = 8f;
        public const float SparkSeconds = 0.8f;
        /// <summary>The longest step taken at once, so that a headset waking from sleep does not jump.</summary>
        public const float MaxStep = 0.1f;

        const float MinDrift = 0.25f, MinSparkSpeed = 3f, MinSparkSeconds = 0.35f;
        const float MinLife = 6f, MaxLife = 14f, MoteFadeSeconds = 1.5f, SparkRiseSeconds = 0.05f;
        /// <summary>Widths over which a mote fades out before the clear centre and the outer edge.</summary>
        const float InnerFade = 0.2f, OuterFadeDegrees = 3f;
        const double OuterRoundness = 6.0;

        struct Particle
        {
            public float Yaw, Pitch, YawSpeed, PitchSpeed, Age, Life, Size, Strength;
            public int Serial;
        }

        readonly Random random;
        readonly Particle[] motes = new Particle[MaxMotes];
        readonly Particle[] sparks = new Particle[MaxSparks];
        int serial;

        public MoteField(int seed) { random = new Random(seed); }

        public int Count { get; private set; }
        public int SparkCount { get; private set; }

        public void SetCount(int count)
        {
            count = Math.Max(0, Math.Min(MaxMotes, count));
            for (int i = Count; i < count; i++) motes[i] = NewMote();
            Count = count;
        }

        public Mote GetMote(int index)
        {
            if (index < 0 || index >= Count) throw new ArgumentOutOfRangeException(nameof(index));
            var p = motes[index];
            float life = Math.Min(p.Age, p.Life - p.Age) / MoteFadeSeconds;
            float inner = (Radius(p.Yaw, p.Pitch) - 1f) / InnerFade;
            float outer = Math.Min(OuterYaw - Math.Abs(p.Yaw), Math.Min(TopPitch - p.Pitch, p.Pitch - BottomPitch))
                / OuterFadeDegrees;
            return Seen(p, p.Strength * Unit(life) * Unit(inner) * Unit(outer));
        }

        public Mote GetSpark(int index)
        {
            if (index < 0 || index >= SparkCount) throw new ArgumentOutOfRangeException(nameof(index));
            var p = sparks[index];
            float left = 1f - Unit(p.Age / p.Life);
            return Seen(p, p.Strength * Unit(p.Age / SparkRiseSeconds) * left * left);
        }

        /// <summary>A brief burst from one place near the left or right rim.</summary>
        public void Spark(float strength)
        {
            strength = Unit(strength);
            if (!(strength > 0f)) return;

            float side = random.NextDouble() < 0.5 ? 0f : (float)Math.PI;
            float yaw, pitch;
            RingPoint(side + Range(-0.6f, 0.6f), Range(0.3f, 0.55f), out yaw, out pitch);

            int burst = 4 + (int)Math.Round(8f * strength);
            for (int i = 0; i < burst && SparkCount < MaxSparks; i++)
            {
                float heading = Range(0f, 2f * (float)Math.PI), speed = Range(MinSparkSpeed, MaxSparkSpeed);
                sparks[SparkCount++] = new Particle
                {
                    Yaw = yaw,
                    Pitch = pitch,
                    YawSpeed = speed * (float)Math.Cos(heading),
                    PitchSpeed = speed * (float)Math.Sin(heading),
                    Life = Range(MinSparkSeconds, SparkSeconds),
                    Size = Range(0.18f, 0.32f),
                    Strength = 0.4f + 0.6f * strength,
                    Serial = ++serial,
                };
            }
        }

        public void Step(float dt)
        {
            if (!(dt > 0f)) return;    // NaN too
            dt = Math.Min(dt, MaxStep);

            for (int i = 0; i < Count; i++)
            {
                Move(ref motes[i], dt);
                var p = motes[i];
                // A mote has faded to nothing by the time it gets here, so replacing it is unseen.
                if (p.Age >= p.Life || Radius(p.Yaw, p.Pitch) <= 1f || Math.Abs(p.Yaw) >= OuterYaw
                    || p.Pitch >= TopPitch || p.Pitch <= BottomPitch)
                    motes[i] = NewMote();
            }

            int kept = 0;
            for (int i = 0; i < SparkCount; i++)
            {
                var p = sparks[i];
                Move(ref p, dt);
                if (p.Age < p.Life && Radius(p.Yaw, p.Pitch) > 1f) sparks[kept++] = p;
            }
            SparkCount = kept;
        }

        /// <summary>
        /// A point of the glass ring. <paramref name="angle"/> goes round it in radians, 0 to the right;
        /// <paramref name="r"/> runs from the edge of the clear centre (0) to the outer edge (1).
        /// </summary>
        public static void RingPoint(float angle, float r, out float yaw, out float pitch)
        {
            double cos = Math.Cos(angle), sin = Math.Sin(angle);
            // The outer edge is a rounded rectangle, a little taller above the centre than below.
            double power = 2.0 / OuterRoundness;
            double outerYaw = OuterYaw * Math.Sign(cos) * Math.Pow(Math.Abs(cos), power);
            double half = sin >= 0 ? TopPitch - CentrePitch : CentrePitch - BottomPitch;
            double outerPitch = half * Math.Sign(sin) * Math.Pow(Math.Abs(sin), power);

            yaw = (float)(InnerYaw * cos + (outerYaw - InnerYaw * cos) * r);
            pitch = (float)(CentrePitch + InnerPitch * sin + (outerPitch - InnerPitch * sin) * r);
        }

        /// <summary>1 on the edge of the clear centre, less inside it.</summary>
        public static float Radius(float yaw, float pitch)
        {
            float x = yaw / InnerYaw, y = (pitch - CentrePitch) / InnerPitch;
            return (float)Math.Sqrt(x * x + y * y);
        }

        Particle NewMote()
        {
            float yaw, pitch;
            RingPoint(Range(0f, 2f * (float)Math.PI), Range(0.05f, 0.7f), out yaw, out pitch);
            float heading = Range(0f, 2f * (float)Math.PI), speed = Range(MinDrift, MaxDrift);
            return new Particle
            {
                Yaw = yaw,
                Pitch = pitch,
                YawSpeed = speed * (float)Math.Cos(heading),
                PitchSpeed = speed * (float)Math.Sin(heading),
                Life = Range(MinLife, MaxLife),
                Size = Range(0.15f, 0.4f),
                Strength = Range(0.5f, 1f),
                Serial = ++serial,
            };
        }

        static void Move(ref Particle p, float dt)
        {
            p.Yaw += p.YawSpeed * dt;
            p.Pitch += p.PitchSpeed * dt;
            p.Age += dt;
        }

        static Mote Seen(Particle p, float alpha)
        {
            return new Mote { Yaw = p.Yaw, Pitch = p.Pitch, Size = p.Size, Alpha = Unit(alpha), Serial = p.Serial };
        }

        float Range(float min, float max) { return min + (max - min) * (float)random.NextDouble(); }

        static float Unit(float value) { return value > 0f ? Math.Min(value, 1f) : 0f; }
    }
}
