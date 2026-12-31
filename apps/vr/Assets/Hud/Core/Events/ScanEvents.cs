using System;

namespace Hud.Core
{
    /// <summary>The target lock was taken, moved to another object or dropped, and why.</summary>
    public readonly struct ScanLockChanged : IHudEvent
    {
        // Built once, in the enums' order, so describing allocates nothing.
        private static readonly string[] Changes = LowerNames(typeof(LockChange));
        private static readonly string[] Reasons = LowerNames(typeof(LockReason));

        public readonly LockChange Change;
        public readonly LockReason Reason;
        public readonly int LockId;
        public readonly string Label;
        public readonly float Confidence;
        public readonly float Iou;
        public readonly int Boxes;
        public readonly int SameClass;
        public readonly float Moved;
        public readonly float Resized;
        public readonly long HeldMs;

        public ScanLockChanged(LockStep step, int lockId, string label, float confidence)
        {
            Change = step.Change;
            Reason = step.Reason;
            LockId = lockId;
            Label = label;
            Confidence = confidence;
            Iou = step.BestIou;
            Boxes = step.Boxes;
            SameClass = step.SameClassBoxes;
            Moved = step.MovedBy;
            Resized = step.ResizedBy;
            HeldMs = step.HeldMs;
        }

        public string Name => "scan.lock";

        public void Describe(LogFields into)
        {
            into.Name("change", Changes[(int)Change]);
            into.Name("reason", Reasons[(int)Reason]);
            into.Num("lockId", LockId);
            into.Name("label", Label);
            into.Num("confidence", Confidence);
            into.Num("iou", Iou);
            into.Num("boxes", Boxes);
            into.Num("sameClass", SameClass);
            into.Num("moved", Moved);
            into.Num("resized", Resized);
            into.Num("heldMs", HeldMs);
        }

        private static string[] LowerNames(Type type)
        {
            string[] names = Enum.GetNames(type);
            for (int i = 0; i < names.Length; i++) names[i] = names[i].ToLowerInvariant();
            return names;
        }
    }

    /// <summary>The scan moved from one phase to another.</summary>
    public readonly struct ScanPhaseChanged : IHudEvent
    {
        public readonly string From;
        public readonly string To;
        public readonly int LockId;

        public ScanPhaseChanged(string from, string to, int lockId)
        {
            From = from;
            To = to;
            LockId = lockId;
        }

        public string Name => "scan.phase";

        public void Describe(LogFields into)
        {
            into.Name("from", From);
            into.Name("to", To);
            into.Num("lockId", LockId);
        }
    }

    /// <summary>A scan finished. A distance of -1 means unknown.</summary>
    public readonly struct ScanCompleted : IHudEvent
    {
        public readonly string Label;
        public readonly float Confidence;
        public readonly float Distance;

        public ScanCompleted(string label, float confidence, float distance)
        {
            Label = label;
            Confidence = confidence;
            Distance = distance;
        }

        public string Name => "scan.completed";

        public void Describe(LogFields into)
        {
            into.Name("label", Label);
            into.Num("confidence", Confidence);
            into.Num("distance", Distance);
        }
    }

    /// <summary>A scan was saved, or could not be.</summary>
    public readonly struct ScanSaved : IHudEvent
    {
        public readonly bool Ok;

        public ScanSaved(bool ok)
        {
            Ok = ok;
        }

        public string Name => "scan.saved";

        public void Describe(LogFields into) => into.Flag("ok", Ok);
    }
}
