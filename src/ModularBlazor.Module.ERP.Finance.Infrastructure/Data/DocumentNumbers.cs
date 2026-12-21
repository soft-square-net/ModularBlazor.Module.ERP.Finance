using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.SharedKernel;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases;

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data;

/// <summary>
/// The increment is one UPDATE, which locks the counter's row until the caller's transaction ends, on every engine.
/// A second caller waits there, so two documents never get one number.
/// </summary>
public sealed class DocumentNumbers(FinanceDbContext db) : IDocumentNumbers
{
    public async Task<string> NextAsync(string companyCode, string documentType, DateOnly date, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("A number is taken inside the transaction that saves its document.");

        var year = await db.FiscalYears.AsNoTracking()
            .Where(y => y.CompanyCode == companyCode && y.StartDate <= date && y.EndDate >= date)
            .Select(y => new { y.Id, y.Code })
            .SingleOrDefaultAsync(ct)
            ?? throw new DomainException($"There is no fiscal year for {date:yyyy-MM-dd}.");

        var counter = db.Set<NumberCounter>().Where(c => c.FiscalYearId == year.Id && c.DocumentType == documentType);
        if (await counter.ExecuteUpdateAsync(s => s.SetProperty(c => c.LastNumber, c => c.LastNumber + 1), ct) == 0)
        {
            // A year made before this kind of document existed has no counter for it yet: give it the usual one, then count.
            if (!DocumentTypes.DefaultPrefixes.ContainsKey(documentType)) throw new DomainException($"The year {year.Code} does not number '{documentType}'.");
            var tracked = await db.FiscalYears.Include(y => y.Numbering).SingleAsync(y => y.Id == year.Id, ct);
            if (tracked.EnsureNumbering()) await db.SaveChangesAsync(ct);
            if (await counter.ExecuteUpdateAsync(s => s.SetProperty(c => c.LastNumber, c => c.LastNumber + 1), ct) == 0)
                throw new DomainException($"The year {year.Code} does not number '{documentType}'.");
        }

        var issued = await counter.Select(c => new { c.Prefix, c.LastNumber }).SingleAsync(ct);
        return NumberCounter.Format(issued.Prefix, year.Code, issued.LastNumber);
    }
}
