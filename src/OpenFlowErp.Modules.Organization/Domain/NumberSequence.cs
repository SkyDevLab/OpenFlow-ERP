using System.Globalization;
using System.Text.RegularExpressions;
using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Organization.Domain;

public enum SequenceResetPolicy
{
    None = 0,
    Yearly = 1
}

public sealed partial class NumberSequence : EntityBase
{
    private NumberSequence()
    {
    }

    public NumberSequence(
        string documentType,
        string prefix,
        long startingNumber = 1,
        int paddingLength = 5,
        SequenceResetPolicy resetPolicy = SequenceResetPolicy.Yearly)
    {
        DocumentType = NormalizeDocumentType(documentType);
        Prefix = ValidatePrefix(prefix);
        if (startingNumber < 1)
        {
            throw new OrganizationDomainException("Starting number must be at least 1.");
        }

        if (paddingLength is < 1 or > 12)
        {
            throw new OrganizationDomainException("Padding length must be between 1 and 12.");
        }

        NextNumber = startingNumber;
        PaddingLength = paddingLength;
        ResetPolicy = resetPolicy;
    }

    public void Update(
        string prefix,
        int paddingLength = 5,
        SequenceResetPolicy resetPolicy = SequenceResetPolicy.Yearly)
    {
        Prefix = ValidatePrefix(prefix);
        if (paddingLength is < 1 or > 12)
        {
            throw new OrganizationDomainException("Padding length must be between 1 and 12.");
        }

        if (!Enum.IsDefined(resetPolicy))
        {
            throw new OrganizationDomainException("Invalid sequence reset policy.");
        }

        PaddingLength = paddingLength;
        ResetPolicy = resetPolicy;
    }

    public string DocumentType { get; private set; } = string.Empty;

    public string Prefix { get; private set; } = string.Empty;

    public long NextNumber { get; private set; }

    public int PaddingLength { get; private set; }

    public SequenceResetPolicy ResetPolicy { get; private set; }

    public int? LastResetYear { get; private set; }

    public static string NormalizeDocumentType(string documentType)
    {
        if (string.IsNullOrWhiteSpace(documentType))
        {
            throw new OrganizationDomainException("Document type is required.");
        }

        var normalized = documentType.Trim().ToUpperInvariant();
        if (!DocumentTypeRegex().IsMatch(normalized))
        {
            throw new OrganizationDomainException(
                "Document type must be 2-50 uppercase letters, digits, or underscores.");
        }

        return normalized;
    }

    public static string Format(
        string prefix,
        long sequenceValue,
        int paddingLength,
        SequenceResetPolicy resetPolicy,
        int? year)
    {
        var padded = sequenceValue.ToString(CultureInfo.InvariantCulture).PadLeft(paddingLength, '0');
        return resetPolicy == SequenceResetPolicy.Yearly && year.HasValue
            ? $"{prefix}{year.Value.ToString(CultureInfo.InvariantCulture)}-{padded}"
            : $"{prefix}{padded}";
    }

    private static string ValidatePrefix(string prefix)
    {
        if (string.IsNullOrWhiteSpace(prefix))
        {
            throw new OrganizationDomainException("Sequence prefix is required.");
        }

        var trimmed = prefix.Trim();
        if (trimmed.Length > 20)
        {
            throw new OrganizationDomainException("Sequence prefix must not exceed 20 characters.");
        }

        return trimmed;
    }

    [GeneratedRegex("^[A-Z0-9_]{2,50}$", RegexOptions.CultureInvariant)]
    private static partial Regex DocumentTypeRegex();
}
