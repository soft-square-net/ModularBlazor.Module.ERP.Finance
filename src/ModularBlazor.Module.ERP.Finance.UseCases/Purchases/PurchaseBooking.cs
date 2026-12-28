using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PostingAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PurchaseAggregate;
using ModularBlazor.Module.ERP.Finance.Core.SalesAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Sales;
using ModularBlazor.Module.ERP.Finance.UseCases.Journal;

namespace ModularBlazor.Module.ERP.Finance.UseCases.Purchases;

/// <summary>What the lookups and the chart say about a document that is being written, ready for the aggregate.</summary>
public sealed record PreparedPurchase(PartySnapshot Party, DateOnly DueDate, string? PaymentTermCode, IReadOnlyDictionary<string, decimal> Rates);

/// <summary>Checks a document against MasterData (supplier, tax codes, payment term) and the company's chart.</summary>
public sealed class PurchaseInputs(
    IPartyLookup parties, ITaxCodeLookup taxes, IPaymentTermLookup terms, IReadRepository<Account> accounts)
{
    public async Task<Result<PreparedPurchase>> PrepareAsync(
        string companyCode, string partyCode, DateOnly date, DateOnly? dueDate, string? paymentTermCode,
        IReadOnlyList<PurchaseLineInput> lines, CancellationToken ct)
    {
        try
        {
            var code = partyCode?.Trim().ToUpperInvariant() ?? "";
            if (code.Length == 0) return Result<PreparedPurchase>.Invalid(new ValidationError("partyCode", "Choose the supplier."));
            if (await parties.FindAsync(code, ct) is not { } party) return Result<PreparedPurchase>.NotFound($"There is no supplier {code}.");
            if (!party.IsSupplier) return Result<PreparedPurchase>.Invalid(new ValidationError("partyCode", $"{party.Code} is not a supplier."));
            if (!party.IsActive) return Result<PreparedPurchase>.Conflict($"The supplier {party.Code} is not active.");

            var chart = (await accounts.ListAsync(new ChartSpec(companyCode), ct)).ToDictionary(a => a.Code);
            for (var i = 0; i < lines.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(lines[i].Order)) continue; // a matched line is booked to goods received not invoiced
                var account = lines[i].ExpenseAccount?.Trim().ToUpperInvariant() ?? "";
                var wrong = !chart.TryGetValue(account, out var found) ? "there is no such account"
                    : found.IsGroup || !found.IsActive ? "choose an active posting account"
                    : found.Type is not (AccountType.Expense or AccountType.Asset) ? "the account is not an expense or asset account"
                    : found.Control != AccountControl.None ? "a control account takes only documents of its own kind"
                    : null;
                if (wrong is not null)
                    return Result<PreparedPurchase>.Invalid(new ValidationError("lines", $"Line {i + 1}: {wrong} ({account})."));
            }

            // Only the codes the lines use are looked up. Withholding is taken at payment, not on an bill.
            var rates = new Dictionary<string, decimal>();
            if (lines.Any(l => !string.IsNullOrWhiteSpace(l.TaxCode)))
            {
                foreach (var tax in await taxes.ListAsync(ct))
                    if (tax.IsActive && !string.Equals(tax.Kind, "Withholding", StringComparison.OrdinalIgnoreCase))
                        rates[tax.Code.ToUpperInvariant()] = tax.Rate;
                for (var i = 0; i < lines.Count; i++)
                    if (!string.IsNullOrWhiteSpace(lines[i].TaxCode) && !rates.ContainsKey(lines[i].TaxCode!.Trim().ToUpperInvariant()))
                        return Result<PreparedPurchase>.Invalid(new ValidationError("lines", $"Line {i + 1}: there is no active tax code {lines[i].TaxCode!.Trim().ToUpperInvariant()}."));
            }

            var termCode = string.IsNullOrWhiteSpace(paymentTermCode) ? party.PaymentTermCode : paymentTermCode.Trim().ToUpperInvariant();
            var due = dueDate;
            if (due is null)
            {
                var term = termCode is null ? null : await terms.FindAsync(termCode, ct);
                if (termCode is not null && term is null)
                    return Result<PreparedPurchase>.Invalid(new ValidationError("paymentTermCode", $"There is no payment term {termCode}."));
                due = term?.DueDate(date) ?? date;
            }

            return new PreparedPurchase(new PartySnapshot(party.Code, party.NameEn, party.NameAr, party.TaxRegistrationNumber), due.Value, termCode, rates);
        }
        catch (MasterDataUnavailableException)
        {
            return Result<PreparedPurchase>.Unavailable("MasterData cannot be reached, so the supplier and tax codes cannot be checked. Try again later.");
        }
    }
}

/// <summary>Turns a document into its journal entry and checks what only the books can tell.</summary>
public sealed class PurchaseBooking(IReadRepository<PostingRule> rules, IReadRepository<Account> accounts, IReadRepository<PurchaseDocument> documents)
{
    /// <summary>Bills and debit notes share the posting rules of this document type.</summary>
    public const string RuleType = DocumentTypes.PurchaseBill;
    public const string PayableRole = "payable";

    /// <summary>The role of the account a tax code's amount goes to, such as <c>tax-vat14</c>.</summary>
    public static string TaxRole(string taxCode) => "tax-" + taxCode.ToLowerInvariant();

    /// <param name="number">The document's number once it has one; null when only checking.</param>
    public async Task<(JournalEntry? Entry, Refusal? Refusal)> BuildAsync(PurchaseDocument document, string? number, string? user, CancellationToken ct)
    {
        (JournalEntry?, Refusal?) No(string code, string reason) => (null, Refusal.Invalid(code, reason));

        var company = document.CompanyCode;
        var byRole = (await rules.ListAsync(new PostingRulesSpec(company), ct)).Where(r => r.DocumentType == RuleType).ToDictionary(r => r.Role);
        var chart = (await accounts.ListAsync(new ChartSpec(company), ct)).ToDictionary(a => a.Code);

        if (!byRole.TryGetValue(PayableRole, out var payable))
            return No("missing-rule", $"There is no posting rule for '{PayableRole}' of '{RuleType}' in {company}.");
        if (!chart.TryGetValue(payable.AccountCode, out var control) || control.Control != AccountControl.Payables)
            return No("payable-not-control", $"{payable.AccountCode} is not marked as the payables control account; mark it in the chart of accounts.");

        var sign = document.Kind == PurchaseKind.Bill ? 1m : -1m;
        var label = $"{number ?? document.Kind.ToString()} {document.SupplierNumber} {document.PartyCode}";
        var lines = new List<LineInput>();

        static LineInput Line(string account, string description, decimal amount, EntrySide side, string? party, string? costCentre = null)
        {
            var debit = (side == EntrySide.Debit) == (amount > 0);
            return new LineInput(account, description, debit ? Math.Abs(amount) : null, debit ? null : Math.Abs(amount), costCentre, party);
        }

        var payableLine = Line(payable.AccountCode, label, sign * document.GrossTotal, payable.Side, document.PartyCode);
        // A document in another currency keeps it on the control account's line, for the foreign balance of the supplier.
        lines.Add(document.ForeignCurrency is null ? payableLine
            : payableLine with { ForeignCurrency = document.ForeignCurrency, ForeignAmount = document.ForeignGrossTotal, Rate = document.ExchangeRate });

        foreach (var tax in document.Lines.Where(l => l.TaxCode is not null && l.Tax != 0).GroupBy(l => l.TaxCode!).OrderBy(g => g.Key))
        {
            if (!byRole.TryGetValue(TaxRole(tax.Key), out var rule))
                return No("missing-rule", $"There is no posting rule for '{TaxRole(tax.Key)}' of '{RuleType}' in {company}.");
            lines.Add(Line(rule.AccountCode, label, sign * tax.Sum(l => l.Tax), rule.Side, null));
        }

        // Expenses are booked where each line says; a bill debits them, a debit note credits them. A line that names a project carries it as the cost centre.
        foreach (var expense in document.Lines.Where(l => l.Net != 0 && !l.IsMatched).GroupBy(l => (l.ExpenseAccount, l.ProjectCode))
                     .OrderBy(g => g.Key.ExpenseAccount, StringComparer.Ordinal).ThenBy(g => g.Key.ProjectCode, StringComparer.Ordinal))
            lines.Add(Line(expense.Key.ExpenseAccount, label, sign * expense.Sum(l => l.Net), EntrySide.Debit, null, expense.Key.ProjectCode));

        // Matched lines clear goods received not invoiced at the order's price; what the supplier charged above or below goes to the price variance.
        var cleared = document.Lines.Where(l => l.IsMatched).Sum(l => l.MatchedValue);
        var variance = document.Lines.Where(l => l.IsMatched).Sum(l => l.PriceVariance);
        if (cleared != 0)
        {
            if (!byRole.TryGetValue(BillMatching.GoodsReceivedRole, out var received))
                return No("missing-rule", $"There is no posting rule for '{BillMatching.GoodsReceivedRole}' of '{RuleType}' in {company}.");
            lines.Add(Line(received.AccountCode, label, sign * cleared, EntrySide.Debit, null));
        }
        if (variance != 0)
        {
            if (!byRole.TryGetValue(BillMatching.PriceVarianceRole, out var price))
                return No("missing-rule", $"There is no posting rule for '{BillMatching.PriceVarianceRole}' of '{RuleType}' in {company}.");
            lines.Add(Line(price.AccountCode, label, sign * variance, EntrySide.Debit, null));
        }

        try
        {
            var entry = JournalEntry.Create(company, document.Currency, document.Date, label, lines, user,
                sourceType: document.Kind == PurchaseKind.Bill ? DocumentTypes.PurchaseBill : DocumentTypes.DebitNote, sourceId: document.Id, documentRounding: true);
            return (entry, null);
        }
        catch (DomainException e)
        {
            return No("invalid-document", e.Message);
        }
    }

    /// <summary>The supplier's number was already used by another document of the same kind of the same supplier.</summary>
    public async Task<bool> IsDuplicateAsync(string companyCode, string partyCode, PurchaseKind kind, string? supplierNumber, int exceptId, CancellationToken ct) =>
        !string.IsNullOrWhiteSpace(supplierNumber)
        && await documents.AnyAsync(new SupplierNumberSpec(companyCode, partyCode, kind, supplierNumber.Trim(), exceptId), ct);

    /// <summary>A debit note takes back from a posted bill of the same supplier, and not more than it billed.</summary>
    public async Task<Refusal?> CheckDebitNoteAsync(PurchaseDocument document, CancellationToken ct)
    {
        if (document.Kind != PurchaseKind.DebitNote) return null;

        var original = document.OriginalId is { } id
            ? await documents.FirstOrDefaultAsync(new PurchaseDocumentSpec(document.CompanyCode, id), ct)
            : null;
        if (original is null || original.Kind != PurchaseKind.Bill || original.Status != PurchaseStatus.Posted || original.PartyCode != document.PartyCode)
            return Refusal.Conflict("original-invalid", "A debit note takes back from a posted bill of the same supplier.");

        var credited = (await documents.ListAsync(new DebitNotesAgainstSpec(document.CompanyCode, original.Id), ct))
            .Where(c => c.Id != document.Id).Sum(c => c.GrossTotal);
        return credited + document.GrossTotal > original.GrossTotal
            ? Refusal.Conflict("debit-too-large",
                $"Debit notes of {original.Number} would reach {credited + document.GrossTotal:0.00}, more than the bill's {original.GrossTotal:0.00}.")
            : null;
    }
}
