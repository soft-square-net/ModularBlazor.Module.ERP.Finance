using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PostingAggregate;

namespace ModularBlazor.Module.ERP.Finance.UseCases.Accounts;

public sealed record AccountDto(
    string Code, string NameEn, string NameAr, AccountType Type, string? ParentCode, bool IsGroup, bool IsActive, int Version,
    AccountControl Control = AccountControl.None)
{
    public static AccountDto From(Account a) => new(a.Code, a.NameEn, a.NameAr, a.Type, a.ParentCode, a.IsGroup, a.IsActive, a.Version, a.Control);
}

public sealed record ListAccountsQuery(string Company) : IQuery<Result<IReadOnlyList<AccountDto>>>;

public sealed class ListAccountsHandler(IReadRepository<Account> accounts) : IQueryHandler<ListAccountsQuery, Result<IReadOnlyList<AccountDto>>>
{
    public async ValueTask<Result<IReadOnlyList<AccountDto>>> Handle(ListAccountsQuery query, CancellationToken ct) =>
        Result<IReadOnlyList<AccountDto>>.Success(
            [.. (await accounts.ListAsync(new ChartSpec(query.Company.ToUpperInvariant()), ct)).Select(AccountDto.From)]);
}

/// <param name="Type">May be left out under a parent, which gives it.</param>
public sealed record CreateAccountCommand(
    string Company, string Code, string? NameEn, string? NameAr, AccountType? Type, string? ParentCode, bool IsGroup)
    : ICommand<Result<AccountDto>>;

public sealed class CreateAccountHandler(
    IRepository<Account> accounts, CompanyDirectory companies, IIntegrationEvents events)
    : ICommandHandler<CreateAccountCommand, Result<AccountDto>>
{
    public async ValueTask<Result<AccountDto>> Handle(CreateAccountCommand command, CancellationToken ct)
    {
        var found = await companies.FindAsync(command.Company, ct);
        if (!found.IsSuccess) return found.As<CompanyCopy, AccountDto>();
        var company = found.Value.Code;

        var chart = (await accounts.ListAsync(new ChartSpec(company), ct)).ToDictionary(a => a.Code);
        var parent = string.IsNullOrWhiteSpace(command.ParentCode) ? null : chart.GetValueOrDefault(command.ParentCode.Trim().ToUpperInvariant());
        if ((command.Type ?? parent?.Type) is not { } type)
            return Result<AccountDto>.Invalid(new ValidationError("type", "Choose the account's type."));

        var account = Account.Create(company, command.Code, command.NameEn, command.NameAr, type, command.IsGroup, command.ParentCode);
        if (chart.ContainsKey(account.Code)) return Result<AccountDto>.Conflict($"The account {account.Code} already exists.");
        chart[account.Code] = account;
        if (ChartRules.Check(account, chart) is { } wrong) return Result<AccountDto>.Invalid(new ValidationError("parentCode", wrong));

        AccountEvents.Publish(events, account);
        await accounts.AddAsync(account, ct);
        return AccountDto.From(account);
    }
}

public sealed record UpdateAccountCommand(
    string Company, string Code, int Version, string? NameEn, string? NameAr, string? ParentCode, bool IsGroup, bool IsActive,
    AccountControl Control = AccountControl.None)
    : ICommand<Result<AccountDto>>;

public sealed class UpdateAccountHandler(IRepository<Account> accounts, IReadRepository<JournalEntry> entries, IIntegrationEvents events)
    : ICommandHandler<UpdateAccountCommand, Result<AccountDto>>
{
    public async ValueTask<Result<AccountDto>> Handle(UpdateAccountCommand command, CancellationToken ct)
    {
        var chart = (await accounts.ListAsync(new ChartSpec(command.Company.ToUpperInvariant()), ct)).ToDictionary(a => a.Code);
        if (!chart.TryGetValue(command.Code.ToUpperInvariant(), out var account))
            return Result<AccountDto>.NotFound($"There is no account {command.Code}.");
        if (account.Version != command.Version) return Result<AccountDto>.Conflict(Stale.Message($"The account {account.Code}"));

        if (command.IsGroup && !account.IsGroup && await entries.AnyAsync(new EntriesOnAccountSpec(account.CompanyCode, account.Code), ct))
            return Result<AccountDto>.Conflict($"{account.Code} has journal entries, so it stays a posting account.");

        // Nothing is saved unless every check passes: the change is only on the tracked object.
        if (command.Control != AccountControl.None && account.Control != command.Control
            && await entries.AnyAsync(new EntriesOnAccountSpec(account.CompanyCode, account.Code), ct))
            return Result<AccountDto>.Conflict($"{account.Code} has journal entries without a customer, so it cannot become a control account.");
        account.Update(command.NameEn, command.NameAr, command.IsGroup, command.IsActive, command.ParentCode, command.Control);
        // A move also changes how deep the accounts under it are.
        var wrong = ChartRules.Check(account, chart) ?? chart.Values.Select(a => ChartRules.Check(a, chart)).FirstOrDefault(m => m is not null);
        if (wrong is not null) return Result<AccountDto>.Invalid(new ValidationError("parentCode", wrong));

        AccountEvents.Publish(events, account);
        await accounts.UpdateAsync(account, ct);
        return AccountDto.From(account);
    }
}

/// <summary>Removes an account that holds none and has no entries; one with entries is made inactive instead.</summary>
public sealed record DeleteAccountCommand(string Company, string Code, int Version) : ICommand<Result>;

public sealed class DeleteAccountHandler(
    IRepository<Account> accounts, IReadRepository<JournalEntry> entries, IReadRepository<PostingRule> rules, IIntegrationEvents events)
    : ICommandHandler<DeleteAccountCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteAccountCommand command, CancellationToken ct)
    {
        var chart = await accounts.ListAsync(new ChartSpec(command.Company.ToUpperInvariant()), ct);
        var account = chart.FirstOrDefault(a => a.Code == command.Code.ToUpperInvariant());
        if (account is null) return Result.NotFound($"There is no account {command.Code}.");
        if (account.Version != command.Version) return Result.Conflict(Stale.Message($"The account {account.Code}"));
        if (chart.Any(a => a.ParentCode == account.Code)) return Result.Conflict($"{account.Code} holds accounts; remove or move them first.");
        if (await entries.AnyAsync(new EntriesOnAccountSpec(account.CompanyCode, account.Code), ct))
            return Result.Conflict($"{account.Code} has journal entries; make it inactive instead.");
        if (await rules.AnyAsync(new RulesOnAccountSpec(account.CompanyCode, account.Code), ct))
            return Result.Conflict($"A posting rule books to {account.Code}; change the rule first.");

        AccountEvents.Publish(events, account, removed: true);
        await accounts.DeleteAsync(account, ct);
        return Result.Success();
    }
}

public sealed record AddStarterChartCommand(string Company, string Chart) : ICommand<Result<int>>;

public sealed class AddStarterChartHandler(IRepository<Account> accounts, CompanyDirectory companies, IIntegrationEvents events)
    : ICommandHandler<AddStarterChartCommand, Result<int>>
{
    public async ValueTask<Result<int>> Handle(AddStarterChartCommand command, CancellationToken ct)
    {
        if (StarterCharts.Find(command.Chart) is not { } starter)
            return Result<int>.Invalid(new ValidationError("chart", $"There is no starter chart '{command.Chart}'."));
        var found = await companies.FindAsync(command.Company, ct);
        if (!found.IsSuccess) return found.As<CompanyCopy, int>();
        var company = found.Value.Code;
        if ((await accounts.ListAsync(new ChartSpec(company), ct)).Count > 0)
            return Result<int>.Conflict("The company already has accounts; a starter chart is for an empty one.");

        var added = starter.Select(a => Account.Create(company, a.Code, a.NameEn, a.NameAr, a.Type, a.IsGroup, a.Parent)).ToList();
        foreach (var account in added) AccountEvents.Publish(events, account);
        await accounts.AddRangeAsync(added, ct);
        return added.Count;
    }
}

/// <param name="Preview">Check the file and report, saving nothing.</param>
public sealed record ImportChartCommand(string Company, byte[] File, bool Preview) : ICommand<Result<ImportResult>>;

public sealed class ImportChartHandler(IRepository<Account> accounts, CompanyDirectory companies, IIntegrationEvents events)
    : ICommandHandler<ImportChartCommand, Result<ImportResult>>
{
    public async ValueTask<Result<ImportResult>> Handle(ImportChartCommand command, CancellationToken ct)
    {
        var found = await companies.FindAsync(command.Company, ct);
        if (!found.IsSuccess) return found.As<CompanyCopy, ImportResult>();

        IReadOnlyList<IReadOnlyList<string>> sheet;
        try { sheet = SheetReader.Read(command.File); }
        catch (SheetException e) { return Result<ImportResult>.Invalid(new ValidationError("file", e.Message)); }

        var chart = (await accounts.ListAsync(new ChartSpec(found.Value.Code), ct)).ToDictionary(a => a.Code);
        var (added, skipped, problems) = ChartImport.Build(found.Value.Code, sheet, chart);

        // All or nothing: half a chart is harder to repair than a corrected file.
        if (command.Preview || problems.Count > 0 || added.Count == 0)
            return new ImportResult(added.Count, skipped, problems, false);

        foreach (var account in added) AccountEvents.Publish(events, account);
        await accounts.AddRangeAsync(added, ct);
        return new ImportResult(added.Count, skipped, problems, true);
    }
}

internal static class AccountEvents
{
    public static void Publish(IIntegrationEvents events, Account a, bool removed = false) => events.Publish(
        FinanceEvents.AccountChanged,
        new AccountChanged(a.CompanyCode, a.Code, a.NameEn, a.NameAr, a.Type.ToString(), a.ParentCode, a.IsGroup, a.IsActive, removed, a.Version),
        $"account:{a.CompanyCode}:{a.Code}");
}
