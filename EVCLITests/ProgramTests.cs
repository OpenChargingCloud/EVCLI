/*
 * Copyright (c) 2014-2026 GraphDefined GmbH <achim.friedland@graphdefined.com>
 * This file is part of EVCLI <https://github.com/OpenChargingCloud/EVCLI>
 *
 * Licensed under the Affero GPL license, Version 3.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *     http://www.gnu.org/licenses/agpl.html
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

#region Usings

using System.Net;
using System.Text.RegularExpressions;

using Newtonsoft.Json.Linq;

using NUnit.Framework;

using cloud.charging.open.protocols.ISO15118.NetworkInterfaces;
using cloud.charging.open.protocols.WWCP.Node.Certificates;
using cloud.charging.open.protocols.WWCP.Node.CommandLine;

#endregion

namespace cloud.charging.open.EV.CLI.Tests
{

    /// <summary>
    /// EVCLI's own switches, duration and number parsing, usage, banner
    /// interface wrapping, and one-line startup outcomes.
    /// </summary>
    public class ProgramTests
    {

        #region Usage & CertificateKinds

        [Test]
        public void UsageExcludesTLSServerIdentityByDefault()
        {

            Assert.That(Program.Usage.CertificateKinds, Does.Not.Contain(CertificateKind.TLSServerIdentity));
            Assert.That(Program.Usage.CertificateKinds, Does.Contain(CertificateKind.V2GRoot));
            Assert.That(Program.Usage.CertificateKinds, Does.Contain(CertificateKind.Vehicle));
            Assert.That(Program.Usage.CertificateKinds, Does.Contain(CertificateKind.Contract));

        }

        [Test]
        public void HelpOutputsWithin80ColumnsAndExitsZero()
        {

            using var output = new StringWriter();
            using var error  = new StringWriter();

            var ok = Program.TryParseCommandLine([ "--help" ], out _, out _, out var exitCode, output, error);

            var flatOutput = Regex.Replace(output.ToString(), @"\s+", " ");

            Assert.Multiple(() => {
                Assert.That(ok, Is.False);
                Assert.That(exitCode, Is.EqualTo(0));
                Assert.That(error.ToString(), Is.Empty);
                Assert.That(flatOutput, Does.Contain("Usage: EVCLI"));
                Assert.That(flatOutput, Does.Contain("clientRoot and tlsIdentity are kept"));
            });

            foreach (var line in Program.Usage.Lines())
                Assert.That(line.Length, Is.LessThanOrEqualTo(NodeUsage.Width), line);

        }

        [Test]
        public void ImportingTLSServerIdentityWithoutHttpsIsRefusedBeforeCreatingEV()
        {

            using var output = new StringWriter();
            using var error  = new StringWriter();

            var ok = Program.TryParseCommandLine(
                         [ "--import-certificate", "tlsServerIdentity=nonexistent.pem" ],
                         out _, out _, out var exitCode, output, error
                     );

            Assert.Multiple(() => {
                Assert.That(ok, Is.False);
                Assert.That(exitCode, Is.EqualTo(2));
                Assert.That(error.ToString(), Does.Contain("tlsServerIdentity"));
                Assert.That(error.ToString(), Does.Contain("--https"));
            });

        }

        #endregion

        #region TryTakeNumber

        [TestCase("60",    60.0)]
        [TestCase("12.5",  12.5)]
        [TestCase("80%",   80.0)]
        [TestCase("0",     0.0)]
        public void TryTakeNumberParsesValidNumbers(String Raw, Double Expected)
        {

            using var error = new StringWriter();
            var index = 0;

            var ok = Program.TryTakeNumber([ "--battery", Raw ], ref index, "--battery", out var value, error);

            Assert.Multiple(() => {
                Assert.That(ok, Is.True);
                Assert.That(value, Is.EqualTo(Expected));
                Assert.That(index, Is.EqualTo(1));
                Assert.That(error.ToString(), Is.Empty);
            });

        }

        [TestCase("NaN")]
        [TestCase("Infinity")]
        [TestCase("-Infinity")]
        [TestCase("abc")]
        [TestCase("")]
        public void TryTakeNumberRejectsNonFiniteOrInvalidValues(String Raw)
        {

            using var error = new StringWriter();
            var index = 0;

            var ok = Program.TryTakeNumber([ "--battery", Raw ], ref index, "--battery", out _, error);

            Assert.Multiple(() => {
                Assert.That(ok, Is.False);
                Assert.That(error.ToString(), Does.Contain("--battery"));
            });

        }

        [Test]
        public void TryTakeNumberRejectsMissingValue()
        {

            using var error = new StringWriter();
            var index = 0;

            var ok = Program.TryTakeNumber([ "--battery" ], ref index, "--battery", out _, error);

            Assert.Multiple(() => {
                Assert.That(ok, Is.False);
                Assert.That(error.ToString(), Does.Contain("--battery"));
            });

        }

        #endregion

        #region TryTakeDuration

        [TestCase("90",       5400)]
        [TestCase("90m",      5400)]
        [TestCase("2h",       7200)]
        [TestCase("45s",        45)]
        [TestCase("1h30m",    5400)]
        [TestCase("1h30m15s", 5415)]
        [TestCase("1.5h",     5400)]
        public void TryTakeDurationParsesValidDurations(String Raw, Double ExpectedSeconds)
        {

            using var error = new StringWriter();
            var index = 0;

            var ok = Program.TryTakeDuration([ "--max-charging-time", Raw ], ref index, "--max-charging-time", out var value, error);

            Assert.Multiple(() => {
                Assert.That(ok, Is.True);
                Assert.That(value.TotalSeconds, Is.EqualTo(ExpectedSeconds).Within(0.001));
                Assert.That(index, Is.EqualTo(1));
                Assert.That(error.ToString(), Is.Empty);
            });

        }

        [TestCase("0")]
        [TestCase("0m")]
        [TestCase("-5m")]
        [TestCase("10x")]
        [TestCase("10m5")]
        [TestCase("999999999999999h")]
        [TestCase("1e300h")]
        [TestCase("abc")]
        [TestCase("")]
        public void TryTakeDurationRejectsInvalidOrOverflowingDurations(String Raw)
        {

            using var error = new StringWriter();
            var index = 0;

            var ok = Program.TryTakeDuration([ "--max-charging-time", Raw ], ref index, "--max-charging-time", out _, error);

            Assert.Multiple(() => {
                Assert.That(ok, Is.False);
                Assert.That(error.ToString(), Does.Contain("--max-charging-time"));
            });

        }

        #endregion

        #region Command Line Parsing & Validation

        [Test]
        public void TryParseCommandLineParsesVehicleAndSessionSwitches()
        {

            using var output = new StringWriter();
            using var error  = new StringWriter();

            var ok = Program.TryParseCommandLine(
                         [
                             "--name", "TestEV",
                             "--vin", "WVWZZZ1KZAW000001",
                             "--battery", "77",
                             "--soc", "20%",
                             "--target-soc", "80%",
                             "--power", "150",
                             "--taper-from", "85",
                             "--interface", "enp0s5",
                             "--no-tls",
                             "--connect", "[::1]:15118",
                             "--protocol", "20",
                             "--mode", "mcs",
                             "--tls-backend", "bc",
                             "--target-energy", "25.5",
                             "--min-soc", "50",
                             "--max-charging-time", "1h30m",
                             "--departure-time", "2h",
                             "--renegotiate",
                             "--stop-on-meter-deviation", "5:200",
                             "--slac-peer", "127.0.0.1:9000",
                             "--t1s-transport", "udp",
                             "--t1s-bus", "239.151.18.1:16118",
                             "--t1s-interface", "eth0",
                             "--t1s-weight", "4",
                             "--slac", "--t1s", "--sdp", "--charge"
                         ],
                         out _, out var vehicle, out var exitCode, output, error
                     );

            Assert.Multiple(() => {
                Assert.That(ok, Is.True, error.ToString());
                Assert.That(exitCode, Is.EqualTo(0));
                Assert.That(vehicle, Is.Not.Null);
                Assert.That(vehicle!.Name, Is.EqualTo("TestEV"));
                Assert.That(vehicle.VIN, Is.EqualTo("WVWZZZ1KZAW000001"));
                Assert.That(vehicle.Battery, Is.EqualTo(77));
                Assert.That(vehicle.SoC, Is.EqualTo(20));
                Assert.That(vehicle.TargetSoC, Is.EqualTo(80));
                Assert.That(vehicle.Power, Is.EqualTo(150));
                Assert.That(vehicle.TaperFrom, Is.EqualTo(85));
                Assert.That(vehicle.InterfaceName, Is.EqualTo("enp0s5"));
                Assert.That(vehicle.NoTLS, Is.True);
                Assert.That(vehicle.Connect, Is.EqualTo("[::1]:15118"));
                Assert.That(vehicle.ProtocolText, Is.EqualTo("20"));
                Assert.That(vehicle.ModeText, Is.EqualTo("mcs"));
                Assert.That(vehicle.TLSBackend, Is.EqualTo("bc"));
                Assert.That(vehicle.TargetEnergy, Is.EqualTo(25.5));
                Assert.That(vehicle.MinimumSoC, Is.EqualTo(50));
                Assert.That(vehicle.MaxTime, Is.EqualTo(TimeSpan.FromMinutes(90)));
                Assert.That(vehicle.Departure, Is.EqualTo(TimeSpan.FromHours(2)));
                Assert.That(vehicle.Renegotiate, Is.True);
                Assert.That(vehicle.MeterDeviation, Is.EqualTo("5:200"));
                Assert.That(vehicle.SLACPeer, Is.EqualTo("127.0.0.1:9000"));
                Assert.That(vehicle.T1STransport, Is.EqualTo("udp"));
                Assert.That(vehicle.T1SBus, Is.EqualTo("239.151.18.1:16118"));
                Assert.That(vehicle.T1SInterface, Is.EqualTo("eth0"));
                Assert.That(vehicle.T1SWeight, Is.EqualTo((Byte) 4));
                Assert.That(vehicle.PairAtStart, Is.True);
                Assert.That(vehicle.AttachAtStart, Is.True);
                Assert.That(vehicle.DiscoverAtStart, Is.True);
                Assert.That(vehicle.ChargeAtStart, Is.True);
                Assert.That(vehicle.Once, Is.False);
            });

        }

        [Test]
        public void OnceWithoutStartActionIsRefused()
        {

            using var output = new StringWriter();
            using var error  = new StringWriter();

            var ok = Program.TryParseCommandLine([ "--once" ], out _, out _, out var exitCode, output, error);

            Assert.Multiple(() => {
                Assert.That(ok, Is.False);
                Assert.That(exitCode, Is.EqualTo(2));
                Assert.That(error.ToString(), Does.Contain("--once"));
            });

        }

        [TestCase("--sdp")]
        [TestCase("--slac")]
        [TestCase("--t1s")]
        [TestCase("--charge")]
        [TestCase("--pause")]
        [TestCase("--pause-resume")]
        public void OnceWithAnyStartActionIsAccepted(String Action)
        {

            using var output = new StringWriter();
            using var error  = new StringWriter();

            var ok = Program.TryParseCommandLine([ Action, "--once" ], out _, out var vehicle, out var exitCode, output, error);

            Assert.Multiple(() => {
                Assert.That(ok, Is.True, error.ToString());
                Assert.That(exitCode, Is.EqualTo(0));
                Assert.That(vehicle!.Once, Is.True);
            });

        }

        [TestCase("paired",    "paired",        true)]
        [TestCase("paired",    "notConfigured", false)]
        [TestCase("attached",  "attached",      true)]
        [TestCase("attached",  "declined",      false)]
        [TestCase("found",     "found",         true)]
        [TestCase("found",     "timeout",       false)]
        [TestCase("completed", "completed",     true)]
        [TestCase("completed", "failed",        false)]
        public void ActionSucceededChecksExpectedOutcome(String Expected, String Actual, Boolean ShouldSucceed)
        {

            var result = new JObject(new JProperty("outcome", Actual));

            Assert.That(Program.ActionSucceeded(Expected, result), Is.EqualTo(ShouldSucceed));

        }

        [Test]
        public void PauseAndPauseResumeTogetherAreRefused()
        {

            using var output = new StringWriter();
            using var error  = new StringWriter();

            var ok = Program.TryParseCommandLine([ "--pause", "--pause-resume" ], out _, out _, out var exitCode, output, error);

            Assert.Multiple(() => {
                Assert.That(ok, Is.False);
                Assert.That(exitCode, Is.EqualTo(2));
                Assert.That(error.ToString(), Does.Contain("--pause"));
                Assert.That(error.ToString(), Does.Contain("--pause-resume"));
            });

        }

        [TestCase("0123456789abcdef")]
        [TestCase("DEADBEEF")]
        public void ResumeAcceptsValidEvenLengthHex(String Hex)
        {

            using var output = new StringWriter();
            using var error  = new StringWriter();

            var ok = Program.TryParseCommandLine([ "--resume", Hex ], out _, out var vehicle, out var exitCode, output, error);

            Assert.Multiple(() => {
                Assert.That(ok, Is.True, error.ToString());
                Assert.That(exitCode, Is.EqualTo(0));
                Assert.That(vehicle!.ResumeFrom, Is.EqualTo(Hex));
                Assert.That(vehicle.ChargeAtStart, Is.True);
            });

        }

        [TestCase("abc")]
        [TestCase("not-hex")]
        [TestCase("0x1234")]
        [TestCase("")]
        public void ResumeRejectsInvalidHexBeforeStartup(String BadHex)
        {

            using var output = new StringWriter();
            using var error  = new StringWriter();

            var ok = Program.TryParseCommandLine([ "--resume", BadHex ], out _, out _, out var exitCode, output, error);

            Assert.Multiple(() => {
                Assert.That(ok, Is.False);
                Assert.That(exitCode, Is.EqualTo(2));
                Assert.That(error.ToString(), Does.Contain("--resume"));
            });

        }

        [TestCase("0")]
        [TestCase("9")]
        [TestCase("abc")]
        public void T1SWeightOutOfRangeIsRefused(String BadWeight)
        {

            using var output = new StringWriter();
            using var error  = new StringWriter();

            var ok = Program.TryParseCommandLine([ "--t1s-weight", BadWeight ], out _, out _, out var exitCode, output, error);

            Assert.Multiple(() => {
                Assert.That(ok, Is.False);
                Assert.That(exitCode, Is.EqualTo(2));
                Assert.That(error.ToString(), Does.Contain("--t1s-weight"));
            });

        }

        [Test]
        public void SystemdUnitRejectsUnknownVehicleSwitch()
        {

            using var output = new StringWriter();
            using var error  = new StringWriter();

            var ok = Program.TryParseCommandLine([ "--systemd-unit", "--battry", "60" ], out _, out _, out var exitCode, output, error);

            Assert.Multiple(() => {
                Assert.That(ok, Is.False);
                Assert.That(exitCode, Is.EqualTo(2));
                Assert.That(error.ToString(), Does.Contain("--battry"));
                Assert.That(output.ToString(), Does.Not.Contain("[Unit]"));
            });

        }

        [Test]
        public void SystemdUnitSucceedsWithValidVehicleSwitchesAndGrantsAFPacket()
        {

            using var output = new StringWriter();
            using var error  = new StringWriter();

            var ok = Program.TryParseCommandLine(
                         [ "--systemd-unit", "--interface", "enp0s5", "--authorize-ssh-key", "root=/etc/evcli/you.pub" ],
                         out _, out _, out var exitCode, output, error
                     );

            Assert.Multiple(() => {
                Assert.That(ok, Is.False);
                Assert.That(exitCode, Is.EqualTo(0));
                Assert.That(error.ToString(), Is.Empty);
                Assert.That(output.ToString(), Does.Contain("[Unit]"));
                Assert.That(output.ToString(), Does.Contain("AF_PACKET"));
                Assert.That(output.ToString(), Does.Contain("CAP_NET_RAW"));
                Assert.That(output.ToString(), Does.Contain("--interface enp0s5"));
            });

        }

        #endregion

        #region DescribeV2GInterface

        private static V2GNetworkInterface Nic(Int32 Index, String Name, Boolean HasIPv4)

            => new (Index,
                    Name,
                    IPAddress.Parse("fe80::1"),
                    [ 0x00, 0x23, 0x05, 0x42, 0x01, (Byte) Index ],
                    HasIPv4);

        [Test]
        public void DescribeV2GInterfaceExplainsChoiceAndStaysWithin80Columns()
        {

            var candidates = new[] {
                Nic(1, "vEthernet (Default Switch)",       HasIPv4: true),
                Nic(2, "vEthernet (Neuer virtueller Switch)", HasIPv4: false),
                Nic(3, "vEthernet (WSL)",                  HasIPv4: true)
            };

            var described     = Program.DescribeV2GInterface(null, candidates);
            var flatDescribed = Regex.Replace(described, @"\s+", " ");

            Assert.That(described,     Does.StartWith("vEthernet (Neuer virtueller Switch)"));
            Assert.That(flatDescribed, Does.Contain("without an IPv4 address"));

            foreach (var line in described.Split('\n'))
                Assert.That(NodeBanner.Column + line.Length, Is.LessThanOrEqualTo(NodeUsage.Width), line);

        }

        [Test]
        public void DescribeV2GInterfaceReturnsConfiguredOrNone()
        {

            Assert.Multiple(() => {
                Assert.That(Program.DescribeV2GInterface("enp0s5", []), Is.EqualTo("enp0s5"));
                Assert.That(Program.DescribeV2GInterface(null, []), Does.Contain("no interface"));
                Assert.That(Program.DescribeV2GInterface(null, [ Nic(1, "enp0s5", false) ]), Is.EqualTo("enp0s5"));
            });

        }

        #endregion

        #region Outcomes

        [Test]
        public void PairOutcomeFormatsAllCases()
        {

            Assert.Multiple(() => {
                Assert.That(
                    Program.PairOutcome(JObject.Parse("""{ "outcome": "paired", "peer": "127.0.0.1:9000", "elapsed_ms": 123.4, "nid": "AABBCC" }""")),
                    Is.EqualTo("paired with 127.0.0.1:9000 in 123 ms, network AABBCC")
                );
                Assert.That(Program.PairOutcome(JObject.Parse("""{ "outcome": "notConfigured" }""")), Does.Contain("--slac-peer"));
                Assert.That(Program.PairOutcome(JObject.Parse("""{ "outcome": "cancelled" }""")), Is.EqualTo("cancelled"));
                Assert.That(Program.PairOutcome(JObject.Parse("""{ "outcome": "failed", "error": "timeout" }""")), Is.EqualTo("timeout"));
            });

        }

        [Test]
        public void AttachOutcomeFormatsSingularAndPluralOpportunities()
        {

            Assert.Multiple(() => {
                Assert.That(
                    Program.AttachOutcome(JObject.Parse("""{ "outcome": "attached", "nodeId": 2, "medium": "udp", "elapsed_ms": 42.1, "weight": 1, "coordinator": "00:11" }""")),
                    Is.EqualTo("on the bus as node 2 over udp in 42 ms, 1 opportunity per cycle, coordinator 00:11")
                );
                Assert.That(
                    Program.AttachOutcome(JObject.Parse("""{ "outcome": "attached", "nodeId": 3, "medium": "afpacket", "elapsed_ms": 15.6, "weight": 3, "coordinator": "00:11" }""")),
                    Is.EqualTo("on the bus as node 3 over afpacket in 16 ms, 3 opportunities per cycle, coordinator 00:11")
                );
                Assert.That(Program.AttachOutcome(JObject.Parse("""{ "outcome": "notConfigured" }""")), Does.Contain("--t1s-transport"));
                Assert.That(Program.AttachOutcome(JObject.Parse("""{ "outcome": "declined", "reason": "no adapter" }""")), Is.EqualTo("no adapter"));
            });

        }

        [Test]
        public void SessionAndBatteryOutcomesFormatExpectedSummary()
        {

            var completed = JObject.Parse("""
                {
                    "outcome": "completed",
                    "protocol": "-20",
                    "mode": "DC",
                    "station": "[::1]:15118",
                    "exchanges": 42,
                    "bytesOnWire": 12345,
                    "authorization": "EIM",
                    "sessionSetup": "new",
                    "elapsed_ms": 2350
                }
                """);

            Assert.Multiple(() => {
                Assert.That(
                    Program.SessionOutcome(completed),
                    Is.EqualTo("ISO 15118-20 DC with [::1]:15118: 42 exchanges, 12345 bytes on the wire (request side), auth EIM, setup new, in 2.4 s")
                );
                Assert.That(
                    Program.SessionOutcome(JObject.Parse("""{ "outcome": "failed", "error": "refused" }""")),
                    Is.EqualTo("refused")
                );
                Assert.That(
                    Program.BatteryOutcome(JObject.Parse("""{ "describe": "Battery: 20 % -> 80 %" }""")),
                    Is.EqualTo("20 % -> 80 %")
                );
                Assert.That(
                    Program.BatteryOutcome(JObject.Parse("""{ "describe": "20 % -> 80 %" }""")),
                    Is.EqualTo("20 % -> 80 %")
                );
            });

        }

        #endregion

    }

}
