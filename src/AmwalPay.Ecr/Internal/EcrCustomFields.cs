using System;
using System.Collections.Generic;
using System.Text;

namespace AmwalPay.Ecr.Internal
{
    /// <summary>
    /// Writes a sale's <see cref="EcrCustomField"/> list as the <c>customField</c>
    /// request value.
    /// <para>
    /// The value is a JSON <b>string</b> whose text is a JSON object,
    /// <c>{"Label":"Value",...}</c>. A top-level string is signed by the existing
    /// <c>key=value&amp;...</c> composition with no change to it; a nested object
    /// would be left out of the signature. The text is written pair by pair from
    /// the list, because the receipt prints the fields in the order of the keys.
    /// </para>
    /// </summary>
    internal static class EcrCustomFields
    {
        /// <summary>Request key, on Wi-Fi / USB cable and on the Web Service body.</summary>
        public const string Field = "customField";

        /// <summary>
        /// The <c>customField</c> value, or null when there are no fields (the key is
        /// then left out: never <c>""</c> or <c>"{}"</c>).
        /// </summary>
        /// <exception cref="ArgumentException">A field breaks one of the rules on <see cref="EcrCustomField"/>.</exception>
        public static string? Encode(IReadOnlyList<EcrCustomField>? fields)
        {
            if (fields == null || fields.Count == 0) return null;
            if (fields.Count > EcrCustomField.MaxFields)
            {
                throw new ArgumentException(
                    $"customFields: at most {EcrCustomField.MaxFields} fields, was {fields.Count}");
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            var text = new StringBuilder("{");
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
                if (!seen.Add(label))
                {
                    throw new ArgumentException($"customFields[{i}].label: \"{label}\" is used more than once");
                }

                if (i > 0) text.Append(',');
                text.Append(EcrJson.Quote(label)).Append(':').Append(EcrJson.Quote(value));
            }
            return text.Append('}').ToString();
        }

        // '&' and '=' are the separators of a signed message's input, as for the
        // merchant reference. Control characters (line breaks and tabs included)
        // would break the receipt line.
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
