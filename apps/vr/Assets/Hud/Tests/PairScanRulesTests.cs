using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class PairScanRulesTests
    {
        const string Valid =
            "q3hud://pair?v=1&a=192.168.1.20&p=47800&i=pc_ffeeddccbbaa9988&s=AAECAwQFBgcICQoLDA0ODw";
        const string PhoneCode = "q3hud://pair?v=1&k=phone&a=192.168.1.30&p=47801"
            + "&i=ph_ffeeddccbbaa9988&s=AAECAwQFBgcICQoLDA0ODw";
        const string Other = "https://example.com/";

        [Test]
        public void DecodesAtMostFourTimesASecond()
        {
            var rules = new PairScanRules();
            Assert.IsTrue(rules.MayDecode(1000));
            rules.DecodeStarted(1000);

            Assert.IsFalse(rules.MayDecode(1000 + PairScanRules.DecodeIntervalMs - 1));
            Assert.IsTrue(rules.MayDecode(1000 + PairScanRules.DecodeIntervalMs));
        }

        [Test]
        public void AClockSteppedBackDoesNotHoldDecodingUp()
        {
            var rules = new PairScanRules();
            rules.DecodeStarted(100000);

            Assert.IsTrue(rules.MayDecode(1000));
        }

        [TestCase(null, PairCodeKind.Ignore)]
        [TestCase("", PairCodeKind.Ignore)]
        [TestCase(Valid, PairCodeKind.Pair)]
        [TestCase(Other, PairCodeKind.NotHudCode)]
        [TestCase("q3hud://pair", PairCodeKind.NotHudCode)]
        [TestCase("q3hud://pair?v=9", PairCodeKind.OtherVersion)]
        public void ClassifiesADecodedText(string text, PairCodeKind expected)
        {
            Assert.AreEqual(expected, new PairScanRules().Classify(text, 1000));
        }

        [Test]
        public void ATurnedDownCodeIsIgnoredForAWhile()
        {
            var rules = new PairScanRules();
            Assert.AreEqual(PairCodeKind.NotHudCode, rules.Classify(Other, 1000));

            Assert.AreEqual(PairCodeKind.Ignore, rules.Classify(Other, 1000 + PairScanRules.IgnoreMs - 1));
            Assert.AreEqual(PairCodeKind.NotHudCode, rules.Classify(Other, 1000 + PairScanRules.IgnoreMs));
        }

        [TestCase(PeerKind.Pc, Valid)]
        [TestCase(PeerKind.Phone, PhoneCode)]
        public void ACodeOfTheWantedKindPairs(PeerKind expected, string code)
        {
            Assert.AreEqual(PairCodeKind.Pair, new PairScanRules(expected).Classify(code, 1000));
        }

        [TestCase(PeerKind.Pc, PhoneCode)]
        [TestCase(PeerKind.Phone, Valid)]
        public void ACodeOfTheOtherKindIsReportedOnceThenIgnoredForAWhile(PeerKind expected, string code)
        {
            var rules = new PairScanRules(expected);
            Assert.AreEqual(PairCodeKind.WrongPeer, rules.Classify(code, 1000));

            Assert.AreEqual(PairCodeKind.Ignore, rules.Classify(code, 1000 + PairScanRules.IgnoreMs - 1));
            Assert.AreEqual(PairCodeKind.WrongPeer, rules.Classify(code, 1000 + PairScanRules.IgnoreMs));
        }

        [Test]
        public void AFailedCodeIsIgnoredButAnotherIsNot()
        {
            var rules = new PairScanRules();
            rules.Reject(Valid, 1000);

            Assert.AreEqual(PairCodeKind.Ignore, rules.Classify(Valid, 2000));
            Assert.AreEqual(PairCodeKind.NotHudCode, rules.Classify(Other, 2000));
        }
    }
}
