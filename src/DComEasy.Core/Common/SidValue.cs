namespace DComEasy.Core.Common;

public readonly record struct SidValue
{
    public string Value { get; }

    private SidValue(string value)
    {
        Value = value;
    }

    public static SidValue Parse(string value)
    {
        if (string.IsNullOrWhiteSpace(value)
            || !value.StartsWith("S-1-", StringComparison.Ordinal))
        {
            throw BackendText.TextException<FormatException>(BackendText.B("Validation.Sid"));
        }

        return new SidValue(value);
    }

    public override string ToString() => Value;
}
