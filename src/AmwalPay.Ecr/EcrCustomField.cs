namespace AmwalPay.Ecr
{
    /// <summary>
    /// One label/value pair the terminal prints on a sale's receipt, just above
    /// the MERCHANT COPY / CUSTOMER COPY label, as <c>Label: Value</c>. Two pairs
    /// share a line when they fit on it together; otherwise a pair has a line of
    /// its own, and long text wraps.
    /// <para>
    /// Pass an ordered list to <c>SaleAsync</c>: the receipt prints the fields in
    /// the order of the list. Sale only, and not over App to App. Checked before
    /// anything is sent: at most <see cref="MaxFields"/> fields; a label of 1 to
    /// <see cref="MaxLabelLength"/> characters after trimming, unique among the
    /// labels; a value of at most <see cref="MaxValueLength"/> characters (empty is
    /// allowed). Neither may contain <c>&amp;</c>, <c>=</c> or a control character
    /// (a line break or tab included). The label is trimmed; the value is sent as
    /// given.
    /// </para>
    /// </summary>
    public sealed record EcrCustomField
    {
        /// <summary>Most fields one sale can carry.</summary>
        public const int MaxFields = 10;

        /// <summary>Longest label, in UTF-16 code units, after trimming.</summary>
        public const int MaxLabelLength = 50;

        /// <summary>Longest value, in UTF-16 code units.</summary>
        public const int MaxValueLength = 250;

        public EcrCustomField(string label, string value)
        {
            Label = label ?? "";
            Value = value ?? "";
        }

        /// <summary>Printed before the colon. Trimmed when sent.</summary>
        public string Label { get; }

        /// <summary>Printed after the colon. Long text wraps on the receipt.</summary>
        public string Value { get; }
    }
}
