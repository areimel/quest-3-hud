using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hud.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Application = UnityEngine.Application;

namespace Hud.Tests
{
    /// <summary>The link's part of <c>hud-contract.json</c>; the rest is in <see cref="HudContractTests"/>.</summary>
    public class HudContractLinkTests
    {
        static JObject Contract()
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "packages", "schema",
                "hud-contract.json"));
            return JObject.Parse(File.ReadAllText(path));
        }

        static void AssertNumbers(JToken node, params (string Key, double Actual)[] values)
        {
            foreach (var v in values) Assert.AreEqual((double)node[v.Key], v.Actual, 0.000001, v.Key);
        }

        static string[] Strings(JToken array) { return array.Select(x => (string)x).ToArray(); }

        [Test]
        public void AddedByLinkLimitsMatch()
        {
            var values = new (string, double)[]
            {
                ("scanNotesMaxLength", ScanEntry.MaxNotesLength), ("scanMaxTags", ScanEntry.MaxTags),
                ("scanTagMaxLength", ScanEntry.MaxTagLength), ("scanLabelMaxLength", LinkLimits.MaxScanLabelLength),
                ("scanDistanceMaxMetres", LinkLimits.MaxScanDistanceMetres),
                ("timerLabelMaxLength", LinkLimits.MaxTimerLabelLength), ("timerMaxLengthMs", LinkLimits.MaxTimerMs),
                ("placeNameMaxLength", LinkLimits.MaxPlaceNameLength),
                ("deviceNameMaxLength", LinkProtocol.MaxDeviceNameLength), ("maxPcAddresses", LinkProtocol.MaxPcAddresses),
                ("maxPcAddressesInQr", LinkProtocol.MaxPcAddressesInQr),
                ("profileNameWireMaxLength", LinkLimits.MaxProfileNameLength), ("profileMaxGroups", LinkLimits.MaxGroups),
                ("groupMaxWidgets", LinkLimits.MaxGroupWidgets), ("placementMaxOptions", LinkLimits.MaxOptions),
                ("optionKeyMaxLength", LinkLimits.MaxOptionKeyLength),
                ("optionValueMaxLength", LinkLimits.MaxOptionValueLength),
                ("groupIdMaxLength", LinkLimits.MaxGroupIdLength),
                ("sectionNameMaxLength", LinkLimits.MaxSectionNameLength),
                ("widgetIdMaxLength", LinkLimits.MaxWidgetIdLength)
            };
            var added = (JObject)Contract()["addedByLink"];
            Assert.AreEqual(added.Count, values.Length, "every entry is checked");
            AssertNumbers(added, values);
        }

        [Test]
        public void RangesAndNamesMatch()
        {
            JObject limits = (JObject)Contract()["limits"];
            var follow = new (string Key, float Min, float Max)[]
            {
                ("swayStrength", FollowSettings.MinSwayStrength, FollowSettings.MaxSwayStrength),
                ("deadZoneDegrees", FollowSettings.MinDeadZoneDegrees, FollowSettings.MaxDeadZoneDegrees),
                ("pitchDeadZoneDegrees", FollowSettings.MinPitchDeadZoneDegrees, FollowSettings.MaxPitchDeadZoneDegrees),
                ("easeSeconds", FollowSettings.MinEaseSeconds, FollowSettings.MaxEaseSeconds),
                ("distance", FollowSettings.MinDistance, FollowSettings.MaxDistance),
                ("scale", FollowSettings.MinScale, FollowSettings.MaxScale)
            };
            foreach (var range in follow) AssertNumbers(limits["follow"][range.Key], ("min", range.Min), ("max", range.Max));
            AssertNumbers(limits["prefs"]["brightness"], ("min", AppState.MinBrightness), ("max", AppState.MaxBrightness),
                ("default", AppState.DefaultBrightness));
            AssertNumbers(limits["prefs"]["curveRadius"], ("min", VisorSettings.MinCurveRadius),
                ("max", VisorSettings.MaxCurveRadius), ("default", VisorSettings.DefaultCurveRadius));
            AssertNumbers(limits["timer"], ("minLengthMs", TimerEngine.MinLengthMs));
            AssertNumbers(limits["notes"], ("maxNameLength", NotesBook.MaxNameLength));
            Assert.AreEqual((string)limits["notes"]["fallbackListName"], NotesBook.FallbackListName);
        }

        [Test]
        public void ProtocolNumbersMatch()
        {
            var protocol = (JObject)Contract()["protocol"];
            AssertNumbers(protocol,
                ("version", LinkProtocol.Version), ("minVersion", LinkProtocol.MinVersion),
                ("defaultPort", LinkProtocol.DefaultPort), ("nonceBytes", LinkProtocol.NonceBytes),
                ("pairingSecretBytes", LinkProtocol.PairingSecretBytes),
                ("deviceSecretBytes", LinkProtocol.DeviceSecretBytes), ("codeSaltBytes", LinkProtocol.CodeSaltBytes),
                ("httpNonceBytes", LinkProtocol.HttpNonceBytes), ("codeLength", LinkProtocol.CodeLength),
                ("codePbkdf2Iterations", LinkProtocol.CodeIterations),
                ("maxMessageBytesBeforeAuth", LinkProtocol.MaxMessageBytesBeforeAuth),
                ("maxMessageBytes", LinkProtocol.MaxMessageBytes), ("maxDocumentBytes", LinkProtocol.MaxDocumentBytes),
                ("batchTargetBytes", LinkProtocol.BatchTargetBytes),
                ("maxDocumentsPerMessage", LinkProtocol.MaxDocumentsPerMessage),
                ("maxPictureBytes", LinkProtocol.MaxPictureBytes),
                ("maxWantedPictures", LinkProtocol.MaxWantedPictures),
                ("handshakeStepTimeoutMs", LinkProtocol.StepTimeoutMs), ("connectTimeoutMs", LinkClient.OpenTimeoutMs),
                ("pingIntervalMs", LinkProtocol.PingIntervalMs), ("deadAfterMs", LinkProtocol.SilenceTimeoutMs),
                ("ackTimeoutMs", LinkProtocol.AckTimeoutMs), ("clockSamplesOnConnect", LinkClock.Samples),
                ("clockOffsetDeadbandMs", LinkClock.ToleranceMs),
                ("tombstoneLifetimeMs", SyncIndex.TombstoneLifetimeMs), ("maxTombstones", SyncIndex.MaxTombstones),
                ("maxRevisionMs", Revision.MaxTime),
                ("maxFutureSkewMs", Revision.MaxFutureSkewMs));
            Assert.AreEqual((string)protocol["linkPath"], LinkProtocol.LinkPath);
            Assert.AreEqual((string)protocol["codeAlphabet"], LinkProtocol.CodeAlphabet);
            CollectionAssert.AreEqual(protocol["reconnectDelaysMs"].Select(x => (int)x), LinkConnector.ReconnectDelaysMs);
        }

        [Test]
        public void ProtocolNamesAndCodesMatch()
        {
            var protocol = (JObject)Contract()["protocol"];
            Assert.AreEqual((string)protocol["documentIdPattern"], DocumentIds.IdPattern);
            CollectionAssert.AreEqual(Strings(protocol["documentKinds"]), new[]
            {
                DocumentIds.ProfileKind, DocumentIds.NotesKind, DocumentIds.Timer, DocumentIds.Weather,
                DocumentIds.Prefs, DocumentIds.ScanKind
            });
            Assert.AreEqual((string)protocol["deviceIdPattern"], PeerKinds.DeviceIdPattern);
            CollectionAssert.AreEqual(Strings(protocol["peerKinds"]), new[] { PeerKinds.PcWire, PeerKinds.PhoneWire });
            CollectionAssert.AreEqual(Strings(protocol["phoneDocumentKinds"]), PeerKinds.PhoneDocumentKinds);
            var messages = new LinkMessage[]
            {
                new HelloMessage(), new ChallengeMessage(), new AuthMessage(), new WelcomeMessage(), new PingMessage(),
                new PongMessage(), new ManifestMessage(), new DocsMessage(), new DoneMessage(), new RejectMessage(),
                new AckMessage(), new PicturesWantMessage(), new UnpairMessage(), new ErrorMessage(),
                new SensorsSubMessage(), new SensorsDataMessage(), new SensorsAlignMessage()
            };
            CollectionAssert.AreEquivalent(Strings(protocol["messageTypes"]), messages.Select(m => m.Type));
            CollectionAssert.AreEquivalent(Strings(protocol["handshakeModes"]),
                new[] { LinkModes.PairQr, LinkModes.PairCode, LinkModes.Resume });
            CollectionAssert.AreEquivalent(Strings(protocol["errorCodes"]), new[]
            {
                LinkErrors.BadMessage, LinkErrors.VersionUnsupported, LinkErrors.PairingClosed, LinkErrors.CodeLocked,
                LinkErrors.BadProof, LinkErrors.UnknownDevice, LinkErrors.Timeout, LinkErrors.TooLarge,
                LinkErrors.Internal
            });
            CollectionAssert.AreEquivalent(Strings(protocol["rejectCodes"]), new[]
            {
                RejectCodes.Invalid, RejectCodes.Limit, RejectCodes.IdMismatch, RejectCodes.Conflict,
                RejectCodes.UnknownKind, RejectCodes.TooLarge, RejectCodes.StorageFailed
            });
            var close = (JObject)protocol["closeCodes"];
            Assert.AreEqual(9, close.Count);
            AssertNumbers(close,
                ("normal", LinkClose.Normal), ("badMessage", LinkClose.BadMessage), ("authFailed", LinkClose.Refused),
                ("versionUnsupported", LinkClose.VersionUnsupported), ("timeout", LinkClose.Timeout),
                ("replaced", LinkClose.Replaced), ("unpaired", LinkClose.Unpaired), ("tooLarge", LinkClose.TooLarge),
                ("internal", LinkClose.Internal));
        }

        /// <summary>A float limit widened to a double can lie just inside the range it names.</summary>
        [Test]
        public void ValuesExactlyAtALimitAreAccepted()
        {
            JObject prefs = HudDocuments.WritePrefs(new AppState());
            prefs["brightness"] = 0.3;
            prefs["visor"]["curveRadius"] = 0.6;
            Assert.IsTrue(HudDocuments.ReadPrefs(DocumentIds.Prefs, prefs).Ok);
            prefs["brightness"] = 0.29;
            Assert.IsFalse(HudDocuments.ReadPrefs(DocumentIds.Prefs, prefs).Ok);

            JObject profile = HudDocuments.Write(new Profile { Id = "a", Name = "A", ThemeId = "aegis" });
            profile["follow"]["easeSeconds"] = 0.05;
            profile["follow"]["distance"] = 0.6;
            profile["follow"]["scale"] = 1.6;
            Assert.IsTrue(HudDocuments.ReadProfile("profile/a", profile, null, null).Ok);
        }
    }
}
