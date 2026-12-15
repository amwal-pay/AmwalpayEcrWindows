using System;

namespace AmwalPay.Ecr
{
    /// <summary>
    /// How long the terminal keeps a transaction's result screen up before it
    /// puts it away and goes back to its idle screen.
    /// <para>
    /// Passed as <c>receiptTimeout</c> (whole seconds) to <c>SaleAsync</c>,
    /// <c>VoidAsync</c>, <c>RefundAsync</c> and <c>SettlementAsync</c>, over every
    /// link. One value for whichever screen the operation ends on: approved,
    /// declined, or the settlement summary. Null keeps the terminal's own
    /// default, <see cref="DefaultSeconds"/>.
    /// </para>
    /// <para>
    /// Checked before anything is sent: a value outside
    /// <see cref="MinSeconds"/>..<see cref="MaxSeconds"/> throws
    /// <see cref="ArgumentOutOfRangeException"/>. A terminal that receives one
    /// anyway refuses the request with response code <c>30</c> and starts
    /// nothing. Sent as a JSON number and covered by the request's signature.
    /// </para>
    /// </summary>
    public static class EcrReceiptTimeout
    {
        /// <summary>Shortest time a result screen may be asked to stay up, in seconds.</summary>
        public const int MinSeconds = 1;

        /// <summary>Longest time a result screen may be asked to stay up, in seconds.</summary>
        public const int MaxSeconds = 60;

        /// <summary>What the terminal uses when the request does not say, in seconds.</summary>
        public const int DefaultSeconds = 15;

        internal const string Field = "receiptTimeout";

        /// <summary>The value to send, or null to send nothing.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Outside <see cref="MinSeconds"/>..<see cref="MaxSeconds"/>.</exception>
        internal static int? Check(int? seconds)
        {
            if (seconds == null) return null;
            if (seconds < MinSeconds || seconds > MaxSeconds)
            {
                throw new ArgumentOutOfRangeException(
                    "receiptTimeout",
                    seconds,
                    $"receiptTimeout: must be from {MinSeconds} to {MaxSeconds} seconds, was {seconds}");
            }
            return seconds;
        }

        /// <summary>Whether <paramref name="type"/> ends on a result screen, and so carries the field.</summary>
        public static bool AppliesTo(EcrTransactionType type) =>
            type == EcrTransactionType.Sale ||
            type == EcrTransactionType.Void ||
            type == EcrTransactionType.Refund ||
            type == EcrTransactionType.Settlement;
    }
}
