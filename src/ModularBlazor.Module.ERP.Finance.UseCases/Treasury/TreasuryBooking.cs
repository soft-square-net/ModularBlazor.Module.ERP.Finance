using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PostingAggregate;
using ModularBlazor.Module.ERP.Finance.Core.SalesAggregate;
using ModularBlazor.Module.ERP.Finance.Core.TreasuryAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Journal;
using ModularBlazor.Module.ERP.Finance.UseCases.Sales;

namespace ModularBlazor.Module.ERP.Finance.UseCases.Treasury;

/// <summary>An invoice (for a receipt) or a bill (for a payment) that still has something to settle.</summary>
public sealed record OpenItem(int Id, string Number, DateOnly Date, DateOnly DueDate, decimal Gross, decimal Open);

/// <summary>The invoices or bills of one party that are posted and not settled yet, apart from what one document already settles.</summary>
public interface IOpenItems
{
    /// <param name="exceptTreasuryId">A receipt or payment whose own allocations do not count (0: none).</param>
    Task<IReadOnlyList<OpenItem>> ListAsync(string company, TreasuryKind kind, string partyCode, int exceptTreasuryId, CancellationToken ct);
}

public sealed record PreparedTreasury(PartySnapshot Party, WithholdingInput? Withholding, IReadOnlyList<AllocationInput> Allocations);

/// <summary>A part of a receipt or payment as it is typed: which document, how much.</summary>
public sealed record AllocationLine(int DocumentId, decimal Amount);

/// <summary>Checks a receipt or payment against MasterData (party, withholding code), the bank accounts and the open documents.</summary>
public sealed class TreasuryInputs(
    IPartyLookup parties, ITaxCodeLookup taxes, IReadRepository<BankAccount> banks, IOpenItems openItems)
{
    public async Task<Result<PreparedTreasury>> PrepareAsync(
        string company, TreasuryKind kind, string partyCode, string bankAccountCode, string? withholdingCode, decimal? withholdingBase,
        IReadOnlyList<AllocationLine> allocations, int exceptId, CancellationToken ct)
    {
        try
        {
            var role = kind == TreasuryKind.Receipt ? "customer" : "supplier";
            var code = partyCode?.Trim().ToUpperInvariant() ?? "";
            if (code.Length == 0) return Result<PreparedTreasury>.Invalid(new ValidationError("partyCode", $"Choose the {role}."));
            if (await parties.FindAsync(code, ct) is not { } party) return Result<PreparedTreasury>.NotFound($"There is no {role} {code}.");
            if (kind == TreasuryKind.Receipt ? !party.IsCustomer : !party.IsSupplier)
                return Result<PreparedTreasury>.Invalid(new ValidationError("partyCode", $"{party.Code} is not a {role}."));
            if (!party.IsActive) return Result<PreparedTreasury>.Conflict($"The {role} {party.Code} is not active.");

            var bankCode = bankAccountCode?.Trim().ToUpperInvariant() ?? "";
            if (await banks.FirstOrDefaultAsync(new BankAccountSpec(company, bankCode), ct) is not { } bank)
                return Result<PreparedTreasury>.Invalid(new ValidationError("bankAccountCode", $"There is no bank account {bankCode}."));
            if (!bank.IsActive) return Result<PreparedTreasury>.Conflict($"The bank account {bank.Code} is not active.");

            WithholdingInput? withholding = null;
            if (!string.IsNullOrWhiteSpace(withholdingCode))
            {
                var wanted = withholdingCode.Trim().ToUpperInvariant();
                var tax = (await taxes.ListAsync(ct)).FirstOrDefault(t => t.IsActive && string.Equals(t.Code, wanted, StringComparison.OrdinalIgnoreCase)
                                                                          && string.Equals(t.Kind, "Withholding", StringComparison.OrdinalIgnoreCase));
                if (tax is null) return Result<PreparedTreasury>.Invalid(new ValidationError("withholdingCode", $"There is no active withholding tax code {wanted}."));
                if (withholdingBase is not > 0) return Result<PreparedTreasury>.Invalid(new ValidationError("withholdingBase", "Enter the amount the withholding is taken on."));
                withholding = new WithholdingInput(tax.Code.ToUpperInvariant(), tax.Rate, withholdingBase.Value);
            }

            var open = (await openItems.ListAsync(company, kind, party.Code, exceptId, ct)).ToDictionary(i => i.Id);
            var parts = new List<AllocationInput>();
            foreach (var line in allocations)
            {
                if (!open.TryGetValue(line.DocumentId, out var item))
                    return Result<PreparedTreasury>.Conflict($"Document {line.DocumentId} is not a posted {(kind == TreasuryKind.Receipt ? "invoice" : "bill")} of {party.Code} with something left to settle.");
                if (line.Amount > item.Open)
                    return Result<PreparedTreasury>.Conflict($"{item.Number} has {item.Open:0.00} left to settle, not {line.Amount:0.00}.");
                parts.Add(new AllocationInput(item.Id, item.Number, line.Amount));
            }

            return new PreparedTreasury(new PartySnapshot(party.Code, party.NameEn, party.NameAr, party.TaxRegistrationNumber), withholding, parts);
        }
        catch (MasterDataUnavailableException)
        {
            return Result<PreparedTreasury>.Unavailable("MasterData cannot be reached, so the party and the withholding code cannot be checked. Try again later.");
        }
    }
}

/// <summary>Turns a receipt or payment into its journal entry and checks what only the books can tell.</summary>
public sealed class TreasuryBooking(
    IReadRepository<PostingRule> rules, IReadRepository<Account> accounts, IReadRepository<BankAccount> banks, IOpenItems openItems)
{
    public const string ReceivableRole = "receivable";
    public const string PayableRole = "payable";

    public static string RuleType(TreasuryKind kind) => kind == TreasuryKind.Receipt ? DocumentTypes.Receipt : DocumentTypes.Payment;

    /// <summary>The role of the account a withholding code's amount goes to, such as <c>withholding-wht5</c>.</summary>
    public static string WithholdingRole(string code) => "withholding-" + code.ToLowerInvariant();

    /// <summary>The invoices or bills the document settles still have what it says they have: the books may have moved since it was written.</summary>
    public async Task<Refusal?> CheckAllocationsAsync(TreasuryDocument document, CancellationToken ct)
    {
        var open = (await openItems.ListAsync(document.CompanyCode, document.Kind, document.PartyCode, document.Id, ct)).ToDictionary(i => i.Id);
        foreach (var part in document.Allocations)
        {
            if (!open.TryGetValue(part.DocumentId, out var item))
                return Refusal.Conflict("allocation-closed", $"{part.DocumentNumber} has nothing left to settle.");
            if (part.Amount > item.Open)
                return Refusal.Conflict("allocation-too-large", $"{part.DocumentNumber} has {item.Open:0.00} left to settle, not {part.Amount:0.00}.");
        }
        return null;
    }

    public async Task<(JournalEntry? Entry, Refusal? Refusal)> BuildAsync(TreasuryDocument document, string? number, string? user, CancellationToken ct)
    {
        (JournalEntry?, Refusal?) No(string code, string reason) => (null, Refusal.Invalid(code, reason));

        var company = document.CompanyCode;
        var type = RuleType(document.Kind);
        var role = document.Kind == TreasuryKind.Receipt ? ReceivableRole : PayableRole;
        var control = document.Kind == TreasuryKind.Receipt ? AccountControl.Receivables : AccountControl.Payables;
        var byRole = (await rules.ListAsync(new PostingRulesSpec(company), ct)).Where(r => r.DocumentType == type).ToDictionary(r => r.Role);
        var chart = (await accounts.ListAsync(new ChartSpec(company), ct)).ToDictionary(a => a.Code);

        if (!byRole.TryGetValue(role, out var party))
            return No("missing-rule", $"There is no posting rule for '{role}' of '{type}' in {company}.");
        if (!chart.TryGetValue(party.AccountCode, out var account) || account.Control != control)
            return No("party-not-control", $"{party.AccountCode} is not marked as the {(control == AccountControl.Receivables ? "receivables" : "payables")} control account; mark it in the chart of accounts.");

        var bank = await banks.FirstOrDefaultAsync(new BankAccountSpec(company, document.BankAccountCode), ct);
        if (bank is null) return No("bank-missing", $"There is no bank account {document.BankAccountCode}.");
        if (!chart.TryGetValue(bank.AccountCode, out var ledger) || ledger.IsGroup || !ledger.IsActive)
            return No("bank-ledger", $"{bank.AccountCode}, the ledger account of {bank.Code}, cannot take entries.");

        var label = $"{number ?? document.Kind.ToString()} {document.PartyCode}";
        var receipt = document.Kind == TreasuryKind.Receipt;
        var lines = new List<LineInput>();

        // The money goes in (a receipt debits the bank) or out (a payment credits it); the party's account takes what is settled, on the other side.
        LineInput Side(string accountCode, decimal amount, bool debit, string? partyCode) =>
            new(accountCode, label, debit ? amount : null, debit ? null : amount, null, partyCode);

        lines.Add(Side(bank.AccountCode, document.Amount, debit: receipt, null));
        if (document.WithholdingAmount > 0)
        {
            var wRole = WithholdingRole(document.WithholdingCode!);
            if (!byRole.TryGetValue(wRole, out var withholding))
                return No("missing-rule", $"There is no posting rule for '{wRole}' of '{type}' in {company}.");
            lines.Add(Side(withholding.AccountCode, document.WithholdingAmount, debit: receipt, null));
        }
        lines.Add(Side(party.AccountCode, document.Settled, debit: !receipt, document.PartyCode));

        try
        {
            var entry = JournalEntry.Create(company, document.Currency, document.Date, label, lines, user, sourceType: type, sourceId: document.Id);
            return (entry, null);
        }
        catch (DomainException e)
        {
            return No("invalid-document", e.Message);
        }
    }
}
