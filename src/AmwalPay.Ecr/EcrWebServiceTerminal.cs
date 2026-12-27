using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using AmwalPay.Ecr.Internal;
using AmwalPay.Ecr.WebService;

namespace AmwalPay.Ecr
{
    /// <summary>
    /// Web Service ECR client — REST over HTTPS with JSON body signing.
    /// <para>
    /// Use this instead of <see cref="EcrTerminal"/> when the terminal is
    /// configured for Web Service mode (<c>ecrMode: 4</c>).
    /// </para>
    /// </summary>
    public sealed class EcrWebServiceTerminal
    {
        private readonly string _terminalSerial;
        private readonly EcrConfig _config;
        private readonly IEcrLogger _logger;
        private readonly HttpEcrWebServiceApi _api;

        public EcrWebServiceTerminal(string terminalSerial, EcrConfig? config = null, IEcrLogger? logger = null)
            : this(terminalSerial, config, logger, null)
        {
        }

        internal EcrWebServiceTerminal(string terminalSerial, EcrConfig? config, IEcrLogger? logger, System.Net.Http.HttpClient? http)
        {
            _terminalSerial = terminalSerial ?? "";
            _config = config ?? new EcrConfig();
            _logger = logger ?? EcrLogger.None;
            _api = new HttpEcrWebServiceApi(_config, _logger, http);
        }

        public Task<EcrResult> SaleAsync(
            decimal amount,
            string merchantReference = "",
            CancellationToken cancellationToken = default) =>
            SaleAsync(amount, merchantReference, customFields: null, cancellationToken);

        /// <summary>
        /// A sale with label/value pairs shown on the card-reading screen, in list
        /// order, sent as <c>customField</c> on the <c>/Ecr/sale</c> body. Pass an
        /// <see cref="EcrPrintAt"/> to the overload that takes one for the receipt or both.
        /// </summary>
        /// <exception cref="ArgumentException">A field breaks a rule on <see cref="EcrCustomField"/>. Nothing was sent.</exception>
        public Task<EcrResult> SaleAsync(
            decimal amount,
            string merchantReference,
            IReadOnlyList<EcrCustomField>? customFields,
            CancellationToken cancellationToken = default) =>
            SaleAsync(amount, merchantReference, customFields, receiptTimeout: null, cancellationToken);

        /// <summary>A sale with custom fields and the time the result screen stays up.</summary>
        /// <param name="receiptTimeout">
        /// Seconds the terminal keeps the result screen up, 1 to 60; null keeps its
        /// default (15). See <see cref="EcrReceiptTimeout"/>.
        /// </param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="receiptTimeout"/> is outside 1 to 60. Nothing was sent.</exception>
        public Task<EcrResult> SaleAsync(
            decimal amount,
            string merchantReference,
            IReadOnlyList<EcrCustomField>? customFields,
            int? receiptTimeout,
            CancellationToken cancellationToken = default) =>
            SaleAsync(amount, merchantReference, customFields, printAt: null, receiptTimeout, cancellationToken);

        /// <summary>A sale with custom fields, where the terminal shows them, and the time the result screen stays up.</summary>
        /// <param name="printAt">
        /// Where the terminal shows all of <paramref name="customFields"/>: the
        /// card-reading screen, the receipt, or both. Null leaves it out and the
        /// terminal shows them on the card-reading screen. Ignored when there are
        /// no fields.
        /// </param>
        /// <param name="receiptTimeout">As on the overload above; null keeps the terminal's default (15).</param>
        /// <exception cref="ArgumentException">
        /// A field breaks a rule on <see cref="EcrCustomField"/>, or <paramref name="printAt"/>
        /// is not a defined <see cref="EcrPrintAt"/>. Nothing was sent.
        /// </exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="receiptTimeout"/> is outside 1 to 60. Nothing was sent.</exception>
        public async Task<EcrResult> SaleAsync(
            decimal amount,
            string merchantReference,
            IReadOnlyList<EcrCustomField>? customFields,
            EcrPrintAt? printAt,
            int? receiptTimeout,
            CancellationToken cancellationToken = default)
        {
            var ids = BackendIds();
            if (ids == null) return InvalidIds();
            var (reference, body) = BuildRequest(
                EcrTransactionType.Sale,
                ids.Value,
                merchantReference,
                amountMinorUnits: ToMinorUnits(amount, _config.MinorUnitDigits),
                customFields: customFields,
                receiptTimeout: receiptTimeout,
                printAt: printAt);
            var response = await _api.PostJsonAsync(EcrWebServiceOperation.Sale, body, cancellationToken).ConfigureAwait(false);
            return response.ToEcrResult(reference, _config.MinorUnitDigits);
        }

        public Task<EcrResult> VoidAsync(
            string receiptNumber,
            string merchantReference = "",
            CancellationToken cancellationToken = default) =>
            VoidAsync(receiptNumber, merchantReference, receiptTimeout: null, cancellationToken);

        /// <summary>A void, with the time its result screen stays up.</summary>
        /// <param name="receiptTimeout">
        /// Seconds the terminal keeps the result screen up, 1 to 60; null keeps its
        /// default (15). See <see cref="EcrReceiptTimeout"/>.
        /// </param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="receiptTimeout"/> is outside 1 to 60. Nothing was sent.</exception>
        public async Task<EcrResult> VoidAsync(
            string receiptNumber,
            string merchantReference,
            int? receiptTimeout,
            CancellationToken cancellationToken = default)
        {
            var ids = BackendIds();
            if (ids == null) return InvalidIds();
            var (reference, body) = BuildRequest(
                EcrTransactionType.Void,
                ids.Value,
                merchantReference,
                stan: receiptNumber,
                receiptTimeout: receiptTimeout);
            var response = await _api.PostJsonAsync(EcrWebServiceOperation.Void, body, cancellationToken).ConfigureAwait(false);
            return response.ToEcrResult(reference, _config.MinorUnitDigits);
        }

        public Task<EcrResult> RefundAsync(
            decimal amount,
            string receiptNumber,
            string transactionDate,
            string merchantReference = "",
            CancellationToken cancellationToken = default) =>
            RefundAsync(amount, receiptNumber, transactionDate, merchantReference, receiptTimeout: null, cancellationToken);

        /// <summary>A refund, with the time its result screen stays up.</summary>
        /// <param name="receiptTimeout">
        /// Seconds the terminal keeps the result screen up, 1 to 60; null keeps its
        /// default (15). See <see cref="EcrReceiptTimeout"/>.
        /// </param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="receiptTimeout"/> is outside 1 to 60. Nothing was sent.</exception>
        public async Task<EcrResult> RefundAsync(
            decimal amount,
            string receiptNumber,
            string transactionDate,
            string merchantReference,
            int? receiptTimeout,
            CancellationToken cancellationToken = default)
        {
            var ids = BackendIds();
            if (ids == null) return InvalidIds();
            var (reference, body) = BuildRequest(
                EcrTransactionType.Refund,
                ids.Value,
                merchantReference,
                amountMinorUnits: ToMinorUnits(amount, _config.MinorUnitDigits),
                stan: receiptNumber,
                originalTransactionDate: transactionDate,
                receiptTimeout: receiptTimeout);
            var response = await _api.PostJsonAsync(EcrWebServiceOperation.Refund, body, cancellationToken).ConfigureAwait(false);
            return response.ToEcrResult(reference, _config.MinorUnitDigits);
        }

        public async Task<EcrInquiry> InquireAsync(
            string receiptNumber,
            string transactionDate,
            string merchantReference = "",
            CancellationToken cancellationToken = default)
        {
            var ids = BackendIds();
            if (ids == null)
            {
                return new EcrInquiry.Failed(
                    merchantReference,
                    new Failure.Malformed("merchantId and terminalId are required for Web Service ECR"));
            }
            var (reference, body) = BuildRequest(
                EcrTransactionType.Inquiry,
                ids.Value,
                merchantReference,
                stan: receiptNumber,
                originalTransactionDate: transactionDate);
            var response = await _api.PostJsonAsync(EcrWebServiceOperation.TransactionStatus, body, cancellationToken).ConfigureAwait(false);

            // A transport failure is synthesised as an answer with no data, which
            // would read as "not found" - and a till told nothing was taken may
            // charge again. It is a failed lookup, not a finding.
            if (response.Str("nextStep") == HttpEcrWebServiceApi.UnknownOutcomeStep && response["data"] is null)
            {
                var reason = response.Str("message");
                return new EcrInquiry.Failed(
                    reference,
                    new Failure.ConnectionLost(reason.Length != 0 ? reason : "The Web Service did not answer"));
            }
            return response.ToInquiry(reference, _config.MinorUnitDigits);
        }

        public async Task<EcrInquiry> InquireByReferenceAsync(
            string originalReference,
            string transactionDate,
            string merchantReference = "",
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(originalReference))
            {
                throw new ArgumentException(
                    "An inquiry by reference needs the original's reference",
                    nameof(originalReference));
            }
            var ids = BackendIds();
            if (ids == null)
            {
                return new EcrInquiry.Failed(
                    merchantReference,
                    new Failure.Malformed("merchantId and terminalId are required for Web Service ECR"));
            }
            var (reference, body) = BuildRequest(
                EcrTransactionType.Inquiry,
                ids.Value,
                merchantReference,
                stan: "",
                originalTransactionDate: transactionDate,
                originalMerchantReference: originalReference);
            var response = await _api.PostJsonAsync(EcrWebServiceOperation.TransactionStatus, body, cancellationToken).ConfigureAwait(false);

            if (response.Str("nextStep") == HttpEcrWebServiceApi.UnknownOutcomeStep && response["data"] is null)
            {
                var reason = response.Str("message");
                return new EcrInquiry.Failed(
                    reference,
                    new Failure.ConnectionLost(reason.Length != 0 ? reason : "The Web Service did not answer"));
            }
            return response.ToInquiry(reference, _config.MinorUnitDigits);
        }

        /// <summary>
        /// Posts <c>/Ecr/closeReceipt</c> for the sale / void / refund identified by
        /// <paramref name="originalMerchantReference"/>.
        /// <para>
        /// Call when the cashier taps Close receipt — the same explicit action as
        /// Wi‑Fi / USB  <c>CLOSE_RECEIPT</c>. Not invoked automatically by
        /// <see cref="SaleAsync(decimal, string, IReadOnlyList{EcrCustomField}, CancellationToken)"/> /
        /// <see cref="VoidAsync(string, string, System.Threading.CancellationToken)"/> / <see cref="RefundAsync(decimal, string, string, string, System.Threading.CancellationToken)"/>.
        /// </para>
        /// </summary>
        /// <param name="originalMerchantReference">The money-moving operation's reference.</param>
        /// <param name="merchantReference">This close request's own id (blank → generated).</param>
        public async Task<EcrReceiptClosed> CloseReceiptAsync(
            string originalMerchantReference,
            string merchantReference = "",
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(originalMerchantReference))
            {
                return new EcrReceiptClosed.Failed(
                    merchantReference,
                    new Failure.Malformed("Close receipt needs the original merchant reference"));
            }

            var ids = BackendIds();
            if (ids == null)
            {
                return new EcrReceiptClosed.Failed(
                    merchantReference,
                    new Failure.Malformed("merchantId and terminalId are required for Web Service ECR"));
            }

            var built = EcrWebServiceMessage.BuildCloseReceipt(
                merchantId: ids.Value.MerchantId,
                terminalId: ids.Value.TerminalId,
                terminalSerial: _terminalSerial,
                secureHashKey: _config.SecureHashKey,
                ecrId: _config.EcrId,
                merchantReference: merchantReference,
                originalMerchantReference: originalMerchantReference);
            WebServiceHttpLog.Operation(
                _logger,
                EcrTransactionType.CloseReceipt.MessageType(),
                built.Reference,
                _terminalSerial,
                ids.Value.MerchantId,
                ids.Value.TerminalId);
            var response = await _api.PostJsonAsync(
                EcrWebServiceOperation.CloseReceipt, built.Json, cancellationToken).ConfigureAwait(false);
            return response.ToReceiptClosed(built.Reference);
        }

        /// <summary>
        /// Posts <c>/Ecr/settle</c>. Confirm with the cashier before calling: the
        /// Hub starts the close as soon as the request arrives. The answer is read
        /// the same way as a Wi-Fi <c>SETTLEMENT</c>.
        /// </summary>
        /// <param name="merchantReference">This request's own id (blank → generated).</param>
        public Task<EcrSettlement> SettlementAsync(
            string merchantReference = "",
            CancellationToken cancellationToken = default) =>
            SettlementAsync(merchantReference, receiptTimeout: null, cancellationToken);

        /// <summary>Posts <c>/Ecr/settle</c>, with the time the settlement summary stays up.</summary>
        /// <param name="merchantReference">This request's own id (blank → generated).</param>
        /// <param name="receiptTimeout">
        /// Seconds the terminal keeps the result screen up, 1 to 60; null keeps its
        /// default (15). See <see cref="EcrReceiptTimeout"/>.
        /// </param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="receiptTimeout"/> is outside 1 to 60. Nothing was sent.</exception>
        public async Task<EcrSettlement> SettlementAsync(
            string merchantReference,
            int? receiptTimeout,
            CancellationToken cancellationToken = default)
        {
            var ids = BackendIds();
            if (ids == null)
            {
                return new EcrSettlement.Failed(
                    merchantReference,
                    new Failure.Malformed("merchantId and terminalId are required for Web Service ECR"));
            }

            var built = Plain(
                ids.Value,
                merchantReference,
                EcrWebServiceOperation.Settle,
                receiptTimeout);
            var response = await _api.PostJsonAsync(
                EcrWebServiceOperation.Settle, built.Json, cancellationToken).ConfigureAwait(false);
            if (Lost(response))
            {
                var reason = response.Str("message");
                return new EcrSettlement.Failed(
                    built.Reference,
                    new Failure.ConnectionLost(reason.Length != 0 ? reason : "The Web Service did not answer"));
            }

            return response.ToSettlement(built.Reference, _config.MinorUnitDigits);
        }

        /// <summary>
        /// Posts <c>/Ecr/CheckReachability</c> with the probe budget, so a Hub that
        /// does not answer does not consume the sale's response timeout.
        /// </summary>
        public async Task<EcrReachability> ProbeReachabilityAsync(CancellationToken cancellationToken = default)
        {
            var origin = _api.Routes.HubOrigin();
            Uri uri;
            try
            {
                uri = new Uri(origin);
            }
            catch (UriFormatException)
            {
                return new EcrReachability(false, origin, 0, "The Web Service address is not a URL", origin);
            }

            var port = uri.IsDefaultPort ? (uri.Scheme == "https" ? 443 : 80) : uri.Port;
            var ids = BackendIds();
            if (ids == null)
            {
                return new EcrReachability(
                    false,
                    uri.Host,
                    port,
                    "merchantId and terminalId are required for Web Service ECR",
                    origin);
            }

            var built = Plain(ids.Value, "", EcrWebServiceOperation.CheckReachability);
            var response = await _api.PostJsonAsync(
                EcrWebServiceOperation.CheckReachability,
                built.Json,
                cancellationToken,
                deadline: _config.ProbeTimeout).ConfigureAwait(false);

            if (Lost(response) || !EcrResponseEnvelope.Parse(response).Success)
            {
                var reason = response.Str("message");
                if (reason.Length == 0) reason = EcrResponseEnvelope.Parse(response).DisplayMessage;
                return new EcrReachability(
                    false,
                    uri.Host,
                    port,
                    reason.Length != 0 ? reason : "The terminal is not reachable",
                    origin);
            }

            return new EcrReachability(true, uri.Host, port, null, origin);
        }

        private (string Reference, JsonObject Json) Plain(
            (long MerchantId, long TerminalId) ids,
            string merchantReference,
            EcrWebServiceOperation operation,
            int? receiptTimeout = null)
        {
            var built = EcrWebServiceMessage.BuildPlain(
                merchantId: ids.MerchantId,
                terminalId: ids.TerminalId,
                terminalSerial: _terminalSerial,
                secureHashKey: _config.SecureHashKey,
                currencyCode: _config.CurrencyCode,
                ecrId: _config.EcrId,
                merchantReference: merchantReference,
                receiptTimeout: receiptTimeout);
            WebServiceHttpLog.Operation(
                _logger,
                operation.Label(),
                built.Reference,
                _terminalSerial,
                ids.MerchantId,
                ids.TerminalId);
            return built;
        }

        private static bool Lost(JsonObject response) =>
            response.Str("nextStep") == HttpEcrWebServiceApi.UnknownOutcomeStep && response["data"] is null;

        private (string Reference, JsonObject Body) BuildRequest(
            EcrTransactionType type,
            (long MerchantId, long TerminalId) ids,
            string merchantReference = "",
            long? amountMinorUnits = null,
            string stan = "",
            string originalTransactionDate = "",
            string originalMerchantReference = "",
            IReadOnlyList<EcrCustomField>? customFields = null,
            int? receiptTimeout = null,
            EcrPrintAt? printAt = null)
        {
            var built = EcrWebServiceMessage.Build(
                type: type,
                merchantId: ids.MerchantId,
                terminalId: ids.TerminalId,
                terminalSerial: _terminalSerial,
                secureHashKey: _config.SecureHashKey,
                amountMinorUnits: amountMinorUnits,
                stan: stan,
                originalTransactionDate: originalTransactionDate,
                originalMerchantReference: originalMerchantReference,
                merchantReference: merchantReference,
                currencyCode: _config.CurrencyCode,
                ecrId: _config.EcrId,
                customFields: customFields,
                receiptTimeout: receiptTimeout,
                printAt: printAt);
            WebServiceHttpLog.Operation(
                _logger, type.MessageType(), built.Reference, _terminalSerial, ids.MerchantId, ids.TerminalId);
            return (built.Reference, built.Json);
        }

        private (long MerchantId, long TerminalId)? BackendIds()
        {
            if (!long.TryParse(_config.MerchantId, out var merchantId)) return null;
            if (!long.TryParse(_config.TerminalId, out var terminalId)) return null;
            return (merchantId, terminalId);
        }

        private static EcrResult InvalidIds() =>
            new EcrResult.Failed(
                MerchantReference: "",
                Failure: new Failure.Malformed(
                    "merchantId and terminalId must be set on EcrConfig for Web Service ECR"));

        private static long ToMinorUnits(decimal amount, int digits) =>
            checked((long)(Math.Round(amount, digits, MidpointRounding.AwayFromZero) * EcrMessage.Pow10(digits)));
    }
}
