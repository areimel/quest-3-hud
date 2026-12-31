using System.IO;
using Hud.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Hud.Tests
{
    /// <summary>When a position is too old to be shown as where the phone is.</summary>
    public class PhoneOldFixRuleTests
    {
        private const long Now = 100000000;

        private static long ContractSlowIntervalMs()
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..",
                "packages", "schema", "hud-contract.json"));
            return (long)JObject.Parse(File.ReadAllText(path))["protocol"]["slowLocationIntervalMs"];
        }

        private static PhoneLocation FixedAgo(long ageMs)
        {
            return new PhoneLocation { Lat = 10, Lon = 20, FixUtcMs = Now - ageMs };
        }

        [Test]
        public void SlowInterval_MatchesTheContract()
        {
            Assert.AreEqual(ContractSlowIntervalMs(), PhoneMonitor.SlowLocationIntervalMs);
        }

        [Test]
        public void IsFixOld_KeepsAFixWellPastTheSlowInterval()
        {
            Assert.IsFalse(PhoneMonitor.IsFixOld(FixedAgo(0), Now));
            Assert.IsFalse(PhoneMonitor.IsFixOld(FixedAgo(2 * ContractSlowIntervalMs()), Now));
        }

        [Test]
        public void IsFixOld_RejectsAFixHoursOld()
        {
            Assert.IsTrue(PhoneMonitor.IsFixOld(FixedAgo(3 * 60 * 60 * 1000), Now));
        }
    }
}
