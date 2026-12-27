using System.Globalization;
using AmwalPay.Ecr;

namespace AmwalPay.Ecr.Simulator.Ui;

public sealed class FormErrors
{
    public string? Amount { get; init; }
    public string? ReceiptNumber { get; init; }
    public string? OriginalTerminalId { get; init; }
    public string? OriginalReference { get; init; }
    public string? MerchantReference { get; init; }
    public string? CustomFields { get; init; }
    public string? ReceiptTimeout { get; init; }

    public bool Any =>
        Amount != null
        || ReceiptNumber != null
        || OriginalTerminalId != null
        || OriginalReference != null
        || MerchantReference != null
        || CustomFields != null
        || ReceiptTimeout != null;
}

public sealed record TransactionRequest(
    EcrTransactionType Type,
    string TerminalSerial,
    decimal? Amount,
    string ReceiptNumber = "",
    string OriginalTerminalId = "",
    string TransactionDate = "",
    string OriginalReference = "",
    string MerchantReference = "",
    IReadOnlyList<EcrCustomField>? CustomFields = null,
    int? ReceiptTimeout = null,
    EcrPrintAt? PrintAt = null)
{
    public bool LooksUpByReference => OriginalReference.Length != 0;
}

/// <summary>Operator input + validation — mirrors Android <c>TransactionFormState</c>.</summary>
public sealed class TransactionFormState
{
    public const int MerchantReferenceMaxLength = 32;
    private const string WireDateFormat = "yyyyMMdd";

    public EcrTransactionType Type { get; set; } = EcrTransactionType.Sale;
    public string AmountText { get; set; } = "";
    public string ReceiptNumber { get; set; } = "";
    public string OriginalTerminalId { get; set; } = "";
    public DateTime OriginalDate { get; set; } = DateTime.Today;
    public bool UseOtherTerminal { get; set; }
    public bool LookUpByReference { get; set; }
    public string OriginalReference { get; set; } = "";
    public string MerchantReference { get; set; } = "";

    /// <summary>
    /// Custom fields as typed, in grid order. Rows with both cells blank are
    /// ignored. Sale only.
    /// </summary>
    public IReadOnlyList<(string Label, string Value)> CustomFieldRows { get; set; } =
        Array.Empty<(string Label, string Value)>();

    /// <summary>
    /// Where the terminal shows all the custom fields. Null is "Default (card
    /// screen)": no <c>printAt</c> is sent.
    /// </summary>
    public EcrPrintAt? PrintAt { get; set; }

    /// <summary>
    /// Seconds the terminal keeps the result screen up, as typed. Blank keeps the
    /// terminal's default (<see cref="EcrReceiptTimeout.DefaultSeconds"/>).
    /// </summary>
    public string ReceiptTimeoutText { get; set; } = "";
    public FormErrors Errors { get; set; } = new();

    public bool ShowOtherTerminalSwitch => Type.AllowsOtherTerminal();
    public bool ShowOriginalTerminal => Type.AllowsOtherTerminal() && UseOtherTerminal;
    public bool ShowReferenceSwitch => Type == EcrTransactionType.Inquiry;
    public bool ShowMerchantReference => Type == EcrTransactionType.Sale;
    public bool ShowCustomFields => Type == EcrTransactionType.Sale;
    public bool ShowReceiptTimeout => Type is EcrTransactionType.Sale or EcrTransactionType.Void
        or EcrTransactionType.Refund or EcrTransactionType.Settlement;
    public bool LooksUpByReference => ShowReferenceSwitch && LookUpByReference;

    public bool ShowReceiptNumber => Type.RequiresOriginalStan() && !LooksUpByReference;
    public bool ShowOriginalDate => Type.RequiresOriginalDate() && !LooksUpByReference;
    public bool ShowAmount => Type.RequiresAmount();

    public string OriginalDateOnWire => OriginalDate.ToString(WireDateFormat, CultureInfo.InvariantCulture);

    public (TransactionFormState State, TransactionRequest? Request) Validated(string terminalSerial)
    {
        decimal? amount = null;
        string? amountError = null;
        if (ShowAmount)
        {
            if (!decimal.TryParse(AmountText.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed)
                && !decimal.TryParse(AmountText.Trim(), NumberStyles.Number, CultureInfo.CurrentCulture, out parsed))
            {
                amountError = "Enter a valid amount";
            }
            else if (parsed == 0)
            {
                amountError = "Required field";
            }
            else if (parsed < AmountLimits.Min)
            {
                amountError = $"minimum amount allowed is {AmountLimits.Formatted(AmountLimits.Min)}";
            }
            else if (parsed > AmountLimits.Max)
            {
                amountError = $"maximum amount allowed is {AmountLimits.Formatted(AmountLimits.Max)}";
            }
            else
            {
                amount = Math.Round(parsed, AmountLimits.FractionDigits, MidpointRounding.AwayFromZero);
            }
        }

        var receiptError = ShowReceiptNumber && string.IsNullOrWhiteSpace(ReceiptNumber)
            ? "Enter the receipt number of the transaction to act on"
            : null;
        var referenceError = LooksUpByReference && string.IsNullOrWhiteSpace(OriginalReference)
            ? "Enter the reference the transaction was sent with"
            : null;
        var merchantRefError = ShowMerchantReference ? MerchantReferenceError(MerchantReference) : null;
        var customFields = ShowCustomFields ? FilledCustomFields(CustomFieldRows) : new List<EcrCustomField>();
        var customFieldsError = ShowCustomFields ? CustomFieldsError(customFields) : null;
        var (receiptTimeout, receiptTimeoutError) = ShowReceiptTimeout ? ParseReceiptTimeout(ReceiptTimeoutText) : (null, null);
        var terminalError = ShowOriginalTerminal && string.IsNullOrWhiteSpace(OriginalTerminalId)
            ? "Enter the terminal the original was taken on"
            : null;

        var errors = new FormErrors
        {
            Amount = amountError,
            ReceiptNumber = receiptError,
            OriginalTerminalId = terminalError,
            OriginalReference = referenceError,
            MerchantReference = merchantRefError,
            CustomFields = customFieldsError,
            ReceiptTimeout = receiptTimeoutError,
        };

        if (errors.Any)
        {
            Errors = errors;
            return (this, null);
        }

        Errors = new FormErrors();
        var request = new TransactionRequest(
            Type: Type,
            TerminalSerial: terminalSerial,
            Amount: amount,
            ReceiptNumber: LooksUpByReference ? "" : ReceiptNumber.Trim(),
            OriginalTerminalId: ShowOriginalTerminal ? OriginalTerminalId.Trim() : "",
            TransactionDate: ShowOriginalDate ? OriginalDateOnWire : "",
            // By-reference inquiry: originalMerchantReference = what to look up;
            // merchantReference = this inquiry's own id (blank → SDK generates).
            // Never copy the original into merchantReference — that made both
            // wire fields the same and broke Hub correlation.
            OriginalReference: LooksUpByReference ? OriginalReference.Trim() : "",
            MerchantReference: LooksUpByReference
                ? ""
                : ShowMerchantReference ? MerchantReference.Trim() : "",
            CustomFields: customFields.Count == 0 ? null : customFields,
            ReceiptTimeout: receiptTimeout,
            PrintAt: customFields.Count == 0 ? null : PrintAt);

        return (this, request);
    }

    /// <summary>Blank is the terminal's default; otherwise whole seconds, 1 to 60, digits only.</summary>
    internal static (int? Seconds, string? Error) ParseReceiptTimeout(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Length == 0) return (null, null);
        var range = $"Result screen time is {EcrReceiptTimeout.MinSeconds} to {EcrReceiptTimeout.MaxSeconds} seconds";
        if (!trimmed.All(char.IsAsciiDigit)) return (null, range + ", whole seconds only");
        if (!int.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            || seconds < EcrReceiptTimeout.MinSeconds
            || seconds > EcrReceiptTimeout.MaxSeconds)
        {
            return (null, range);
        }
        return (seconds, null);
    }

    private static List<EcrCustomField> FilledCustomFields(IReadOnlyList<(string Label, string Value)> rows)
    {
        var fields = new List<EcrCustomField>();
        foreach (var (label, value) in rows)
        {
            if (string.IsNullOrWhiteSpace(label) && string.IsNullOrEmpty(value)) continue;
            fields.Add(new EcrCustomField(label.Trim(), value ?? ""));
        }
        return fields;
    }

    // Same rules the SDK enforces (it throws ArgumentException); checked here so the
    // operator sees which row to fix instead of an exception.
    private static string? CustomFieldsError(IReadOnlyList<EcrCustomField> fields)
    {
        if (fields.Count > EcrCustomField.MaxFields)
        {
            return $"At most {EcrCustomField.MaxFields} custom fields";
        }
        for (var i = 0; i < fields.Count; i++)
        {
            var row = i + 1;
            var label = fields[i].Label;
            var value = fields[i].Value;
            if (label.Length == 0) return $"Custom field {row}: enter a label";
            if (label.Length > EcrCustomField.MaxLabelLength)
            {
                return $"Custom field {row}: a label is at most {EcrCustomField.MaxLabelLength} characters";
            }
            if (value.Length > EcrCustomField.MaxValueLength)
            {
                return $"Custom field {row}: a value is at most {EcrCustomField.MaxValueLength} characters";
            }
            if (HasForbidden(label) || HasForbidden(value))
            {
                return $"Custom field {row}: no '&', '=', line breaks or tabs";
            }
        }
        return null;
    }

    private static bool HasForbidden(string text)
    {
        foreach (var c in text)
        {
            if (c is '&' or '=' || c < (char)0x20 || c == (char)0x7F) return true;
        }
        return false;
    }

    private static string? MerchantReferenceError(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.Length == 0) return null;
        if (trimmed.Length > MerchantReferenceMaxLength)
        {
            return $"A merchant reference is at most {MerchantReferenceMaxLength} characters";
        }
        foreach (var c in trimmed)
        {
            if (c is ' ' or '&' or '=' || c is < (char)0x21 or > (char)0x7E)
            {
                return "Use printable ASCII without spaces, '&' or '='";
            }
        }
        return null;
    }
}
