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
    /// A sale's receipt custom fields: sent as <c>customField</c>, a JSON string
    /// holding a JSON object in list order, signed like any other field, checked
    /// before anything is sent, and only ever on a sale.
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
        public void FieldsAreACompactObjectInListOrder()
        {
            var fields = new[]
            {
                new EcrCustomField("Zeta", "1"),
                new EcrCustomField("Alpha", "2"),
                new EcrCustomField("Mid", "3"),
            };

            Assert.Equal("""{"Zeta":"1","Alpha":"2","Mid":"3"}""", EcrCustomFields.Encode(fields));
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

            Assert.Equal("{\"Note\":\"say \\\"hi\\\" \\\\ ok\",\"الطاولة\":\"١٢ <b>\"}", text);
            var parsed = Wire.Obj(text);
            Assert.Equal(new[] { "Note", "الطاولة" }, parsed.Select(e => e.Key).ToArray());
            Assert.Equal("say \"hi\" \\ ok", parsed.Str("Note"));
        }

        [Fact]
        public void TheLabelIsTrimmedAndTheValueIsSentAsGiven()
        {
            var text = EcrCustomFields.Encode(new[] { new EcrCustomField("  Table ", " 12 ") });

            Assert.Equal("""{"Table":" 12 "}""", text);
        }

        [Fact]
        public void AnEmptyValueIsAllowed()
        {
            Assert.Equal("""{"Gift":""}""", EcrCustomFields.Encode(new[] { new EcrCustomField("Gift", "") }));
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
        public void LabelsMustBeUniqueAfterTrimmingAndCaseSensitively()
        {
            Assert.NotNull(EcrCustomFields.Encode(new[] { new EcrCustomField("Table", "1"), new EcrCustomField("table", "2") }));

            var error = Assert.Throws<ArgumentException>(() =>
                EcrCustomFields.Encode(new[] { new EcrCustomField("Table", "1"), new EcrCustomField(" Table ", "2") }));
            Assert.StartsWith("customFields[1].label:", error.Message);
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
            Assert.Equal("""{"Table":"12","Waiter":"Ali"}""", text);
        }

        [Fact]
        public void TheFieldIsSignedAndTheSignatureSurvivesTheWire()
        {
            var message = Build(EcrTransactionType.Sale, TableAndWaiter, Signed);

            Assert.Contains("customField={\"Table\":\"12\",\"Waiter\":\"Ali\"}", SecureHash.Compose(message.Json));
            var received = Wire.Obj(EcrJson.Write(message.Json));
            Assert.Equal("""{"Table":"12","Waiter":"Ali"}""", received.Str("customField"));
            Assert.True(SecureHash.Verify(received, EcrTestConfigs.SecureHashKeyEcrWifi));

            received["customField"] = """{"Table":"13","Waiter":"Ali"}""";
            Assert.False(SecureHash.Verify(received, EcrTestConfigs.SecureHashKeyEcrWifi));
        }

        [Fact]
        public void TheEscapedFieldStillVerifiesAfterTheWire()
        {
            var fields = new[] { new EcrCustomField("Note", "say \"hi\" \\ تمت") };
            var message = Build(EcrTransactionType.Sale, fields, Signed);

            var received = Wire.Obj(EcrJson.Write(message.Json));

            Assert.True(SecureHash.Verify(received, EcrTestConfigs.SecureHashKeyEcrWifi));
            Assert.Equal("say \"hi\" \\ تمت", Wire.Obj(received.Str("customField")).Str("Note"));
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
            Assert.Equal("""{"Table":"12","Waiter":"Ali"}""", sent.Str("customField"));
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

            Assert.Equal("""{"Table":"12","Waiter":"Ali"}""", json.Str("customField"));
            var received = Wire.Obj(EcrJson.Write(json));
            Assert.Equal(
                received.Str(WebServiceSecureHash.Field),
                WebServiceSecureHash.Sign(received, EcrTestConfigs.SecureHashKeyWebService));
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

            await terminal.SaleAsync(1.5m, "ORD-1", TableAndWaiter);

            var sent = Wire.Obj(body!);
            Assert.Equal("""{"Table":"12","Waiter":"Ali"}""", sent.Str("customField"));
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

            Assert.Equal("""{"Table":"12","Waiter":"Ali"}""", Wire.Obj(Assert.Single(channel.Requests)).Str("customField"));
        }

        private static EcrMessage Build(
            EcrTransactionType type,
            IReadOnlyList<EcrCustomField>? fields,
            EcrConfig? config = null) =>
            EcrMessage.Build(
                type: type,
                config: config ?? new EcrConfig(),
                terminalSerial: "TW1",
                amount: 1m,
                originalStan: "",
                originalTerminalId: "",
                originalDate: "",
                customFields: fields);

        private sealed class Stub : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

            public Stub(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
                Task.FromResult(_respond(request));
        }
    }
}
