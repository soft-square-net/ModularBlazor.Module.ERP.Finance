using ModularBlazor.Module.ERP.Finance.UseCases.Currencies;

namespace ModularBlazor.Module.ERP.Finance.Web.Endpoints;

public static class CurrencyEndpoints
{
    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapGet("/{company}", ListAsync).RequirePermission(FinancePermissions.JournalRead).WithName("Finance_ListCurrencies");
        group.MapGet("/{company}/rate", RateAsync).RequirePermission(FinancePermissions.JournalRead).WithName("Finance_GetRate");
    }

    private static async Task<Results<Ok<IReadOnlyList<CurrencyDto>>, ProblemHttpResult>> ListAsync(string company, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ListCurrenciesQuery(company), ct)).ToOkResult();

    private static async Task<Results<Ok<RateDto>, ProblemHttpResult>> RateAsync(string company, string currency, DateOnly date, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetRateQuery(company, currency, date), ct)).ToOkResult();
}
