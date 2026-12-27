namespace AmwalPay.Ecr
{
    /// <summary>
    /// Where the terminal shows a sale's <see cref="EcrCustomField"/> list. One
    /// setting for all of the sale's fields, sent as its number in
    /// <c>customField</c>'s <c>printAt</c>. Passed to <c>SaleAsync</c> beside the
    /// fields; null leaves it to the terminal, which shows them on the
    /// card-reading screen (<see cref="CardScreen"/>).
    /// </summary>
    public enum EcrPrintAt
    {
        /// <summary>
        /// On the card-reading screen only, as <c>Label: Value</c> lines under the
        /// amount, so the cashier and the customer can check them before paying.
        /// The terminal's default when the sale has fields but no <c>printAt</c>.
        /// </summary>
        CardScreen = 1,

        /// <summary>On the receipt only, above the MERCHANT COPY / CUSTOMER COPY label.</summary>
        Receipt = 2,

        /// <summary>On the card-reading screen and on the receipt.</summary>
        Both = 3,
    }
}
