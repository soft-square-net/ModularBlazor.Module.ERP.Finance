using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.TreasuryAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Accounts;

namespace ModularBlazor.Module.ERP.Finance.UseCases.Banking;

public sealed record BankAccountDto(
    string Code, string NameEn, string NameAr, BankAccountKind Kind, string AccountCode, string? AccountNumber, bool IsActive, int Version)
{
    public static BankAccountDto From(BankAccount b) => new(b.Code, b.NameEn, b.NameAr, b.Kind, b.AccountCode, b.AccountNumber, b.IsActive, b.Version);
}

public sealed record ListBankAccountsQuery(string Company) : IQuery<Result<IReadOnlyList<BankAccountDto>>>;

public sealed class ListBankAccountsHandler(IReadRepository<BankAccount> banks) : IQueryHandler<ListBankAccountsQuery, Result<IReadOnlyList<BankAccountDto>>>
{
    public async ValueTask<Result<IReadOnlyList<BankAccountDto>>> Handle(ListBankAccountsQuery query, CancellationToken ct) =>
        Result<IReadOnlyList<BankAccountDto>>.Success(
            [.. (await banks.ListAsync(new BankAccountsSpec(query.Company.ToUpperInvariant()), ct)).Select(BankAccountDto.From)]);
}

internal static class BankAccountEvents
{
    public static void Publish(IIntegrationEvents events, BankAccount b) => events.Publish(
        FinanceEvents.BankAccountChanged,
        new BankAccountChanged(b.CompanyCode, b.Code, b.NameEn, b.NameAr, b.AccountCode, b.IsActive, b.Version),
        $"bank-account:{b.CompanyCode}:{b.Code}");
}

/// <summary>What a bank account's ledger account must be: an active asset that takes entries and is not a control account.</summary>
internal static class BankLedger
{
    public static async Task<string?> CheckAsync(IReadRepository<Account> accounts, IReadRepository<BankAccount> banks, string company, string accountCode, string? exceptBank, CancellationToken ct)
    {
        var code = accountCode.Trim().ToUpperInvariant();
        var account = (await accounts.ListAsync(new ChartSpec(company), ct)).FirstOrDefault(a => a.Code == code);
        if (account is null) return $"There is no account {code}.";
        if (account.Type != AccountType.Asset || account.IsGroup || !account.IsActive || account.Control != AccountControl.None)
            return $"{code} must be an active asset account that takes entries and is not a control account.";
        var taken = (await banks.ListAsync(new BankAccountsSpec(company), ct)).FirstOrDefault(b => b.AccountCode == code && b.Code != exceptBank);
        return taken is null ? null : $"{code} is already the ledger account of {taken.Code}.";
    }
}

public sealed record CreateBankAccountCommand(
    string Company, string Code, string? NameEn, string? NameAr, BankAccountKind Kind, string AccountCode, string? AccountNumber)
    : ICommand<Result<BankAccountDto>>;

public sealed class CreateBankAccountHandler(
    IRepository<BankAccount> banks, IReadRepository<BankAccount> bankList, IReadRepository<Account> accounts, CompanyDirectory companies,
    IIntegrationEvents events)
    : ICommandHandler<CreateBankAccountCommand, Result<BankAccountDto>>
{
    public async ValueTask<Result<BankAccountDto>> Handle(CreateBankAccountCommand command, CancellationToken ct)
    {
        var found = await companies.FindAsync(command.Company, ct);
        if (!found.IsSuccess) return found.As<CompanyCopy, BankAccountDto>();
        var company = found.Value.Code;

        var bank = BankAccount.Create(company, command.Code, command.NameEn, command.NameAr, command.Kind, command.AccountCode, command.AccountNumber);
        if (await banks.FirstOrDefaultAsync(new BankAccountSpec(company, bank.Code), ct) is not null)
            return Result<BankAccountDto>.Conflict($"The bank account {bank.Code} already exists.");
        if (await BankLedger.CheckAsync(accounts, bankList, company, bank.AccountCode, null, ct) is { } wrong)
            return Result<BankAccountDto>.Invalid(new ValidationError("accountCode", wrong));

        BankAccountEvents.Publish(events, bank); // before the save: the repository saves, and the outbox row is written by that save
        await banks.AddAsync(bank, ct);
        return BankAccountDto.From(bank);
    }
}

public sealed record UpdateBankAccountCommand(
    string Company, string Code, int Version, string? NameEn, string? NameAr, BankAccountKind Kind, string AccountCode, string? AccountNumber, bool IsActive)
    : ICommand<Result<BankAccountDto>>;

public sealed class UpdateBankAccountHandler(IRepository<BankAccount> banks, IReadRepository<BankAccount> bankList, IReadRepository<Account> accounts, IReadRepository<Core.TreasuryAggregate.TreasuryDocument> documents,
    IIntegrationEvents events)
    : ICommandHandler<UpdateBankAccountCommand, Result<BankAccountDto>>
{
    public async ValueTask<Result<BankAccountDto>> Handle(UpdateBankAccountCommand command, CancellationToken ct)
    {
        var company = command.Company.ToUpperInvariant();
        if (await banks.FirstOrDefaultAsync(new BankAccountSpec(company, command.Code.Trim().ToUpperInvariant()), ct) is not { } bank)
            return Result<BankAccountDto>.NotFound("There is no such bank account.");
        if (bank.Version != command.Version) return Result<BankAccountDto>.Conflict(Stale.Message("The bank account"));

        // Documents already posted through it keep their entries, so its ledger account stays once it has been used.
        var newAccount = command.AccountCode.Trim().ToUpperInvariant();
        if (newAccount != bank.AccountCode && await documents.AnyAsync(new Core.TreasuryAggregate.TreasuryUsingBankSpec(company, bank.Code), ct))
            return Result<BankAccountDto>.Conflict($"{bank.Code} has receipts or payments, so its ledger account stays {bank.AccountCode}.");
        if (await BankLedger.CheckAsync(accounts, bankList, company, newAccount, bank.Code, ct) is { } wrong)
            return Result<BankAccountDto>.Invalid(new ValidationError("accountCode", wrong));

        bank.Update(command.NameEn, command.NameAr, command.Kind, newAccount, command.AccountNumber, command.IsActive);
        BankAccountEvents.Publish(events, bank); // before the save, see CreateBankAccountHandler
        await banks.UpdateAsync(bank, ct);
        return BankAccountDto.From(bank);
    }
}
