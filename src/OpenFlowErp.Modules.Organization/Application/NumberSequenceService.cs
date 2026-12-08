using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using OpenFlowErp.Modules.Organization.Contracts;
using OpenFlowErp.Modules.Organization.Domain;
using OpenFlowErp.Modules.Organization.Persistence;

namespace OpenFlowErp.Modules.Organization.Application;

internal sealed class NumberSequenceService : INumberSequenceService
{
    private readonly OrganizationDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public NumberSequenceService(OrganizationDbContext dbContext, TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    public async Task<IReadOnlyList<NumberSequenceDto>> GetSequencesAsync(CancellationToken cancellationToken = default)
    {
        var sequences = await _dbContext.NumberSequences
            .AsNoTracking()
            .OrderBy(s => s.DocumentType)
            .ToListAsync(cancellationToken);

        return sequences.Select(Map).ToList();
    }

    public async Task<NumberSequenceDto> CreateSequenceAsync(
        CreateNumberSequenceRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var sequence = new NumberSequence(
            request.DocumentType,
            request.Prefix,
            request.StartingNumber,
            request.PaddingLength,
            request.ResetPolicy);

        var exists = await _dbContext.NumberSequences
            .AnyAsync(s => s.DocumentType == sequence.DocumentType, cancellationToken);
        if (exists)
        {
            throw new OrganizationDomainException(
                $"Number sequence for document type '{sequence.DocumentType}' already exists.",
                OrganizationErrorKind.Conflict);
        }

        _dbContext.NumberSequences.Add(sequence);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Map(sequence);
    }

    public async Task<NumberSequenceDto> UpdateSequenceAsync(
        string documentType,
        UpdateNumberSequenceRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var normalizedType = NumberSequence.NormalizeDocumentType(documentType);
        var sequence = await _dbContext.NumberSequences
            .FirstOrDefaultAsync(s => s.DocumentType == normalizedType, cancellationToken);

        if (sequence is null)
        {
            throw new OrganizationDomainException(
                $"Number sequence for document type '{normalizedType}' was not found.",
                OrganizationErrorKind.NotFound);
        }

        sequence.Update(request.Prefix, request.PaddingLength, request.ResetPolicy);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Map(sequence);
    }

    public async Task<AllocatedDocumentNumber> AllocateNextAsync(
        string documentType,
        DateOnly? documentDate = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedType = NumberSequence.NormalizeDocumentType(documentType);
        var now = _timeProvider.GetUtcNow();
        var targetYear = documentDate?.Year ?? now.Year;

        var connection = _dbContext.Database.GetDbConnection();
        var openedHere = connection.State != ConnectionState.Open;
        if (openedHere)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            await using var command = connection.CreateCommand();
            command.Transaction = _dbContext.Database.CurrentTransaction?.GetDbTransaction();
            command.CommandText = """
                UPDATE organization.number_sequences
                SET
                    "NextNumber" = CASE
                        WHEN "ResetPolicy" = 1 AND "LastResetYear" IS NOT NULL AND @targetYear > "LastResetYear"
                        THEN 2
                        ELSE "NextNumber" + 1
                    END,
                    "LastResetYear" = CASE
                        WHEN "ResetPolicy" = 1 THEN @targetYear
                        ELSE "LastResetYear"
                    END,
                    "UpdatedAtUtc" = @now
                WHERE "DocumentType" = @documentType
                  AND ("ResetPolicy" <> 1 OR "LastResetYear" IS NULL OR "LastResetYear" <= @targetYear)
                RETURNING "Prefix", ("NextNumber" - 1) AS "AllocatedValue", "PaddingLength", "ResetPolicy", "LastResetYear";
                """;

            command.Parameters.Add(new NpgsqlParameter("@targetYear", targetYear));
            command.Parameters.Add(new NpgsqlParameter("@now", now));
            command.Parameters.Add(new NpgsqlParameter("@documentType", normalizedType));

            string prefix;
            long allocatedValue;
            int paddingLength;
            SequenceResetPolicy resetPolicy;
            int? lastResetYear;

            await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            {
                if (!await reader.ReadAsync(cancellationToken))
                {
                    await reader.DisposeAsync();

                    var current = await _dbContext.NumberSequences
                        .AsNoTracking()
                        .Where(s => s.DocumentType == normalizedType)
                        .Select(s => new { s.ResetPolicy, s.LastResetYear })
                        .FirstOrDefaultAsync(cancellationToken);

                    if (current is null)
                    {
                        throw new OrganizationDomainException(
                            $"Number sequence for document type '{normalizedType}' was not found.",
                            OrganizationErrorKind.NotFound);
                    }

                    if (current.ResetPolicy == SequenceResetPolicy.Yearly
                        && current.LastResetYear.HasValue
                        && targetYear < current.LastResetYear.Value)
                    {
                        throw new OrganizationDomainException(
                            $"Cannot allocate a sequence number for year {targetYear} after year {current.LastResetYear} has started.",
                            OrganizationErrorKind.Conflict);
                    }

                    throw new OrganizationDomainException(
                        $"Number sequence for document type '{normalizedType}' could not be allocated.",
                        OrganizationErrorKind.Conflict);
                }

                prefix = reader.GetString(0);
                allocatedValue = reader.GetInt64(1);
                paddingLength = reader.GetInt32(2);
                resetPolicy = (SequenceResetPolicy)reader.GetInt32(3);
                lastResetYear = reader.IsDBNull(4) ? (int?)null : reader.GetInt32(4);
            }

            var formatted = NumberSequence.Format(prefix, allocatedValue, paddingLength, resetPolicy, lastResetYear);
            return new AllocatedDocumentNumber(normalizedType, formatted, allocatedValue);
        }
        finally
        {
            if (openedHere)
            {
                await connection.CloseAsync();
            }
        }
    }

    private static NumberSequenceDto Map(NumberSequence s) =>
        new(
            s.Id,
            s.DocumentType,
            s.Prefix,
            s.NextNumber,
            s.PaddingLength,
            s.ResetPolicy.ToString(),
            s.LastResetYear);
}
