using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PostingAggregate;

namespace ModularBlazor.Module.ERP.Finance.UseCases.Periods;

/// <summary>Something that stops a period from closing.</summary>
/// <param name="Code">Stable, for code and translation.</param>
/// <param name="Reason">For people, in English.</param>
public sealed record CloseProblem(string Code, int Count, string Reason);

/// <summary>
/// A period closes when the earlier ones are closed and nothing dated in it still waits to be booked. Subledgers to
/// compare with the control accounts come with invoices and payments.
/// </summary>
public sealed class CloseChecks(
    IReadRepository<FiscalYear> years, IReadRepository<JournalEntry> entries, IReadRepository<PostingRecord> requests)
{
    public async Task<IReadOnlyList<CloseProblem>> RunAsync(string company, FiscalPeriod period, CancellationToken ct)
    {
        var problems = new List<CloseProblem>();
        void Add(string code, int count, string reason)
        {
            if (count > 0) problems.Add(new CloseProblem(code, count, reason));
        }

        var earlier = (await years.ListAsync(new FiscalYearsSpec(company), ct))
            .SelectMany(y => y.Periods).Count(p => p.EndDate < period.StartDate && p.Status != PeriodStatus.Closed);
        Add("earlier-open", earlier, $"Earlier periods not closed: {earlier}.");

        var drafts = await entries.CountAsync(new DraftsInRangeSpec(company, period.StartDate, period.EndDate), ct);
        Add("drafts", drafts, $"Draft entries dated in the period: {drafts}.");

        var rejected = await requests.CountAsync(new RejectedInRangeSpec(company, period.StartDate, period.EndDate), ct);
        Add("rejected-requests", rejected, $"Requests from other modules not booked: {rejected}.");

        return problems;
    }
}

public sealed record CheckPeriodCloseQuery(string Company, string Code, int Number) : IQuery<Result<IReadOnlyList<CloseProblem>>>;

public sealed class CheckPeriodCloseHandler(IReadRepository<FiscalYear> years, CloseChecks checks)
    : IQueryHandler<CheckPeriodCloseQuery, Result<IReadOnlyList<CloseProblem>>>
{
    public async ValueTask<Result<IReadOnlyList<CloseProblem>>> Handle(CheckPeriodCloseQuery query, CancellationToken ct)
    {
        var company = query.Company.ToUpperInvariant();
        var period = (await years.ListAsync(new FiscalYearsSpec(company), ct))
            .FirstOrDefault(y => y.Code == query.Code.ToUpperInvariant())?.Periods.FirstOrDefault(p => p.Number == query.Number);
        return period is null
            ? Result<IReadOnlyList<CloseProblem>>.NotFound("There is no such period.")
            : Result<IReadOnlyList<CloseProblem>>.Success(await checks.RunAsync(company, period, ct));
    }
}
