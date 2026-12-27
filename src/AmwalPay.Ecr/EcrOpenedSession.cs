using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AmwalPay.Ecr
{
    /// <summary>
    /// One opened transport for a validated <see cref="EcrSessionPlan"/>.
    /// <para>
    /// Apps open this through <see cref="EcrSessions.Open"/> so Wi-Fi / USB / Web
    /// Service dispatch lives in one place — sale, inquiry, and recovery then share
    /// the same path.
    /// </para>
    /// </summary>
    public sealed class EcrOpenedSession
    {
        private readonly EcrTerminal? _local;
        private readonly EcrWebServiceTerminal? _web;

        internal EcrOpenedSession(EcrSessionPlan plan, EcrTerminal? local, EcrWebServiceTerminal? web)
        {
            Plan = plan;
            _local = local;
            _web = web;
        }

        public EcrSessionPlan Plan { get; }

        public bool UsesWebService => _web != null;

        public bool UsesLocalTerminal => _local != null;

        /// <summary>Receipt URLs exist only on the local (Wi-Fi / USB) protocol.</summary>
        public bool SupportsReceipt => _local != null;

        /// <summary>
        /// Wi-Fi and USB send <c>SETTLEMENT</c>. Web Service posts <c>/Ecr/settle</c>.
        /// </summary>
        public bool SupportsSettlement => _local != null || _web != null;

        /// <summary>
        /// Wi-Fi and USB probe the link before a sale. Web Service returns null:
        /// <c>/Ecr/CheckReachability</c> is <see cref="CheckReachabilityAsync"/>,
        /// called on its own.
        /// </summary>
        public async Task<EcrReachability?> ProbeReachabilityAsync(CancellationToken cancellationToken = default) =>
            _local == null ? null : await _local.ProbeReachabilityAsync(cancellationToken).ConfigureAwait(false);

        /// <summary>
        /// Posts <c>/Ecr/CheckReachability</c>. Null when this session is not Web Service.
        /// A sale does not call this.
        /// </summary>
        public async Task<EcrReachability?> CheckReachabilityAsync(CancellationToken cancellationToken = default)
        {
            if (_web == null) return null;
            return await _web.ProbeReachabilityAsync(cancellationToken).ConfigureAwait(false);
        }

        public Task<EcrResult> SaleAsync(decimal amount, string merchantReference = "", CancellationToken cancellationToken = default) =>
            SaleAsync(amount, merchantReference, customFields: null, cancellationToken);

        /// <summary>
        /// A sale with label/value pairs shown on the card-reading screen, in list
        /// order. Pass an <see cref="EcrPrintAt"/> to the overload that takes one for
        /// the receipt or both.
        /// Wi-Fi, USB cable and Web Service carry them as <c>customField</c>.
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
        /// Seconds the terminal keeps the result screen up, 1 to 60, on every link;
        /// null keeps its default (15). See <see cref="EcrReceiptTimeout"/>.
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
        public Task<EcrResult> SaleAsync(
            decimal amount,
            string merchantReference,
            IReadOnlyList<EcrCustomField>? customFields,
            EcrPrintAt? printAt,
            int? receiptTimeout,
            CancellationToken cancellationToken = default)
        {
            if (_local != null) return _local.SaleAsync(amount, merchantReference, customFields, printAt, receiptTimeout, cancellationToken);
            if (_web != null) return _web.SaleAsync(amount, merchantReference, customFields, printAt, receiptTimeout, cancellationToken);
            throw NoTransport();
        }

        public Task<EcrResult> VoidAsync(
            string receiptNumber,
            string originalTerminalId = "",
            string merchantReference = "",
            CancellationToken cancellationToken = default) =>
            VoidAsync(receiptNumber, originalTerminalId, merchantReference, receiptTimeout: null, cancellationToken);

        /// <summary>A void, with the time its result screen stays up.</summary>
        /// <param name="receiptTimeout">
        /// Seconds the terminal keeps the result screen up, 1 to 60, on every link;
        /// null keeps its default (15). See <see cref="EcrReceiptTimeout"/>.
        /// </param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="receiptTimeout"/> is outside 1 to 60. Nothing was sent.</exception>
        public Task<EcrResult> VoidAsync(
            string receiptNumber,
            string originalTerminalId,
            string merchantReference,
            int? receiptTimeout,
            CancellationToken cancellationToken = default)
        {
            if (_local != null) return _local.VoidAsync(receiptNumber, originalTerminalId, merchantReference, receiptTimeout, cancellationToken);
            if (_web != null) return _web.VoidAsync(receiptNumber, merchantReference, receiptTimeout, cancellationToken);
            throw NoTransport();
        }

        public Task<EcrResult> RefundAsync(
            decimal amount,
            string receiptNumber,
            string transactionDate,
            string originalTerminalId = "",
            string merchantReference = "",
            CancellationToken cancellationToken = default) =>
            RefundAsync(amount, receiptNumber, transactionDate, originalTerminalId, merchantReference, receiptTimeout: null, cancellationToken);

        /// <summary>A refund, with the time its result screen stays up.</summary>
        /// <param name="receiptTimeout">
        /// Seconds the terminal keeps the result screen up, 1 to 60, on every link;
        /// null keeps its default (15). See <see cref="EcrReceiptTimeout"/>.
        /// </param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="receiptTimeout"/> is outside 1 to 60. Nothing was sent.</exception>
        public Task<EcrResult> RefundAsync(
            decimal amount,
            string receiptNumber,
            string transactionDate,
            string originalTerminalId,
            string merchantReference,
            int? receiptTimeout,
            CancellationToken cancellationToken = default)
        {
            if (_local != null)
            {
                return _local.RefundAsync(amount, receiptNumber, transactionDate, originalTerminalId, merchantReference, receiptTimeout, cancellationToken);
            }
            if (_web != null)
            {
                return _web.RefundAsync(amount, receiptNumber, transactionDate, merchantReference, receiptTimeout, cancellationToken);
            }
            throw NoTransport();
        }

        public Task<EcrInquiry> InquireAsync(
            string receiptNumber,
            string transactionDate,
            string originalTerminalId = "",
            CancellationToken cancellationToken = default)
        {
            if (_local != null) return _local.InquireAsync(receiptNumber, transactionDate, originalTerminalId, cancellationToken: cancellationToken);
            if (_web != null) return _web.InquireAsync(receiptNumber, transactionDate, cancellationToken: cancellationToken);
            throw NoTransport();
        }

        public Task<EcrInquiry> InquireByReferenceAsync(
            string originalReference,
            string transactionDate = "",
            string originalTerminalId = "",
            string merchantReference = "",
            CancellationToken cancellationToken = default)
        {
            if (_local != null)
            {
                return _local.InquireByReferenceAsync(originalReference, transactionDate, originalTerminalId, merchantReference, cancellationToken);
            }
            if (_web != null)
            {
                return _web.InquireByReferenceAsync(originalReference, transactionDate, merchantReference, cancellationToken);
            }
            throw NoTransport();
        }

        public Task<EcrReceipt> ReceiptAsync(
            string receiptNumber,
            string transactionDate,
            string originalTerminalId = "",
            CancellationToken cancellationToken = default)
        {
            if (_local == null)
            {
                return Task.FromResult<EcrReceipt>(new EcrReceipt.Unavailable(
                    MerchantReference: "",
                    Reason: "Receipt fetch is only supported over Wi‑Fi and USB cable ECR",
                    Raw: ""));
            }
            return _local.ReceiptAsync(receiptNumber, transactionDate, originalTerminalId, cancellationToken: cancellationToken);
        }

        /// <summary>
        /// Asks the terminal to put its receipt away and go back to its idle screen.
        /// <para>
        /// On Wi‑Fi / USB this is a <c>CLOSE_RECEIPT</c> message. On Web Service it
        /// posts <c>/Ecr/closeReceipt</c> with <paramref name="originalMerchantReference"/>
        /// naming the sale / void / refund that just finished. Call from the till’s
        /// Close receipt action when the cashier is finished with the result — not as
        /// a side effect of dismissing the dialog.
        /// </para>
        /// See <see cref="EcrTerminal.CloseReceiptAsync"/> and
        /// <see cref="EcrWebServiceTerminal.CloseReceiptAsync"/>.
        /// </summary>
        /// <param name="merchantReference">This close request's own id (blank → generated).</param>
        /// <param name="originalMerchantReference">
        /// Required on Web Service — the money operation's merchant reference. Ignored on Wi-Fi.
        /// </param>
        public Task<EcrReceiptClosed> CloseReceiptAsync(
            string merchantReference = "",
            string originalMerchantReference = "",
            CancellationToken cancellationToken = default)
        {
            if (_local != null)
            {
                return _local.CloseReceiptAsync(merchantReference, cancellationToken);
            }

            if (_web != null)
            {
                var original = string.IsNullOrWhiteSpace(originalMerchantReference)
                    ? merchantReference
                    : originalMerchantReference;
                if (string.IsNullOrWhiteSpace(original))
                {
                    return Task.FromResult<EcrReceiptClosed>(new EcrReceiptClosed.Failed(
                        merchantReference,
                        new Failure.Malformed(
                            "Web Service close receipt needs the original merchant reference")));
                }

                // When only one reference was passed, treat it as the original and
                // let the SDK mint a fresh id for this close request.
                var closeReference = string.IsNullOrWhiteSpace(originalMerchantReference)
                    ? ""
                    : merchantReference;
                return _web.CloseReceiptAsync(original, closeReference, cancellationToken);
            }

            throw NoTransport();
        }

        /// <summary>
        /// Closes the current batch. Wi-Fi and USB send <c>SETTLEMENT</c>. Web
        /// Service posts <c>/Ecr/settle</c>. Confirm with the cashier before
        /// calling — the close starts as soon as the request arrives.
        /// </summary>
        /// <param name="merchantReference">This request's own id (blank → generated).</param>
        public Task<EcrSettlement> SettlementAsync(
            string merchantReference = "",
            CancellationToken cancellationToken = default) =>
            SettlementAsync(merchantReference, receiptTimeout: null, cancellationToken);

        /// <summary>Closes the current batch, with the time the settlement summary stays up.</summary>
        /// <param name="merchantReference">This request's own id (blank → generated).</param>
        /// <param name="receiptTimeout">
        /// Seconds the terminal keeps the result screen up, 1 to 60, on every link;
        /// null keeps its default (15). See <see cref="EcrReceiptTimeout"/>.
        /// </param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="receiptTimeout"/> is outside 1 to 60. Nothing was sent.</exception>
        public Task<EcrSettlement> SettlementAsync(
            string merchantReference,
            int? receiptTimeout,
            CancellationToken cancellationToken = default)
        {
            if (_local != null) return _local.SettlementAsync(merchantReference, receiptTimeout, cancellationToken);
            if (_web != null) return _web.SettlementAsync(merchantReference, receiptTimeout, cancellationToken);
            throw NoTransport();
        }

        private static InvalidOperationException NoTransport() => new InvalidOperationException("Session has no transport");
    }
}
