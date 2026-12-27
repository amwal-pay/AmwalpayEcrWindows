using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using AmwalPay.Ecr.Internal;
using AmwalPay.Ecr.WebService;
using Xunit;

namespace AmwalPay.Ecr.Tests
{
    /// <summary>
    /// <c>receiptTimeout</c>: how long the terminal keeps a result screen up.
    /// Whole seconds, 1 to 60, sent as a JSON number and signed, on Sale, Void,
    /// Refund and Settlement only, checked before anything is sent.
    /// </summary>
    public class EcrReceiptTimeoutTests
    {
        private static readonly EcrConfig Signed = EcrTestConfigs.Lan with { AutoInquireOnFailure = false };
        private static readonly EcrConfig Unsigned = new EcrConfig { AutoInquireOnFailure = false };

        private const string Approved = """{"responseCode":"00","approved":true}""";

        // ── Rules ─────────────────────────────────────────────────────────

        [Fact]
        public void TheLimitsAreOneToSixtyWithFifteenByDefault()
        {
            Assert.Equal(1, EcrReceiptTimeout.MinSeconds);
            Assert.Equal(60, EcrReceiptTimeout.MaxSeconds);
            Assert.Equal(15, EcrReceiptTimeout.DefaultSeconds);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(30)]
        [InlineData(60)]
        public void AValueInRangeIsSentAsIs(int seconds) =>
            Assert.Equal(seconds, EcrReceiptTimeout.Check(seconds));

        [Fact]
        public void NullSendsNothing() => Assert.Null(EcrReceiptTimeout.Check(null));

        [Theory]
        [InlineData(0)]
        [InlineData(-5)]
        [InlineData(61)]
        [InlineData(int.MaxValue)]
        public void AValueOutOfRangeIsRefused(int seconds)
        {
            var error = Assert.Throws<ArgumentOutOfRangeException>(() => EcrReceiptTimeout.Check(seconds));
            Assert.Contains("receiptTimeout", error.Message);
            Assert.Contains("1 to 60", error.Message);
        }

        // ── The message ───────────────────────────────────────────────────

        [Theory]
        [InlineData(EcrTransactionType.Sale)]
        [InlineData(EcrTransactionType.Void)]
        [InlineData(EcrTransactionType.Refund)]
        [InlineData(EcrTransactionType.Settlement)]
        public void EveryResultScreenTypeCarriesItAsANumber(EcrTransactionType type)
        {
            var json = Build(type, 30).Json;

            var value = Assert.IsAssignableFrom<JsonValue>(json["receiptTimeout"]);
            Assert.Equal(JsonValueKind.Number, value.GetValueKind());
            Assert.Equal(30, value.GetValue<int>());
        }

        [Theory]
        [InlineData(EcrTransactionType.Inquiry)]
        [InlineData(EcrTransactionType.CloseReceipt)]
        public void NoOtherTypeCarriesIt(EcrTransactionType type) =>
            Assert.False(Build(type, 30).Json.ContainsKey("receiptTimeout"));

        [Fact]
        public void LeftOutTheKeyIsNotSent() =>
            Assert.False(Build(EcrTransactionType.Sale, null).Json.ContainsKey("receiptTimeout"));

        [Fact]
        public void TheFieldIsSignedAsItsDigits()
        {
            var message = Build(EcrTransactionType.Sale, 30, Signed);

            Assert.Contains("receiptTimeout=30", SecureHash.Compose(message.Json));
            var received = Wire.Obj(EcrJson.Write(message.Json));
            Assert.True(SecureHash.Verify(received, EcrTestConfigs.SecureHashKeyEcrWifi));

            received["receiptTimeout"] = 31;
            Assert.False(SecureHash.Verify(received, EcrTestConfigs.SecureHashKeyEcrWifi));
        }

        // ── The terminal ──────────────────────────────────────────────────

        [Fact]
        public async Task SaleSendsItWithTheCustomFields()
        {
            var channel = FakeChannel.Always(Approved);
            var terminal = new EcrTerminal(channel, "TW1", Unsigned);

            await terminal.SaleAsync(1m, "ORD-1", new[] { new EcrCustomField("Table", "12") }, 30);

            var sent = Wire.Obj(Assert.Single(channel.Requests));
            Assert.Equal(30, sent["receiptTimeout"]!.GetValue<int>());
            Assert.Equal("""{"fields":[{"label":"Table","value":"12"}]}""", sent.Str("customField"));
        }

        [Fact]
        public async Task VoidRefundAndSettlementSendIt()
        {
            var channel = FakeChannel.Always(Approved);
            var terminal = new EcrTerminal(channel, "TW1", Unsigned);

            await terminal.VoidAsync("24", "", "V-1", 5);
            await terminal.RefundAsync(1m, "24", "20261214", "", "R-1", 45);
            await terminal.SettlementAsync("S-1", 60);

            Assert.Equal(new[] { 5, 45, 60 }, channel.Requests.Select(r => Wire.Obj(r)["receiptTimeout"]!.GetValue<int>()));
        }

        [Fact]
        public async Task TheExistingOverloadsSendNothing()
        {
            var channel = FakeChannel.Always(Approved);
            var terminal = new EcrTerminal(channel, "TW1", Unsigned);

            await terminal.SaleAsync(1m, "ORD-1");
            await terminal.VoidAsync("24");
            await terminal.RefundAsync(1m, "24", "20261214");
            await terminal.SettlementAsync();

            Assert.All(channel.Requests, r => Assert.False(Wire.Obj(r).ContainsKey("receiptTimeout")));
        }

        [Fact]
        public async Task AnOutOfRangeValueIsRefusedBeforeAnythingIsSent()
        {
            var channel = FakeChannel.Always(Approved);
            var terminal = new EcrTerminal(channel, "TW1", Unsigned);

            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => terminal.SaleAsync(1m, "ORD-1", null, 61));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => terminal.VoidAsync("24", "", "", 0));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => terminal.SettlementAsync("", -1));

            Assert.Empty(channel.Requests);
        }

        [Fact]
        public async Task AFormatErrorAnswerIsADeclineWithCode30()
        {
            var channel = FakeChannel.Always(
                """{"success":false,"responseCode":"30","message":"receiptTimeout is 61; it must be from 1 to 60 seconds"}""");
            var terminal = new EcrTerminal(channel, "TW1", Unsigned);

            var declined = Assert.IsType<EcrResult.Declined>(await terminal.SaleAsync(1m, "ORD-1", null, 30));

            Assert.Equal("30", declined.ResponseCode);
        }

        [Fact]
        public async Task OpenedSessionPassesItThrough()
        {
            var channel = FakeChannel.Always(Approved);
            var session = new EcrOpenedSession(null!, new EcrTerminal(channel, "TW1", Unsigned), null);

            await session.SaleAsync(1m, "ORD-1", null, 20);
            await session.SettlementAsync("S-1", 10);

            Assert.Equal(new[] { 20, 10 }, channel.Requests.Select(r => Wire.Obj(r)["receiptTimeout"]!.GetValue<int>()));
        }

        // ── Web Service ───────────────────────────────────────────────────

        [Fact]
        public void WebServiceBodiesCarryItAndSignIt()
        {
            var key = EcrTestConfigs.SecureHashKeyWebService;
            var bodies = new[]
            {
                EcrWebServiceRequestJson.Sale(new EcrWebServiceSaleRequest(13593, 742001, "TW1", 1500, "S") { ReceiptTimeout = 30 }, key),
                EcrWebServiceRequestJson.Void(new EcrWebServiceVoidRequest(13593, 742001, "TW1", "24", "V") { ReceiptTimeout = 30 }, key),
                EcrWebServiceRequestJson.Refund(new EcrWebServiceRefundRequest(13593, 742001, "TW1", 1500, "24", "20261214", "R") { ReceiptTimeout = 30 }, key),
                EcrWebServiceRequestJson.Settle(new EcrWebServiceSettleRequest(13593, 742001, "TW1", "T") { ReceiptTimeout = 30 }, key),
            };

            foreach (var json in bodies)
            {
                var received = Wire.Obj(EcrJson.Write(json));
                // Text on Web Service: the Hub's DTO takes a string.
                Assert.Equal(JsonValueKind.String, received["receiptTimeout"]!.GetValueKind());
                Assert.Equal("30", received["receiptTimeout"]!.GetValue<string>());
                Assert.Equal(received.Str(WebServiceSecureHash.Field), WebServiceSecureHash.Sign(received, key));
            }
        }

        [Fact]
        public void WebServiceBodiesWithoutItHaveNoKey()
        {
            Assert.False(EcrWebServiceRequestJson.Sale(new EcrWebServiceSaleRequest(13593, 742001, "TW1", 1500)).ContainsKey("receiptTimeout"));
            Assert.False(EcrWebServiceRequestJson.Settle(new EcrWebServiceSettleRequest(13593, 742001, "TW1")).ContainsKey("receiptTimeout"));
            Assert.False(EcrWebServiceRequestJson.CheckReachability(new EcrWebServiceCheckReachabilityRequest(13593, 742001, "TW1")).ContainsKey("receiptTimeout"));
        }

        [Fact]
        public void WebServiceRequestRefusesAnOutOfRangeValue() =>
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                EcrWebServiceRequestJson.Void(new EcrWebServiceVoidRequest(13593, 742001, "TW1", "24") { ReceiptTimeout = 61 }));

        [Fact]
        public async Task WebServiceTerminalPostsItOnTheSaleBody()
        {
            string? body = null;
            var terminal = new EcrWebServiceTerminal(
                "TW1",
                EcrTestConfigs.WebService,
                EcrLogger.None,
                new HttpClient(new Stub(request =>
                {
                    body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(
                            """{"success":true,"responseCode":"00","data":{"amount":"1.500"}}""",
                            Encoding.UTF8,
                            "application/json"),
                    };
                })));

            await terminal.SaleAsync(1.5m, "ORD-1", null, 25);

            var sent = Wire.Obj(body!);
            Assert.Equal("25", sent["receiptTimeout"]!.GetValue<string>());
            Assert.Equal(
                sent.Str(WebServiceSecureHash.Field),
                WebServiceSecureHash.Sign(sent, EcrTestConfigs.SecureHashKeyWebService));
        }

        private static EcrMessage Build(EcrTransactionType type, int? seconds, EcrConfig? config = null) =>
            EcrMessage.Build(
                type: type,
                config: config ?? new EcrConfig(),
                terminalSerial: "TW1",
                amount: 1m,
                originalStan: "24",
                originalTerminalId: "",
                originalDate: "20261214",
                originalReference: type == EcrTransactionType.CloseReceipt ? "ORD-0" : "",
                receiptTimeout: seconds);

        private sealed class Stub : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

            public Stub(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
                Task.FromResult(_respond(request));
        }
    }
}
