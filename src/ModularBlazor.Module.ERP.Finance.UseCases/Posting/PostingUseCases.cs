using System.Text.Json;
using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PostingAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Accounts;

namespace ModularBlazor.Module.ERP.Finance.UseCases.Posting;

public sealed record RuleDto(int Id, string DocumentType, string Role, EntrySide Side, string Account)
{
    public static RuleDto From(PostingRule r) => new(r.Id, r.DocumentType, r.Role, r.Side, r.AccountCode);
}

public sealed record RequestDto(
    int Id, string SourceModule, string DocumentType, string DocumentId, int DocumentVersion, DateOnly Date,
    RequestStatus Status, string? EntryNumber, string? RejectionCode, string? Reason, DateTimeOffset ReceivedAt)
{
    public static RequestDto From(PostingRecord r) => new(r.Id, r.SourceModule, r.DocumentType, r.DocumentId,
        r.DocumentVersion, r.Date, r.Status, r.EntryNumber, r.RejectionCode, r.Reason, r.ReceivedAt);
}

public sealed record ListRulesQuery(string Company) : IQuery<Result<IReadOnlyList<RuleDto>>>;

public sealed class ListRulesHandler(IReadRepository<PostingRule> rules) : IQueryHandler<ListRulesQuery, Result<IReadOnlyList<RuleDto>>>
{
    public async ValueTask<Result<IReadOnlyList<RuleDto>>> Handle(ListRulesQuery query, CancellationToken ct) =>
        Result<IReadOnlyList<RuleDto>>.Success(
            [.. (await rules.ListAsync(new PostingRulesSpec(query.Company.ToUpperInvariant()), ct)).Select(RuleDto.From)]);
}

/// <summary>Adds the rule of a document type and role, or changes where it books.</summary>
public sealed record SetRuleCommand(string Company, string DocumentType, string Role, EntrySide Side, string Account)
    : ICommand<Result<RuleDto>>;

public sealed class SetRuleHandler(IRepository<PostingRule> rules, IReadRepository<Account> accounts, CompanyDirectory companies)
    : ICommandHandler<SetRuleCommand, Result<RuleDto>>
{
    public async ValueTask<Result<RuleDto>> Handle(SetRuleCommand command, CancellationToken ct)
    {
        var found = await companies.FindAsync(command.Company, ct);
        if (!found.IsSuccess) return found.As<CompanyCopy, RuleDto>();
        var company = found.Value.Code;

        var made = PostingRule.Create(company, command.DocumentType, command.Role, command.Side, command.Account);
        var account = (await accounts.ListAsync(new ChartSpec(company), ct)).FirstOrDefault(a => a.Code == made.AccountCode);
        if (account is null || account.IsGroup || !account.IsActive)
            return Result<RuleDto>.Invalid(new ValidationError("account", $"{made.AccountCode} is not an active posting account."));

        var existing = (await rules.ListAsync(new PostingRulesSpec(company), ct))
            .FirstOrDefault(r => r.DocumentType == made.DocumentType && r.Role == made.Role);
        if (existing is null)
        {
            await rules.AddAsync(made, ct);
            return RuleDto.From(made);
        }
        existing.Change(command.Side, command.Account);
        await rules.UpdateAsync(existing, ct);
        return RuleDto.From(existing);
    }
}

public sealed record DeleteRuleCommand(string Company, int Id) : ICommand<Result>;

public sealed class DeleteRuleHandler(IRepository<PostingRule> rules) : ICommandHandler<DeleteRuleCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteRuleCommand command, CancellationToken ct)
    {
        var rule = (await rules.ListAsync(new PostingRulesSpec(command.Company.ToUpperInvariant()), ct))
            .FirstOrDefault(r => r.Id == command.Id);
        if (rule is null) return Result.NotFound("There is no such rule.");
        await rules.DeleteAsync(rule, ct);
        return Result.Success();
    }
}

public sealed record ListRequestsQuery(string Company, RequestStatus? Status) : IQuery<Result<IReadOnlyList<RequestDto>>>;

public sealed class ListRequestsHandler(IReadRepository<PostingRecord> records)
    : IQueryHandler<ListRequestsQuery, Result<IReadOnlyList<RequestDto>>>
{
    public async ValueTask<Result<IReadOnlyList<RequestDto>>> Handle(ListRequestsQuery query, CancellationToken ct) =>
        Result<IReadOnlyList<RequestDto>>.Success(
            [.. (await records.ListAsync(new CompanyRequestsSpec(query.Company.ToUpperInvariant(), query.Status), ct)).Select(RequestDto.From)]);
}

/// <summary>Tries a rejected request again, once its cause is put right. The sender gets the answer as before.</summary>
public sealed record RetryRequestCommand(string Company, int Id) : ICommand<Result<RequestDto>>;

public sealed class RetryRequestHandler(IRepository<PostingRecord> records, RequestProcessor processor, ITransactions transactions)
    : ICommandHandler<RetryRequestCommand, Result<RequestDto>>
{
    public async ValueTask<Result<RequestDto>> Handle(RetryRequestCommand command, CancellationToken ct) =>
        await transactions.RunAsync<Result<RequestDto>>(async token =>
        {
            var record = await records.GetByIdAsync(command.Id, token);
            if (record is null || record.CompanyCode != command.Company.ToUpperInvariant())
                return Result<RequestDto>.NotFound("There is no such request.");
            if (record.Status == RequestStatus.Posted)
                return Result<RequestDto>.Conflict($"It is already booked as {record.EntryNumber}.");
            if (record.Status == RequestStatus.Dismissed) return Result<RequestDto>.Conflict("It was dismissed.");

            await processor.ProcessAsync(
                JsonSerializer.Deserialize<PostingRequested>(record.Request, IntegrationEnvelope.JsonOptions)!, token);
            await records.SaveChangesAsync(token);
            return RequestDto.From(record);
        }, ct);
}

/// <summary>Gives up on a rejected request, so it no longer holds its period open. A newer version is taken again.</summary>
public sealed record DismissRequestCommand(string Company, int Id) : ICommand<Result<RequestDto>>;

public sealed class DismissRequestHandler(IRepository<PostingRecord> records) : ICommandHandler<DismissRequestCommand, Result<RequestDto>>
{
    public async ValueTask<Result<RequestDto>> Handle(DismissRequestCommand command, CancellationToken ct)
    {
        var record = await records.GetByIdAsync(command.Id, ct);
        if (record is null || record.CompanyCode != command.Company.ToUpperInvariant())
            return Result<RequestDto>.NotFound("There is no such request.");
        record.Dismiss();
        await records.UpdateAsync(record, ct);
        return RequestDto.From(record);
    }
}
