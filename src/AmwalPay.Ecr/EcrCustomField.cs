namespace AmwalPay.Ecr
{
    /// <summary>
    /// One label/value pair a sale carries to the terminal, shown as
    /// <c>Label: Value</c> where the sale's <see cref="EcrPrintAt"/> says (one
    /// setting for all of a sale's fields): under the amount on the card-reading
    /// screen, on the receipt, or both. On the receipt it prints
    /// just above the MERCHANT COPY / CUSTOMER COPY label; two pairs share a line
    /// when they fit on it together, otherwise a pair has a line of its own, and
    /// long text wraps. On the card-reading screen long values wrap and a long
    /// list scrolls; the terminal shows them read-only.
    /// <para>
    /// Pass an ordered list to <c>SaleAsync</c>: the terminal shows the fields in
    /// the order of the list. Sale only, and not over App to App. Checked before
    /// anything is sent: at most <see cref="MaxFields"/> fields; a label of 1 to
    /// <see cref="MaxLabelLength"/> characters after trimming (labels may repeat);
    /// a value of at most <see cref="MaxValueLength"/> characters (empty is
    /// allowed). Neither label nor value may contain <c>&amp;</c>, <c>=</c> or a control
    /// character (a line break or tab included). The label is trimmed; the value
    /// is sent as given.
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

        /// <summary>Printed after the colon. Long text wraps.</summary>
        public string Value { get; }
    }
}
