using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace AmwalPay.Ecr.Internal
{
    /// <summary>
    /// Writes a sale's <see cref="EcrCustomField"/> list as the <c>customField</c>
    /// request value.
    /// <para>
    /// The value is a JSON <b>string</b> whose text is a JSON object,
    /// <c>{"printAt":3,"fields":[{"label":"Table","value":"12"},{"label":"Branch","value":"Muscat"}]}</c>:
    /// <c>printAt</c> first (a JSON integer, 1 to 3) and only when the sale's
    /// <see cref="EcrPrintAt"/> is set, then <c>fields</c>, whose entries have
    /// exactly <c>label</c> and <c>value</c>. A top-level string is signed by the
    /// existing <c>key=value&amp;...</c> composition with no change to it; a
    /// nested object would be left out of the signature. The entries are written
    /// in the order of the list, because the terminal shows the fields in that
    /// order.
    /// </para>
    /// </summary>
    internal static class EcrCustomFields
    {
        /// <summary>Request key, on Wi-Fi / USB cable and on the Web Service body.</summary>
        public const string Field = "customField";

        /// <summary>
        /// The <c>customField</c> value, or null when there are no fields (the key is
        /// then left out, whatever <paramref name="printAt"/> says: never <c>""</c>
        /// or an empty <c>fields</c>).
        /// </summary>
        /// <exception cref="ArgumentException">
        /// A field breaks one of the rules on <see cref="EcrCustomField"/>, or
        /// <paramref name="printAt"/> is not a defined <see cref="EcrPrintAt"/>.
        /// </exception>
        public static string? Encode(IReadOnlyList<EcrCustomField>? fields, EcrPrintAt? printAt = null)
        {
            // Checked even with no fields: an undefined value is the caller's mistake.
            if (printAt.HasValue && !Enum.IsDefined(typeof(EcrPrintAt), printAt.Value))
            {
                throw new ArgumentException(
                    $"printAt: must be CardScreen (1), Receipt (2) or Both (3), was {(int)printAt.Value}");
            }
            if (fields == null || fields.Count == 0) return null;
            if (fields.Count > EcrCustomField.MaxFields)
            {
                throw new ArgumentException(
                    $"customFields: at most {EcrCustomField.MaxFields} fields, was {fields.Count}");
            }

            var text = new StringBuilder("{");
            if (printAt.HasValue)
            {
                text.Append("\"printAt\":").Append(((int)printAt.Value).ToString(CultureInfo.InvariantCulture)).Append(',');
            }
            text.Append("\"fields\":[");
            for (var i = 0; i < fields.Count; i++)
            {
                var field = fields[i]
                    ?? throw new ArgumentException($"customFields[{i}]: must not be null");
                var label = field.Label.Trim();
                var value = field.Value;

                if (label.Length == 0)
                {
                    throw new ArgumentException($"customFields[{i}].label: must not be empty");
                }
                if (label.Length > EcrCustomField.MaxLabelLength)
                {
                    throw new ArgumentException(
                        $"customFields[{i}].label: at most {EcrCustomField.MaxLabelLength} characters, was {label.Length}");
                }
                CheckCharacters(label, $"customFields[{i}].label");
                if (value.Length > EcrCustomField.MaxValueLength)
                {
                    throw new ArgumentException(
                        $"customFields[{i}].value: at most {EcrCustomField.MaxValueLength} characters, was {value.Length}");
                }
                CheckCharacters(value, $"customFields[{i}].value");

                if (i > 0) text.Append(',');
                text.Append("{\"label\":").Append(EcrJson.Quote(label))
                    .Append(",\"value\":").Append(EcrJson.Quote(value))
                    .Append('}');
            }
            return text.Append("]}").ToString();
        }

        // '&' and '=' are the separators of a signed message's input, as for the
        // merchant reference. Control characters (line breaks and tabs included)
        // would break the receipt line and the card-reading screen's.
        private static void CheckCharacters(string text, string name)
        {
            foreach (var c in text)
            {
                if (c == '&' || c == '=')
                {
                    throw new ArgumentException($"{name}: must not contain '&' or '='");
                }
                if (c < 0x20 || c == 0x7F)
                {
                    throw new ArgumentException($"{name}: must not contain control characters");
                }
            }
        }
    }
}
