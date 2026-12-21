using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Tenancy;
using ModularBlazor.Module.ERP.Finance.UseCases;

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Http;

/// <summary>
/// <see cref="IStockValueSource"/> over Inventory's API, through the gateway, as the caller: Inventory decides who may see
/// the stock. Asked only when a period is checked for closing and the chart has inventory control accounts.
/// </summary>
public sealed class InventoryStockValue(HttpClient http, IHttpContextAccessor accessor, ITenantContext tenant, IOptions<FinanceOptions> options) : IStockValueSource
{
    private sealed record Totals(decimal StockValue, decimal ReceivedValue);

    public async Task<StockTotals?> TotalsAsync(string company, DateOnly asOf, CancellationToken ct)
    {
        if (!Uri.TryCreate(options.Value.ApiBaseUrl, UriKind.Absolute, out var gateway) || gateway.Scheme is not ("http" or "https"))
            throw new InventoryUnavailableException("Finance:ApiBaseUrl is not set to an http(s) address");

        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"{gateway.ToString().TrimEnd('/')}/api/erp-inventory/reports/stock-value/{Uri.EscapeDataString(company)}/totals?asOf={asOf:yyyy-MM-dd}");
        var incoming = accessor.HttpContext?.Request.Headers;
        if (incoming?.Authorization.ToString() is { Length: > 0 } authorization)
            request.Headers.TryAddWithoutValidation("Authorization", authorization);
        var tenantId = incoming?[TenancyNames.Header].ToString() is { Length: > 0 } header ? header : tenant.TenantId;
        if (tenantId is not null) request.Headers.TryAddWithoutValidation(TenancyNames.Header, tenantId);

        try
        {
            using var response = await http.SendAsync(request, ct);
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden) return null;
            response.EnsureSuccessStatusCode();
            var totals = await response.Content.ReadFromJsonAsync<Totals>(new JsonSerializerOptions(JsonSerializerDefaults.Web), ct);
            return totals is null ? null : new StockTotals(totals.StockValue, totals.ReceivedValue);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException
                                      || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            throw new InventoryUnavailableException($"Inventory could not be reached: {e.Message}", e);
        }
    }
}
