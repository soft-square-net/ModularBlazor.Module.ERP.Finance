using ModularBlazor.Module.ERP.Finance.Core.TreasuryAggregate;

namespace ModularBlazor.Module.ERP.Finance.UseCases.Reports;

/// <summary>An invoice (customers) or a bill (suppliers) and what is left to settle on it at a date.</summary>
public sealed record SubledgerItem(
    string PartyCode, string NameEn, string NameAr, int DocumentId, string Number, DateOnly Date, DateOnly DueDate, decimal Gross, decimal Open);

/// <summary>Money a party gave (or got) that no invoice (bill) takes yet.</summary>
public sealed record SubledgerAdvance(string PartyCode, string NameEn, string NameAr, decimal Amount);

/// <summary>
/// One movement on a party's account. Type is invoice, credit-note or receipt for customers; bill, debit-note or payment
/// for suppliers. Debit and credit are as the ledger has them: a customer's invoice is a debit, a supplier's bill a credit.
/// </summary>
public sealed record SubledgerMovement(DateOnly Date, string Type, string Number, string? Reference, decimal Debit, decimal Credit, int DocumentId);

public sealed record PartyMovements(string NameEn, string NameAr, IReadOnlyList<SubledgerMovement> Movements);

/// <summary>
/// Posted documents only, counted by the date on the document. <see cref="TreasuryKind.Receipt"/> stands for customers,
/// <see cref="TreasuryKind.Payment"/> for suppliers, as in <c>IOpenItems</c>.
/// </summary>
public interface ISubledgerData
{
    /// <summary>Every invoice (bill) dated up to <paramref name="asOf"/>, with what is open on it then; settled ones too.</summary>
    Task<IReadOnlyList<SubledgerItem>> ItemsAsync(string company, TreasuryKind kind, DateOnly asOf, string? partyCode, CancellationToken ct);

    Task<IReadOnlyList<SubledgerAdvance>> AdvancesAsync(string company, TreasuryKind kind, DateOnly asOf, CancellationToken ct);

    /// <summary>Null when the party has no document up to the date.</summary>
    Task<PartyMovements?> MovementsAsync(string company, TreasuryKind kind, string partyCode, DateOnly to, CancellationToken ct);
}

/// <summary>One party in an ageing: what is open, by how long past due. Unapplied is zero or less (money no document takes).</summary>
public sealed record AgeingRow(
    string PartyCode, string NameEn, string NameAr, decimal NotDue, decimal Days1To30, decimal Days31To60, decimal Days61To90,
    decimal Over90, decimal Unapplied, decimal Total);

public sealed record AgeingDto(string Kind, DateOnly AsOf, IReadOnlyList<AgeingRow> Rows, AgeingRow Totals);

public sealed record StatementRow(DateOnly Date, string Type, string Number, string? Reference, decimal Debit, decimal Credit, decimal Balance, decimal? Open);

/// <summary>Balances are what the party owes (customers) or what is owed to the party (suppliers).</summary>
public sealed record StatementDto(
    string Kind, string PartyCode, string NameEn, string NameAr, DateOnly From, DateOnly To, decimal Opening, decimal Debit, decimal Credit,
    decimal Closing, IReadOnlyList<StatementRow> Rows);

/// <summary>The balances of customers and suppliers: ageing, statements, and the total the control accounts must match.</summary>
public sealed class Subledgers(ISubledgerData data)
{
    public const string Customers = "customers";
    public const string Suppliers = "suppliers";

    public static TreasuryKind? KindOf(string kind) => kind.ToLowerInvariant() switch
    {
        Customers => TreasuryKind.Receipt,
        Suppliers => TreasuryKind.Payment,
        _ => null
    };

    public async Task<Result<AgeingDto>> AgeingAsync(string company, string kind, DateOnly asOf, CancellationToken ct)
    {
        if (KindOf(kind) is not { } treasuryKind) return Result<AgeingDto>.Invalid(new ValidationError("kind", "Choose customers or suppliers."));
        var code = company.ToUpperInvariant();

        var rows = new Dictionary<string, AgeingRow>();
        AgeingRow Row(string party, string en, string ar) => rows.TryGetValue(party, out var row) ? row : new AgeingRow(party, en, ar, 0, 0, 0, 0, 0, 0, 0);

        foreach (var item in await data.ItemsAsync(code, treasuryKind, asOf, null, ct))
        {
            if (item.Open == 0) continue;
            var late = asOf.DayNumber - item.DueDate.DayNumber;
            var row = Row(item.PartyCode, item.NameEn, item.NameAr);
            rows[item.PartyCode] = (late switch
            {
                <= 0 => row with { NotDue = row.NotDue + item.Open },
                <= 30 => row with { Days1To30 = row.Days1To30 + item.Open },
                <= 60 => row with { Days31To60 = row.Days31To60 + item.Open },
                <= 90 => row with { Days61To90 = row.Days61To90 + item.Open },
                _ => row with { Over90 = row.Over90 + item.Open }
            }) with { Total = row.Total + item.Open };
        }
        foreach (var advance in await data.AdvancesAsync(code, treasuryKind, asOf, ct))
        {
            if (advance.Amount == 0) continue;
            var row = Row(advance.PartyCode, advance.NameEn, advance.NameAr);
            rows[advance.PartyCode] = row with { Unapplied = row.Unapplied - advance.Amount, Total = row.Total - advance.Amount };
        }

        var list = rows.Values.Where(r => r.Total != 0 || r.NotDue != 0 || r.Unapplied != 0).OrderBy(r => r.PartyCode, StringComparer.Ordinal).ToList();
        var totals = new AgeingRow("", "", "", list.Sum(r => r.NotDue), list.Sum(r => r.Days1To30), list.Sum(r => r.Days31To60),
            list.Sum(r => r.Days61To90), list.Sum(r => r.Over90), list.Sum(r => r.Unapplied), list.Sum(r => r.Total));
        return new AgeingDto(kind.ToLowerInvariant(), asOf, list, totals);
    }

    /// <summary>What the control accounts have to equal: the total of the ageing at a date.</summary>
    public async Task<decimal> TotalAsync(string company, TreasuryKind kind, DateOnly asOf, CancellationToken ct) =>
        (await AgeingAsync(company, kind == TreasuryKind.Receipt ? Customers : Suppliers, asOf, ct)).Value.Totals.Total;

    public async Task<Result<StatementDto>> StatementAsync(string company, string kind, string party, DateOnly from, DateOnly to, CancellationToken ct)
    {
        if (KindOf(kind) is not { } treasuryKind) return Result<StatementDto>.Invalid(new ValidationError("kind", "Choose customers or suppliers."));
        if (from > to) return Result<StatementDto>.Invalid(new ValidationError("to", "The range ends before it starts."));
        var code = company.ToUpperInvariant();
        var partyCode = party.Trim().ToUpperInvariant();

        if (await data.MovementsAsync(code, treasuryKind, partyCode, to, ct) is not { } found)
            return Result<StatementDto>.NotFound($"There is nothing posted for {partyCode}.");

        // What each invoice has left at the end of the range, shown on its own row.
        var open = (await data.ItemsAsync(code, treasuryKind, to, partyCode, ct)).ToDictionary(i => i.DocumentId, i => i.Open);
        var sign = treasuryKind == TreasuryKind.Receipt ? 1m : -1m; // what is owed: debit minus credit for customers, the opposite for suppliers

        var ordered = found.Movements.OrderBy(m => m.Date).ThenBy(m => m.Type, StringComparer.Ordinal).ThenBy(m => m.Number, StringComparer.Ordinal).ToList();
        var opening = ordered.Where(m => m.Date < from).Sum(m => sign * (m.Debit - m.Credit));
        var balance = opening;
        var rows = new List<StatementRow>();
        foreach (var m in ordered.Where(m => m.Date >= from))
        {
            balance += sign * (m.Debit - m.Credit);
            var isDocument = m.Type is "invoice" or "bill";
            rows.Add(new StatementRow(m.Date, m.Type, m.Number, m.Reference, m.Debit, m.Credit, balance,
                isDocument ? open.GetValueOrDefault(m.DocumentId) : null));
        }
        return new StatementDto(kind.ToLowerInvariant(), partyCode, found.NameEn, found.NameAr, from, to, opening,
            rows.Sum(r => r.Debit), rows.Sum(r => r.Credit), balance, rows);
    }
}
