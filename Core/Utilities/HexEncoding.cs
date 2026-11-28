namespace SqlQueryBuilderAot.Utilities;

internal static class HexEncoding
{
    /// <summary>
    /// Encodes bytes as hexadecimal characters.
    /// </summary>
    internal static string Encode(byte[] bytes)
    {
        return string.Create(checked(bytes.Length * 2), bytes, static (text, values) =>
        {
            const string digits = "0123456789ABCDEF";
            for (var index = 0; index < values.Length; index++)
            {
                text[index * 2] = digits[values[index] >> 4];
                text[index * 2 + 1] = digits[values[index] & 15];
            }
        });
    }
}
