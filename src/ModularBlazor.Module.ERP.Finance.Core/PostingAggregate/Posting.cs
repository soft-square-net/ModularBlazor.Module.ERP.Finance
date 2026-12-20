namespace ModularBlazor.Module.ERP.Finance.Core.PostingAggregate;

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<EntrySide>))]
public enum EntrySide
{
    Debit = 1,
    Credit = 2
}

/// <summary>Where a company books one amount of a kind of document: the account and the side a positive amount takes.</summary>
public sealed class PostingRule : AggregateRoot<int>, ITenantOwned
{
    public const int KeyMaxLength = 50;

    private PostingRule() { } // EF Core

    public string TenantId { get; set; } = "";
    public string CompanyCode { get; private set; } = "";
    public string DocumentType { get; private set; } = "";
    public string Role { get; private set; } = "";
    public EntrySide Side { get; private set; }
    public string AccountCode { get; private set; } = "";

    public static PostingRule Create(string companyCode, string? documentType, string? role, EntrySide side, string accountCode)
    {
        var rule = new PostingRule { CompanyCode = companyCode, DocumentType = Key(documentType, "document type"), Role = Key(role, "role") };
        rule.Change(side, accountCode);
        return rule;
    }

    public void Change(EntrySide side, string accountCode)
    {
        if (!Enum.IsDefined(side)) throw new DomainException("A rule debits or credits.");
        (Side, AccountCode) = (side, Rules.AccountCode(accountCode));
    }

    /// <summary>A document type or role as the sending modules write it, such as <c>goods-received</c>.</summary>
    public static string Key(string? text, string what)
    {
        var key = text?.Trim().ToLowerInvariant() ?? "";
        return key.Length is > 0 and <= KeyMaxLength && key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-')
            ? key
            : throw new DomainException($"A {what} is 1 to {KeyMaxLength} English letters, digits or hyphens.");
    }
}

public sealed class PostingRulesSpec : Specification<PostingRule>
{
    public PostingRulesSpec(string companyCode) =>
        Query.Where(r => r.CompanyCode == companyCode).OrderBy(r => r.DocumentType).ThenBy(r => r.Role);
}

public sealed class RulesOnAccountSpec : Specification<PostingRule>
{
    public RulesOnAccountSpec(string companyCode, string accountCode) =>
        Query.Where(r => r.CompanyCode == companyCode && r.AccountCode == accountCode);
}

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<RequestStatus>))]
public enum RequestStatus
{
    Posted = 1,
    Rejected = 2,

    /// <summary>Rejected, and someone decided it will not be booked.</summary>
    Dismissed = 3
}

/// <summary>
/// What became of one document another module asked Finance to book: one row per document, kept for good, so a
/// request that comes twice (also long after the platform's inbox forgot it) makes one entry.
/// </summary>
public sealed class PostingRecord : AggregateRoot<int>, ITenantOwned
{
    public const int SourceMaxLength = 50;
    public const int DocumentIdMaxLength = 100;
    public const int CodeMaxLength = 40;
    public const int ReasonMaxLength = 500;

    private PostingRecord() { } // EF Core

    public string TenantId { get; set; } = "";
    public string SourceModule { get; private set; } = "";
    public string DocumentType { get; private set; } = "";
    public string DocumentId { get; private set; } = "";
    public int DocumentVersion { get; private set; }
    public string CompanyCode { get; private set; } = "";
    public DateOnly Date { get; private set; }
    public RequestStatus Status { get; private set; }
    public string? EntryNumber { get; private set; }
    public string? RejectionCode { get; private set; }
    public string? Reason { get; private set; }

    /// <summary>The request as it came (JSON), so a rejected one can be tried again once the cause is put right.</summary>
    public string Request { get; private set; } = "";

    public DateTimeOffset ReceivedAt { get; private set; }
    public int Version { get; private set; }

    public static PostingRecord Create(string sourceModule, string documentType, string documentId) =>
        new() { SourceModule = sourceModule, DocumentType = documentType, DocumentId = documentId };

    public void Received(int documentVersion, string companyCode, DateOnly date, string request, DateTimeOffset at)
    {
        if (Status == RequestStatus.Posted) throw new InvalidOperationException("A posted document does not change.");
        (DocumentVersion, CompanyCode, Date, Request, ReceivedAt) = (documentVersion, companyCode, date, request, at);
        Version++;
    }

    public void Dismiss()
    {
        if (Status != RequestStatus.Rejected) throw new DomainException("Only a rejected request is dismissed.");
        Status = RequestStatus.Dismissed;
        Version++;
    }

    public void Posted(string entryNumber) =>
        (Status, EntryNumber, RejectionCode, Reason) = (RequestStatus.Posted, entryNumber, null, null);

    public void Rejected(string code, string reason) =>
        (Status, RejectionCode, Reason) = (RequestStatus.Rejected, code, reason.Length > ReasonMaxLength ? reason[..ReasonMaxLength] : reason);
}

public sealed class PostingRecordSpec : SingleResultSpecification<PostingRecord>
{
    public PostingRecordSpec(string sourceModule, string documentType, string documentId) =>
        Query.Where(r => r.SourceModule == sourceModule && r.DocumentType == documentType && r.DocumentId == documentId);
}

/// <summary>A company's requests, newest first.</summary>
public sealed class CompanyRequestsSpec : Specification<PostingRecord>
{
    public CompanyRequestsSpec(string companyCode, RequestStatus? status) =>
        Query.Where(r => r.CompanyCode == companyCode && (status == null || r.Status == status))
            .OrderByDescending(r => r.Id).Take(100).AsNoTracking();
}

public sealed class RejectedInRangeSpec : Specification<PostingRecord>
{
    public RejectedInRangeSpec(string companyCode, DateOnly from, DateOnly to) =>
        Query.Where(r => r.CompanyCode == companyCode && r.Status == RequestStatus.Rejected && r.Date >= from && r.Date <= to);
}
