using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Finance.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Accounts;

namespace ModularBlazor.Module.ERP.Finance.UseCases.Periods;

public sealed record PeriodDto(int Number, DateOnly StartDate, DateOnly EndDate, PeriodStatus Status, string? ReopenReason);

/// <param name="Next">The number the next document gets, as it will look.</param>
public sealed record NumberingDto(string DocumentType, string Prefix, int Issued, string Next);

public sealed record FiscalYearDto(
    string Code, DateOnly StartDate, DateOnly EndDate, int Version,
    IReadOnlyList<PeriodDto> Periods, IReadOnlyList<NumberingDto> Numbering)
{
    public static FiscalYearDto From(FiscalYear year) => new(
        year.Code, year.StartDate, year.EndDate, year.Version,
        [.. year.Periods.OrderBy(p => p.Number).Select(p => new PeriodDto(p.Number, p.StartDate, p.EndDate, p.Status, p.ReopenReason))],
        [.. year.Numbering.OrderBy(c => c.DocumentType).Select(c =>
            new NumberingDto(c.DocumentType, c.Prefix, c.LastNumber, NumberCounter.Format(c.Prefix, year.Code, c.LastNumber + 1)))]);
}

public sealed record ListFiscalYearsQuery(string Company) : IQuery<Result<IReadOnlyList<FiscalYearDto>>>;

public sealed class ListFiscalYearsHandler(IReadRepository<FiscalYear> years)
    : IQueryHandler<ListFiscalYearsQuery, Result<IReadOnlyList<FiscalYearDto>>>
{
    public async ValueTask<Result<IReadOnlyList<FiscalYearDto>>> Handle(ListFiscalYearsQuery query, CancellationToken ct) =>
        Result<IReadOnlyList<FiscalYearDto>>.Success(
            [.. (await years.ListAsync(new FiscalYearsSpec(query.Company.ToUpperInvariant()), ct)).Select(FiscalYearDto.From)]);
}

public sealed record CreateFiscalYearCommand(string Company, string Code, DateOnly StartDate, int Months)
    : ICommand<Result<FiscalYearDto>>;

public sealed class CreateFiscalYearHandler(IRepository<FiscalYear> years, CompanyDirectory companies, IIntegrationEvents events)
    : ICommandHandler<CreateFiscalYearCommand, Result<FiscalYearDto>>
{
    public async ValueTask<Result<FiscalYearDto>> Handle(CreateFiscalYearCommand command, CancellationToken ct)
    {
        var found = await companies.FindAsync(command.Company, ct);
        if (!found.IsSuccess) return found.As<CompanyCopy, FiscalYearDto>();
        var company = found.Value.Code;

        var existing = await years.ListAsync(new FiscalYearsSpec(company), ct);
        var year = FiscalYear.Create(company, command.Code, command.StartDate, command.Months,
            existing.LastOrDefault(y => y.StartDate < command.StartDate));
        if (existing.Any(y => y.Code == year.Code)) return Result<FiscalYearDto>.Conflict($"The year {year.Code} already exists.");
        if (existing.FirstOrDefault(year.Overlaps) is { } other)
            return Result<FiscalYearDto>.Conflict($"The dates overlap the year {other.Code}.");

        PeriodEvents.Publish(events, year, year.Periods);
        await years.AddAsync(year, ct);
        return FiscalYearDto.From(year);
    }
}

/// <summary>Removes a year nothing happened in: every period open and no number given.</summary>
public sealed record DeleteFiscalYearCommand(string Company, string Code, int Version) : ICommand<Result>;

public sealed class DeleteFiscalYearHandler(IRepository<FiscalYear> years)
    : ICommandHandler<DeleteFiscalYearCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteFiscalYearCommand command, CancellationToken ct)
    {
        if (await years.FindAsync(command.Company, command.Code, ct) is not { } year)
            return Result.NotFound($"There is no year {command.Code}.");
        if (year.Version != command.Version) return Result.Conflict(Stale.Message($"The year {year.Code}"));
        if (year.Periods.Any(p => p.Status != PeriodStatus.Open)) return Result.Conflict($"The year {year.Code} has periods that are closed or soft closed.");
        if (year.Numbering.Any(c => c.LastNumber > 0)) return Result.Conflict($"Documents were numbered in {year.Code}.");

        await years.DeleteAsync(year, ct);
        return Result.Success();
    }
}

public sealed record SetPeriodStatusCommand(string Company, string Code, int Number, int Version, PeriodStatus Status, string? Reason)
    : ICommand<Result<FiscalYearDto>>;

public sealed class SetPeriodStatusHandler(
    IRepository<FiscalYear> years, IIntegrationEvents events, CloseChecks checks, ITransactions transactions, IPostingPeriods periods)
    : ICommandHandler<SetPeriodStatusCommand, Result<FiscalYearDto>>
{
    public async ValueTask<Result<FiscalYearDto>> Handle(SetPeriodStatusCommand command, CancellationToken ct) =>
        await transactions.RunAsync<Result<FiscalYearDto>>(token => SetAsync(command, token), ct);

    private async Task<Result<FiscalYearDto>> SetAsync(SetPeriodStatusCommand command, CancellationToken ct)
    {
        if (await years.FindAsync(command.Company, command.Code, ct) is not { } year)
            return Result<FiscalYearDto>.NotFound($"There is no year {command.Code}.");
        if (year.Version != command.Version) return Result<FiscalYearDto>.Conflict(Stale.Message($"The year {year.Code}"));

        if (command.Status == PeriodStatus.Closed
            && year.Periods.FirstOrDefault(p => p.Number == command.Number) is { } closing && closing.Status != PeriodStatus.Closed)
        {
            // Locked as a posting locks it, so nothing is posted between the checks and the close.
            await periods.LockAsync(year.CompanyCode, closing.StartDate, ct);
            if (await checks.RunAsync(year.CompanyCode, closing, ct) is { Count: > 0 } problems)
                return Result<FiscalYearDto>.Conflict([.. problems.Select(p => p.Reason)]);
        }

        var period = year.SetStatus(command.Number, command.Status, command.Reason);
        if (year.Version != command.Version)
        {
            PeriodEvents.Publish(events, year, [period]);
            await years.UpdateAsync(year, ct);
        }
        return FiscalYearDto.From(year);
    }
}

public sealed record SetPrefixCommand(string Company, string Code, int Version, string DocumentType, string Prefix)
    : ICommand<Result<FiscalYearDto>>;

public sealed class SetPrefixHandler(IRepository<FiscalYear> years) : ICommandHandler<SetPrefixCommand, Result<FiscalYearDto>>
{
    public async ValueTask<Result<FiscalYearDto>> Handle(SetPrefixCommand command, CancellationToken ct)
    {
        if (await years.FindAsync(command.Company, command.Code, ct) is not { } year)
            return Result<FiscalYearDto>.NotFound($"There is no year {command.Code}.");
        if (year.Version != command.Version) return Result<FiscalYearDto>.Conflict(Stale.Message($"The year {year.Code}"));

        year.SetPrefix(command.DocumentType, command.Prefix);
        await years.UpdateAsync(year, ct);
        return FiscalYearDto.From(year);
    }
}

file static class Years
{
    public static async Task<FiscalYear?> FindAsync(this IRepository<FiscalYear> years, string company, string code, CancellationToken ct) =>
        (await years.ListAsync(new FiscalYearsSpec(company.ToUpperInvariant()), ct)).FirstOrDefault(y => y.Code == code.ToUpperInvariant());
}

internal static class PeriodEvents
{
    public static void Publish(IIntegrationEvents events, FiscalYear year, IEnumerable<FiscalPeriod> periods)
    {
        foreach (var p in periods)
            events.Publish(FinanceEvents.PeriodChanged,
                new PeriodChanged(year.CompanyCode, year.Code, p.Number, p.StartDate, p.EndDate, p.Status.ToString()),
                $"period:{year.CompanyCode}:{year.Code}:{p.Number}");
    }
}
