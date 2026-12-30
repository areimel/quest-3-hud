using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hud.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Hud.Tests
{
    /// <summary>The vectors in packages/schema/vectors, which the TypeScript side runs too.</summary>
    public sealed class LinkVectorTests
    {
        const string NotComputed = "TO_BE_COMPUTED";

        static JObject Load(string file)
        {
            string path = Path.Combine(UnityEngine.Application.dataPath, "..", "..", "..", "packages", "schema", "vectors", file);
            Assert.IsTrue(File.Exists(path), "Missing vector file " + path);
            JObject json;
            Assert.IsTrue(LinkMessages.TryParseObject(File.ReadAllText(path), out json), "Unreadable vector file " + file);
            return json;
        }

        static List<JToken> Cases(JObject json, string name)
        {
            var cases = json[name] as JArray;
            Assert.IsNotNull(cases, "No '" + name + "' in the vectors");
            Assert.IsNotEmpty(cases, name);
            return cases.ToList();
        }

        static void AssertValue(JToken testCase, string key, string actual)
        {
            var expected = (string)testCase["expected"][key];
            string where = (string)testCase["name"] + ": " + key;
            Assert.IsNotNull(expected, where + " is missing");
            Assert.AreNotEqual(NotComputed, expected, where + " has not been computed yet");
            Assert.AreEqual(expected, actual, where);
        }

        static byte[] FromHex(string hex)
        {
            return Enumerable.Range(0, hex.Length / 2).Select(i => System.Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray();
        }

        static byte[] Bytes(JToken input, string key) { return FromHex((string)input[key]["hex"]); }

        static LinkTranscript Transcript(JToken input)
        {
            return new LinkTranscript
            {
                ProtocolMin = (int)input["protocolMin"], ProtocolMax = (int)input["protocolMax"],
                Protocol = (int)input["protocol"], Mode = (string)input["mode"],
                DeviceId = (string)input["deviceId"], PcId = (string)input["pcId"],
                HeadsetNonce = Bytes(input, "headsetNonce"), PcNonce = Bytes(input, "pcNonce"),
                CodeSalt = input["codeSalt"] == null ? null : Bytes(input, "codeSalt")
            };
        }

        static byte[] Ikm(JToken input)
        {
            switch ((string)input["mode"])
            {
                case LinkModes.PairQr: return Bytes(input, "pairingSecret");
                case LinkModes.PairCode: return LinkProof.CodeKey((string)input["code"], Bytes(input, "codeSalt"));
                default: return Bytes(input, "deviceSecret");
            }
        }

        [Test]
        public void KnownAnswers()
        {
            foreach (JToken c in Cases(Load("handshake.json"), "knownAnswers"))
            {
                byte[] ikm = FromHex((string)c["ikmHex"]), salt = FromHex((string)c["saltHex"]);
                Assert.AreEqual((string)c["prkHex"], LinkProof.Hex(LinkProof.Hmac(salt, ikm)));
                Assert.AreEqual((string)c["okm32Hex"],
                    LinkProof.Hex(LinkProof.Derive(ikm, salt, FromHex((string)c["infoHex"]))));
            }
        }

        [Test]
        public void Handshakes()
        {
            foreach (JToken c in Cases(Load("handshake.json"), "handshakes"))
            {
                JToken input = c["input"];
                LinkTranscript transcript = Transcript(input);
                byte[] ikm = Ikm(input);
                byte[] bytes = transcript.ToBytes();
                byte[] proofKey = LinkProof.ProofKey(ikm, transcript.HeadsetNonce, transcript.PcNonce);
                byte[] secret = transcript.Mode == LinkModes.Resume
                    ? ikm : LinkProof.DeviceSecret(ikm, transcript.HeadsetNonce, transcript.PcNonce);

                AssertValue(c, "transcriptHex", LinkProof.Hex(bytes));
                AssertValue(c, "ikmHex", LinkProof.Hex(ikm));
                AssertValue(c, "proofKeyHex", LinkProof.Hex(proofKey));
                AssertValue(c, "headsetProof", LinkProof.Base64Url(LinkProof.HeadsetProof(proofKey, bytes)));
                AssertValue(c, "pcProof", LinkProof.Base64Url(LinkProof.PcProof(proofKey, bytes)));
                AssertValue(c, "deviceSecretHex", LinkProof.Hex(secret));
                AssertValue(c, "describerKey", LinkProof.DescriberKey(secret));
                AssertValue(c, "httpKeyHex", LinkProof.Hex(LinkProof.HttpKey(secret)));
            }
        }

        [Test]
        public void ProofsThatMustFail()
        {
            JObject vectors = Load("handshake.json");
            foreach (JToken c in Cases(vectors, "mustFail"))
            {
                JToken input = Cases(vectors, "handshakes").Single(h => (string)h["name"] == (string)c["useCase"])["input"];
                var changed = (JObject)input.DeepClone();
                var changes = c["verifierChanges"] as JObject;
                if (changes != null)
                    foreach (var change in changes)
                        if (change.Key == "pcNonceHex") changed["pcNonce"]["hex"] = change.Value;
                        else
                        {
                            Assert.IsNotNull(changed[change.Key], "Unknown change " + change.Key);
                            changed[change.Key] = change.Value;
                        }

                byte[] ikm = Ikm(input);
                LinkTranscript prover = Transcript(input), verifier = Transcript(changed);
                byte[] proverKey = LinkProof.ProofKey(ikm, prover.HeadsetNonce, prover.PcNonce);
                byte[] verifierKey = LinkProof.ProofKey(ikm, verifier.HeadsetNonce, verifier.PcNonce);
                byte[] presented = (string)c["presentAsHeadsetProof"] == "pcProof"
                    ? LinkProof.PcProof(proverKey, prover.ToBytes())
                    : LinkProof.HeadsetProof(proverKey, prover.ToBytes());

                Assert.IsFalse(LinkProof.FixedTimeEquals(presented,
                    LinkProof.HeadsetProof(verifierKey, verifier.ToBytes())), (string)c["name"]);
            }
        }

        [Test]
        public void HttpRequests()
        {
            foreach (JToken c in Cases(Load("handshake.json"), "httpRequests"))
            {
                JToken input = c["input"];
                byte[] body = FromHex((string)input["bodyHex"]);
                byte[] message = LinkProof.HttpMessage((string)input["method"], (string)input["path"],
                    (string)input["deviceId"], (long)input["timeMs"], Bytes(input, "nonce"), body);

                AssertValue(c, "bodySha256Hex", LinkProof.Hex(LinkProof.Sha256(body)));
                AssertValue(c, "messageHex", LinkProof.Hex(message));
                AssertValue(c, "signature",
                    LinkProof.Base64Url(LinkProof.Hmac(FromHex((string)input["httpKeyHex"]), message)));
            }
        }

        [Test]
        public void TypedCodes()
        {
            foreach (JToken c in Cases(Load("handshake.json"), "codeNormalisation"))
                Assert.AreEqual((string)c["expected"], PairingPayload.NormaliseCode((string)c["typed"]), (string)c["typed"]);
        }

        [Test]
        public void PairingUris()
        {
            foreach (JToken c in Cases(Load("handshake.json"), "pairingUris"))
            {
                string name = (string)c["name"];
                JToken expected = c["expected"];
                PairingPayload payload;
                PairingParse result = PairingPayload.TryParseUri((string)c["uri"], out payload);
                if (!(bool)expected["ok"])
                {
                    var reasons = new Dictionary<string, PairingParse>
                    {
                        { "not-pairing", PairingParse.NotPairing },
                        { "version-unsupported", PairingParse.VersionUnsupported },
                        { "invalid", PairingParse.Invalid }
                    };
                    Assert.AreEqual(reasons[(string)expected["reason"]], result, name);
                    continue;
                }
                Assert.AreEqual(PairingParse.Ok, result, name);
                JToken value = expected["value"];
                CollectionAssert.AreEqual(value["addresses"].Select(a => (string)a), payload.Addresses, name);
                Assert.AreEqual((int)value["port"], payload.Port, name);
                Assert.AreEqual((string)value["pcId"], payload.PcId, name);
                Assert.AreEqual((string)value["pcName"], payload.PcName, name);
                Assert.AreEqual((string)value["secretHex"], LinkProof.Hex(payload.Secret), name);
            }
        }

        // ---- revisions.json

        static Revision Rev(JToken token)
        {
            return token.Type == JTokenType.Null ? null : new Revision((long)token["t"], (string)token["d"]);
        }

        static SyncIndex Index(JToken manifest)
        {
            var index = new SyncIndex();
            foreach (var pair in (JObject)manifest) index.Accept(pair.Key, Rev(pair.Value), false, "");
            return index;
        }

        static Dictionary<string, Revision> Manifest(JToken manifest)
        {
            return ((JObject)manifest).Properties().ToDictionary(p => p.Name, p => Rev(p.Value));
        }

        [Test]
        public void Comparisons()
        {
            foreach (JToken c in Cases(Load("revisions.json"), "compare"))
            {
                string name = (string)c["name"];
                Revision incoming = Rev(c["incoming"]["rev"]);
                Revision local = null;
                var index = new SyncIndex();
                if (c["local"].Type != JTokenType.Null)
                {
                    local = Rev(c["local"]["rev"]);
                    index.Accept("timer", local, (bool)c["local"]["deleted"], "");
                }
                var winner = (string)c["winner"];
                Assert.AreEqual(winner == "incoming", index.ShouldApply("timer", incoming, incoming.T), name);
                Assert.AreEqual(winner == "same", Revision.Compare(local, incoming) == 0, name);
                Assert.AreEqual(winner == "local", Revision.Compare(local, incoming) > 0, name);
            }
        }

        [Test]
        public void NextRevisions()
        {
            foreach (JToken c in Cases(Load("revisions.json"), "next"))
                Assert.AreEqual(Rev(c["expected"]),
                    Revision.Next(Rev(c["previous"]), (long)c["nowMs"], (string)c["device"]), (string)c["name"]);
        }

        [Test]
        public void Sequences()
        {
            foreach (JToken c in Cases(Load("revisions.json"), "sequences"))
            {
                Revision winner = new[] { "A", "B", "C" }.Select(key => Rev(c[key])).Max();
                Assert.AreEqual(Rev(c[(string)c["expectedWinner"]]), winner, (string)c["name"]);
            }
        }

        [Test]
        public void ManifestDifferences()
        {
            foreach (JToken c in Cases(Load("revisions.json"), "manifestDiff"))
            {
                CollectionAssert.AreEqual(c["iSend"].Select(id => (string)id),
                    Index(c["mine"]).Missing(Manifest(c["theirs"])), (string)c["name"]);
                CollectionAssert.AreEqual(c["theySend"].Select(id => (string)id),
                    Index(c["theirs"]).Missing(Manifest(c["mine"])), (string)c["name"]);
            }
        }

        [Test]
        public void FutureRevisions()
        {
            var decisions = new Dictionary<string, IncomingDecision>
            {
                { "apply", IncomingDecision.Apply },
                { "ignore", IncomingDecision.Ignore },
                { "invalid", IncomingDecision.Invalid }
            };
            foreach (JToken c in Cases(Load("revisions.json"), "skew"))
            {
                var index = new SyncIndex();
                if (c["local"].Type != JTokenType.Null)
                    index.Accept("notes/bench", Rev(c["local"]["rev"]), (bool)c["local"]["deleted"], "");
                Assert.AreEqual(decisions[(string)c["expected"]],
                    index.Classify("notes/bench", Rev(c["incoming"]["rev"]), (long)c["nowMs"]), (string)c["name"]);
            }
        }

        [Test]
        public void RepairedRevisions()
        {
            foreach (JToken c in Cases(Load("revisions.json"), "repair"))
                Assert.AreEqual(Rev(c["expected"]), Revision.Repaired(Rev(c["mine"]), Rev(c["theirs"]),
                    (long)c["nowMs"], (string)c["device"]), (string)c["name"]);
        }

        [Test]
        public void TombstoneExpiry()
        {
            foreach (JToken c in Cases(Load("revisions.json"), "tombstoneExpiry"))
                Assert.AreEqual((string)c["expected"] == "drop",
                    SyncIndex.TombstoneExpired((long)c["t"], (long)c["nowMs"]), (string)c["name"]);
        }
    }
}
