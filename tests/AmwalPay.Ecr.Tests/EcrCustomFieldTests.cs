using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using AmwalPay.Ecr.Internal;
using AmwalPay.Ecr.WebService;
using Xunit;

namespace AmwalPay.Ecr.Tests
{
    /// <summary>
    /// A sale's custom fields: sent as <c>customField</c>, a JSON string holding a
    /// JSON object, an optional <c>printAt</c> for all the fields and then
    /// <c>fields</c>, <c>label</c> / <c>value</c> objects in list order, signed like any other field, checked before anything is
    /// sent, and only ever on a sale.
    /// </summary>
    public class EcrCustomFieldTests
    {
        private static readonly EcrConfig Signed = EcrTestConfigs.Lan with { AutoInquireOnFailure = false };
        private static readonly EcrConfig Unsigned = new EcrConfig { AutoInquireOnFailure = false };

        private static readonly IReadOnlyList<EcrCustomField> TableAndWaiter = new[]
        {
            new EcrCustomField("Table", "12"),
            new EcrCustomField("Waiter", "Ali"),
        };

        // ── Encoding ──────────────────────────────────────────────────────

        [Fact]
        public void NoFieldsLeavesTheKeyOut()
        {
            Assert.Null(EcrCustomFields.Encode(null));
            Assert.Null(EcrCustomFields.Encode(Array.Empty<EcrCustomField>()));
        }

        [Fact]
        public void FieldsAreACompactArrayInListOrder()
        {
            var fields = new[]
            {
                new EcrCustomField("Zeta", "1"),
                new EcrCustomField("Alpha", "2"),
                new EcrCustomField("Mid", "3"),
            };

            Assert.Equal(
                """{"fields":[{"label":"Zeta","value":"1"},{"label":"Alpha","value":"2"},{"label":"Mid","value":"3"}]}""",
                EcrCustomFields.Encode(fields));
        }

        [Theory]
        [InlineData(EcrPrintAt.CardScreen, 1)]
        [InlineData(EcrPrintAt.Receipt, 2)]
        [InlineData(EcrPrintAt.Both, 3)]
        public void PrintAtComesFirstAsAnIntegerForAllTheFields(EcrPrintAt printAt, int number)
        {
            var text = EcrCustomFields.Encode(
                new[] { new EcrCustomField("Table", "12"), new EcrCustomField("Branch", "Muscat") },
                printAt)!;

            Assert.Equal(
                "{\"printAt\":" + number + ""","fields":[{"label":"Table","value":"12"},{"label":"Branch","value":"Muscat"}]}""",
                text);
            var parsed = Assert.IsType<JsonObject>(JsonNode.Parse(text));
            Assert.Equal(new[] { "printAt", "fields" }, parsed.Select(e => e.Key).ToArray());
            var value = Assert.IsAssignableFrom<JsonValue>(parsed["printAt"]);
            Assert.True(value.TryGetValue<int>(out var read));
            Assert.Equal(number, read);
            Assert.Equal(new[] { "label", "value" }, parsed["fields"]![0]!.AsObject().Select(e => e.Key).ToArray());
        }

        [Fact]
        public void NoPrintAtLeavesTheKeyOut()
        {
            Assert.Equal(
                """{"fields":[{"label":"Table","value":"12"}]}""",
                EcrCustomFields.Encode(new[] { new EcrCustomField("Table", "12") }, null));
        }

        [Fact]
        public void PrintAtWithoutFieldsSendsNothing()
        {
            Assert.Null(EcrCustomFields.Encode(null, EcrPrintAt.Both));
            Assert.Null(EcrCustomFields.Encode(Array.Empty<EcrCustomField>(), EcrPrintAt.Receipt));
        }

        [Fact]
        public void ThePrintAtNumbersAreTheContract()
        {
            Assert.Equal(1, (int)EcrPrintAt.CardScreen);
            Assert.Equal(2, (int)EcrPrintAt.Receipt);
            Assert.Equal(3, (int)EcrPrintAt.Both);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(4)]
        [InlineData(7)]
        [InlineData(-1)]
        public void AnUndefinedPrintAtIsRefused(int printAt)
        {
            var error = Assert.Throws<ArgumentException>(() =>
                EcrCustomFields.Encode(new[] { new EcrCustomField("A", "1") }, (EcrPrintAt)printAt));
            Assert.StartsWith("printAt:", error.Message);
            // Refused even with no fields: the value is the caller's mistake either way.
            Assert.Throws<ArgumentException>(() => EcrCustomFields.Encode(null, (EcrPrintAt)printAt));
        }

        [Fact]
        public void QuotesAndBackslashesAreEscapedAndNonAsciiIsKept()
        {
            var fields = new[]
            {
                new EcrCustomField("Note", "say \"hi\" \\ ok"),
                new EcrCustomField("الطاولة", "١٢ <b>"),
            };

            var text = EcrCustomFields.Encode(fields)!;

            Assert.Equal(
                "{\"fields\":[{\"label\":\"Note\",\"value\":\"say \\\"hi\\\" \\\\ ok\"},{\"label\":\"الطاولة\",\"value\":\"١٢ <b>\"}]}",
                text);
            var parsed = Assert.IsType<JsonArray>(JsonNode.Parse(text)!["fields"]);
            Assert.Equal(new[] { "Note", "الطاولة" }, parsed.Select(e => e!["label"]!.GetValue<string>()).ToArray());
            Assert.Equal("say \"hi\" \\ ok", parsed[0]!["value"]!.GetValue<string>());
        }

        [Fact]
        public void TheLabelIsTrimmedAndTheValueIsSentAsGiven()
        {
            var text = EcrCustomFields.Encode(new[] { new EcrCustomField("  Table ", " 12 ") });

            Assert.Equal("""{"fields":[{"label":"Table","value":" 12 "}]}""", text);
        }

        [Fact]
        public void AnEmptyValueIsAllowed()
        {
            Assert.Equal("""{"fields":[{"label":"Gift","value":""}]}""", EcrCustomFields.Encode(new[] { new EcrCustomField("Gift", "") }));
        }

        // ── Validation ────────────────────────────────────────────────────

        [Fact]
        public void TenFieldsAreAcceptedAndElevenAreNot()
        {
            var ten = Enumerable.Range(1, EcrCustomField.MaxFields).Select(i => new EcrCustomField("L" + i, "v")).ToArray();
            var eleven = ten.Concat(new[] { new EcrCustomField("L11", "v") }).ToArray();

            Assert.NotNull(EcrCustomFields.Encode(ten));
            var error = Assert.Throws<ArgumentException>(() => EcrCustomFields.Encode(eleven));
            Assert.StartsWith("customFields: at most 10 fields", error.Message);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public void ALabelThatIsEmptyAfterTrimmingIsRefused(string label)
        {
            var error = Assert.Throws<ArgumentException>(() =>
                EcrCustomFields.Encode(new[] { new EcrCustomField("A", "1"), new EcrCustomField(label, "2") }));
            Assert.StartsWith("customFields[1].label:", error.Message);
        }

        [Fact]
        public void ALabelIsAtMost50Characters()
        {
            Assert.NotNull(EcrCustomFields.Encode(new[] { new EcrCustomField(new string('L', 50), "v") }));
            // Counted after trimming.
            Assert.NotNull(EcrCustomFields.Encode(new[] { new EcrCustomField(" " + new string('L', 50) + " ", "v") }));

            var error = Assert.Throws<ArgumentException>(() =>
                EcrCustomFields.Encode(new[] { new EcrCustomField("A", "1"), new EcrCustomField("B", "2"), new EcrCustomField(new string('L', 51), "v") }));
            Assert.StartsWith("customFields[2].label: at most 50 characters", error.Message);
        }

        [Fact]
        public void AValueIsAtMost250Characters()
        {
            Assert.NotNull(EcrCustomFields.Encode(new[] { new EcrCustomField("L", new string('v', 250)) }));

            var error = Assert.Throws<ArgumentException>(() =>
                EcrCustomFields.Encode(new[] { new EcrCustomField("L", new string('v', 251)) }));
            Assert.StartsWith("customFields[0].value: at most 250 characters", error.Message);
        }

        [Fact]
        public void LengthsCountUtf16CodeUnits()
        {
            // An emoji is two code units: 25 of them fill a 50-unit label.
            var emoji = "\U0001F600";
            Assert.NotNull(EcrCustomFields.Encode(new[] { new EcrCustomField(string.Concat(Enumerable.Repeat(emoji, 25)), "v") }));
            Assert.Throws<ArgumentException>(() =>
                EcrCustomFields.Encode(new[] { new EcrCustomField(string.Concat(Enumerable.Repeat(emoji, 26)), "v") }));
        }

        [Theory]
        [InlineData("A&B", "v", "label")]
        [InlineData("A=B", "v", "label")]
        [InlineData("A\tB", "v", "label")]
        [InlineData("A\u007FB", "v", "label")]
        [InlineData("L", "a&b", "value")]
        [InlineData("L", "a=b", "value")]
        [InlineData("L", "line\nbreak", "value")]
        [InlineData("L", "nul\u0000", "value")]
        [InlineData("L", "del\u007F", "value")]
        public void AmpersandEqualsAndControlCharactersAreRefused(string label, string value, string part)
        {
            var error = Assert.Throws<ArgumentException>(() =>
                EcrCustomFields.Encode(new[] { new EcrCustomField(label, value) }));
            Assert.StartsWith($"customFields[0].{part}:", error.Message);
        }

        [Fact]
        public void LabelsMayRepeat()
        {
            Assert.Equal(
                """{"printAt":3,"fields":[{"label":"Item","value":"1"},{"label":"Item","value":"2"}]}""",
                EcrCustomFields.Encode(
                    new[] { new EcrCustomField("Item", "1"), new EcrCustomField(" Item ", "2") },
                    EcrPrintAt.Both));
        }

        [Fact]
        public void ANullEntryIsRefused()
        {
            var error = Assert.Throws<ArgumentException>(() =>
                EcrCustomFields.Encode(new EcrCustomField[] { new EcrCustomField("A", "1"), null! }));
            Assert.StartsWith("customFields[1]:", error.Message);
        }

        // ── Wi-Fi / USB cable message ─────────────────────────────────────

        [Fact]
        public void ASaleWithoutFieldsHasNoCustomFieldKey()
        {
            Assert.False(Build(EcrTransactionType.Sale, null).Json.ContainsKey("customField"));
            Assert.False(Build(EcrTransactionType.Sale, Array.Empty<EcrCustomField>()).Json.ContainsKey("customField"));
        }

        [Fact]
        public void ASaleCarriesTheFieldsAsAString()
        {
            var json = Build(EcrTransactionType.Sale, TableAndWaiter).Json;

            var value = Assert.IsAssignableFrom<JsonValue>(json["customField"]);
            Assert.True(value.TryGetValue<string>(out var text));
            Assert.Equal("""{"fields":[{"label":"Table","value":"12"},{"label":"Waiter","value":"Ali"}]}""", text);
        }

        [Fact]
        public void TheFieldIsSignedAndTheSignatureSurvivesTheWire()
        {
            var message = Build(EcrTransactionType.Sale, TableAndWaiter, Signed);

            Assert.Contains(
                "customField={\"fields\":[{\"label\":\"Table\",\"value\":\"12\"},{\"label\":\"Waiter\",\"value\":\"Ali\"}]}",
                SecureHash.Compose(message.Json));
            var received = Wire.Obj(EcrJson.Write(message.Json));
            Assert.Equal("""{"fields":[{"label":"Table","value":"12"},{"label":"Waiter","value":"Ali"}]}""", received.Str("customField"));
            Assert.True(SecureHash.Verify(received, EcrTestConfigs.SecureHashKeyEcrWifi));

            received["customField"] = """{"fields":[{"label":"Table","value":"13"},{"label":"Waiter","value":"Ali"}]}""";
            Assert.False(SecureHash.Verify(received, EcrTestConfigs.SecureHashKeyEcrWifi));
        }

        [Fact]
        public void TheEscapedFieldStillVerifiesAfterTheWire()
        {
            var fields = new[] { new EcrCustomField("Note", "say \"hi\" \\ تمت") };
            var message = Build(EcrTransactionType.Sale, fields, Signed, EcrPrintAt.Both);

            var received = Wire.Obj(EcrJson.Write(message.Json));

            Assert.True(SecureHash.Verify(received, EcrTestConfigs.SecureHashKeyEcrWifi));
            var customField = JsonNode.Parse(received.Str("customField"))!;
            Assert.Equal("say \"hi\" \\ تمت", customField["fields"]![0]!["value"]!.GetValue<string>());
            Assert.Equal(3, customField["printAt"]!.GetValue<int>());
        }

        [Theory]
        [InlineData(EcrTransactionType.Void)]
        [InlineData(EcrTransactionType.Refund)]
        [InlineData(EcrTransactionType.Inquiry)]
        [InlineData(EcrTransactionType.Settlement)]
        public void NoOtherTypeCarriesIt(EcrTransactionType type)
        {
            var json = EcrMessage.Build(
                type: type,
                config: new EcrConfig(),
                terminalSerial: "TW1",
                amount: 1m,
                originalStan: "24",
                originalTerminalId: "",
                originalDate: "20260806",
                customFields: TableAndWaiter).Json;

            Assert.False(json.ContainsKey("customField"));
        }

        [Fact]
        public async Task TerminalSaleSendsTheFieldsInOrder()
        {
            var channel = FakeChannel.Always("""{"responseCode":"00","approved":true}""");
            var terminal = new EcrTerminal(channel, "TW1", Unsigned);

            await terminal.SaleAsync(1.234m, "ORD-1", TableAndWaiter);

            var sent = Wire.Obj(Assert.Single(channel.Requests));
            Assert.Equal("SALE", sent.Str("messageType"));
            Assert.Equal("""{"fields":[{"label":"Table","value":"12"},{"label":"Waiter","value":"Ali"}]}""", sent.Str("customField"));
        }

        [Fact]
        public async Task TheExistingSaleOverloadSendsNoField()
        {
            var channel = FakeChannel.Always("""{"responseCode":"00","approved":true}""");
            var terminal = new EcrTerminal(channel, "TW1", Unsigned);

            await terminal.SaleAsync(1.234m, "ORD-1", CancellationToken.None);

            Assert.False(Wire.Obj(Assert.Single(channel.Requests)).ContainsKey("customField"));
        }

        [Fact]
        public async Task AnInvalidFieldIsRefusedBeforeAnythingIsSent()
        {
            var channel = FakeChannel.Always("""{"responseCode":"00","approved":true}""");
            var terminal = new EcrTerminal(channel, "TW1", Unsigned);

            await Assert.ThrowsAsync<ArgumentException>(() =>
                terminal.SaleAsync(1m, "ORD-1", new[] { new EcrCustomField("A=B", "1") }));

            Assert.Empty(channel.Requests);
        }

        [Fact]
        public async Task AnUndefinedPrintAtIsRefusedBeforeAnythingIsSent()
        {
            var channel = FakeChannel.Always("""{"responseCode":"00","approved":true}""");
            var terminal = new EcrTerminal(channel, "TW1", Unsigned);

            await Assert.ThrowsAsync<ArgumentException>(() =>
                terminal.SaleAsync(1m, "ORD-1", new[] { new EcrCustomField("Table", "12") }, (EcrPrintAt)7, receiptTimeout: null));

            Assert.Empty(channel.Requests);
        }

        [Fact]
        public async Task AFormatErrorAnswerIsADeclineWithCode30()
        {
            var channel = FakeChannel.Always(
                """{"success":false,"responseCode":"30","message":"customField is not valid JSON","errorList":["customField: customField is not valid JSON"]}""");
            var terminal = new EcrTerminal(channel, "TW1", Unsigned);

            var declined = Assert.IsType<EcrResult.Declined>(await terminal.SaleAsync(1m, "ORD-1", TableAndWaiter));

            Assert.Equal("30", declined.ResponseCode);
            Assert.Contains("customField", declined.Reason);
        }

        // ── Web Service ───────────────────────────────────────────────────

        [Fact]
        public void WebServiceSaleBodyCarriesTheFieldAndSignsIt()
        {
            var json = EcrWebServiceRequestJson.Sale(
                new EcrWebServiceSaleRequest(13593, 742001, "TW1", 1500, "ORD-1") { CustomFields = TableAndWaiter },
                EcrTestConfigs.SecureHashKeyWebService);

            Assert.Equal("""{"fields":[{"label":"Table","value":"12"},{"label":"Waiter","value":"Ali"}]}""", json.Str("customField"));
            var received = Wire.Obj(EcrJson.Write(json));
            Assert.Equal(
                received.Str(WebServiceSecureHash.Field),
                WebServiceSecureHash.Sign(received, EcrTestConfigs.SecureHashKeyWebService));
        }

        [Fact]
        public void WebServiceSaleBodyCarriesPrintAtAsOnTheOtherLinks()
        {
            var fields = new[]
            {
                new EcrCustomField("الفرع", "مسقط"),
                new EcrCustomField("Table", "12"),
            };
            var json = EcrWebServiceRequestJson.Sale(
                new EcrWebServiceSaleRequest(13593, 742001, "TW1", 1500, "ORD-1") { CustomFields = fields, PrintAt = EcrPrintAt.Both },
                EcrTestConfigs.SecureHashKeyWebService);

            Assert.Equal(EcrCustomFields.Encode(fields, EcrPrintAt.Both), json.Str("customField"));
            Assert.Equal(
                """{"printAt":3,"fields":[{"label":"الفرع","value":"مسقط"},{"label":"Table","value":"12"}]}""",
                json.Str("customField"));
            Assert.False(json.ContainsKey("printAt"));
            var received = Wire.Obj(EcrJson.Write(json));
            Assert.Equal(
                received.Str(WebServiceSecureHash.Field),
                WebServiceSecureHash.Sign(received, EcrTestConfigs.SecureHashKeyWebService));
        }

        [Fact]
        public void WebServiceSaleWithPrintAtButNoFieldsHasNoKey()
        {
            var json = EcrWebServiceRequestJson.Sale(
                new EcrWebServiceSaleRequest(13593, 742001, "TW1", 1500, "ORD-1") { PrintAt = EcrPrintAt.Receipt });

            Assert.False(json.ContainsKey("customField"));
        }

        [Fact]
        public void WebServiceSaleRequestRefusesAnUndefinedPrintAt()
        {
            var request = new EcrWebServiceSaleRequest(13593, 742001, "TW1", 1500, "ORD-1")
            {
                CustomFields = TableAndWaiter,
                PrintAt = (EcrPrintAt)9,
            };

            Assert.Throws<ArgumentException>(() => EcrWebServiceRequestJson.Sale(request));
        }

        [Fact]
        public void WebServiceSaleWithoutFieldsHasNoKey()
        {
            var json = EcrWebServiceRequestJson.Sale(new EcrWebServiceSaleRequest(13593, 742001, "TW1", 1500, "ORD-1"));

            Assert.False(json.ContainsKey("customField"));
        }

        [Fact]
        public void WebServiceSaleRequestRefusesAnInvalidField()
        {
            var request = new EcrWebServiceSaleRequest(13593, 742001, "TW1", 1500, "ORD-1")
            {
                CustomFields = new[] { new EcrCustomField("L", new string('v', 251)) },
            };

            Assert.Throws<ArgumentException>(() => EcrWebServiceRequestJson.Sale(request));
        }

        [Fact]
        public void WebServiceVoidAndRefundNeverCarryIt()
        {
            var voided = EcrWebServiceMessage.Build(
                EcrTransactionType.Void, 13593, 742001, "TW1", "", stan: "24", customFields: TableAndWaiter).Json;
            var refunded = EcrWebServiceMessage.Build(
                EcrTransactionType.Refund, 13593, 742001, "TW1", "", amountMinorUnits: 1, stan: "24",
                originalTransactionDate: "20260806", customFields: TableAndWaiter).Json;

            Assert.False(voided.ContainsKey("customField"));
            Assert.False(refunded.ContainsKey("customField"));
        }

        [Fact]
        public async Task WebServiceTerminalPostsTheFieldOnTheSaleBody()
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

            await terminal.SaleAsync(1.5m, "ORD-1", TableAndWaiter, EcrPrintAt.Both, receiptTimeout: null);

            var sent = Wire.Obj(body!);
            Assert.Equal("""{"printAt":3,"fields":[{"label":"Table","value":"12"},{"label":"Waiter","value":"Ali"}]}""", sent.Str("customField"));
            Assert.Equal(
                sent.Str(WebServiceSecureHash.Field),
                WebServiceSecureHash.Sign(sent, EcrTestConfigs.SecureHashKeyWebService));
        }

        [Fact]
        public async Task OpenedSessionPassesTheFieldsThrough()
        {
            var channel = FakeChannel.Always("""{"responseCode":"00","approved":true}""");
            var session = new EcrOpenedSession(null!, new EcrTerminal(channel, "TW1", Unsigned), null);

            await session.SaleAsync(1m, "ORD-1", TableAndWaiter);

            Assert.Equal("""{"fields":[{"label":"Table","value":"12"},{"label":"Waiter","value":"Ali"}]}""", Wire.Obj(Assert.Single(channel.Requests)).Str("customField"));
        }

        [Fact]
        public async Task TerminalSaleSendsPrintAtInsideTheSignedField()
        {
            var channel = FakeChannel.Always("""{"responseCode":"00","approved":true}""");
            var terminal = new EcrTerminal(channel, "TW1", EcrTestConfigs.Lan with { AutoInquireOnFailure = false });

            await terminal.SaleAsync(1m, "ORD-1", TableAndWaiter, EcrPrintAt.Receipt, receiptTimeout: 20);

            var sent = Wire.Obj(Assert.Single(channel.Requests));
            Assert.Equal(
                """{"printAt":2,"fields":[{"label":"Table","value":"12"},{"label":"Waiter","value":"Ali"}]}""",
                sent.Str("customField"));
            Assert.False(sent.ContainsKey("printAt"));
            Assert.Equal(20, sent["receiptTimeout"]!.GetValue<int>());
            Assert.True(SecureHash.Verify(sent, EcrTestConfigs.SecureHashKeyEcrWifi));
        }

        [Fact]
        public async Task PrintAtWithoutFieldsSendsNoCustomField()
        {
            var channel = FakeChannel.Always("""{"responseCode":"00","approved":true}""");
            var terminal = new EcrTerminal(channel, "TW1", Unsigned);

            await terminal.SaleAsync(1m, "ORD-1", null, EcrPrintAt.Both, null);

            Assert.False(Wire.Obj(Assert.Single(channel.Requests)).ContainsKey("customField"));
        }

        [Fact]
        public async Task OpenedSessionPassesPrintAtThrough()
        {
            var channel = FakeChannel.Always("""{"responseCode":"00","approved":true}""");
            var session = new EcrOpenedSession(null!, new EcrTerminal(channel, "TW1", Unsigned), null);

            await session.SaleAsync(1m, "ORD-1", TableAndWaiter, EcrPrintAt.CardScreen, null);

            Assert.StartsWith("""{"printAt":1,"fields":""", Wire.Obj(Assert.Single(channel.Requests)).Str("customField"));
        }

        [Fact]
        public async Task TheEarlierSaleOverloadsStillBindAndSendNoPrintAt()
        {
            var channel = FakeChannel.Always("""{"responseCode":"00","approved":true}""");
            var terminal = new EcrTerminal(channel, "TW1", Unsigned);

            await terminal.SaleAsync(1m, "ORD-1", TableAndWaiter, 30);
            await terminal.SaleAsync(1m, "ORD-2", TableAndWaiter, 30, CancellationToken.None);
            await terminal.SaleAsync(1m, "ORD-3", TableAndWaiter, null);
            await terminal.SaleAsync(1m, "ORD-4", TableAndWaiter, receiptTimeout: null);

            Assert.Equal(4, channel.Requests.Count);
            Assert.All(channel.Requests, r => Assert.StartsWith("""{"fields":""", Wire.Obj(r).Str("customField")));
        }

        private static EcrMessage Build(
            EcrTransactionType type,
            IReadOnlyList<EcrCustomField>? fields,
            EcrConfig? config = null,
            EcrPrintAt? printAt = null) =>
            EcrMessage.Build(
                type: type,
                config: config ?? new EcrConfig(),
                terminalSerial: "TW1",
                amount: 1m,
                originalStan: "",
                originalTerminalId: "",
                originalDate: "",
                customFields: fields,
                printAt: printAt);

        private sealed class Stub : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

            public Stub(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
                Task.FromResult(_respond(request));
        }
    }
}
