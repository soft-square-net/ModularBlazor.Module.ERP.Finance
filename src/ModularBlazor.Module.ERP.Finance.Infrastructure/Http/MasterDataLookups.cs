using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Tenancy;
using ModularBlazor.Module.ERP.Finance.UseCases;
using ModularBlazor.Module.ERP.Finance.UseCases.Sales;

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Http;

/// <summary>
/// Customers, tax codes and payment terms from MasterData's API, through the gateway, as the caller: MasterData decides
/// who may see what. Nothing is copied here; a document keeps the few facts it needs (name, tax number, rate).
/// </summary>
public sealed class MasterDataLookups(HttpClient http, IHttpContextAccessor accessor, ITenantContext tenant, IOptions<FinanceOptions> options)
    : IPartyLookup, ITaxCodeLookup, IPaymentTermLookup
{
    private sealed record PartyPage(List<PartyInfo> Items);

    public async Task<PartyInfo?> FindAsync(string code, CancellationToken ct) =>
        await GetAsync<PartyInfo>($"parties/{Uri.EscapeDataString(code)}", ct);

    public Task<IReadOnlyList<PartyInfo>> SearchCustomersAsync(string? text, int take, CancellationToken ct) => SearchAsync("customer", text, take, ct);

    public Task<IReadOnlyList<PartyInfo>> SearchSuppliersAsync(string? text, int take, CancellationToken ct) => SearchAsync("supplier", text, take, ct);

    private async Task<IReadOnlyList<PartyInfo>> SearchAsync(string role, string? text, int take, CancellationToken ct)
    {
        var path = $"parties?role={role}&pageSize={take}&page=1" + (string.IsNullOrWhiteSpace(text) ? "" : $"&search={Uri.EscapeDataString(text)}");
        return (await GetAsync<PartyPage>(path, ct))?.Items.Where(p => p.IsActive).ToList() ?? [];
    }

    public async Task<IReadOnlyList<TaxCodeInfo>> ListAsync(CancellationToken ct) =>
        await GetAsync<List<TaxCodeInfo>>("tax-codes", ct) ?? [];

    async Task<PaymentTermInfo?> IPaymentTermLookup.FindAsync(string code, CancellationToken ct) =>
        (await GetAsync<List<PaymentTermInfo>>("payment-terms", ct))?.FirstOrDefault(t => string.Equals(t.Code, code, StringComparison.OrdinalIgnoreCase));

    private async Task<T?> GetAsync<T>(string path, CancellationToken ct) where T : class
    {
        if (!Uri.TryCreate(options.Value.ApiBaseUrl, UriKind.Absolute, out var gateway) || gateway.Scheme is not ("http" or "https"))
            throw new MasterDataUnavailableException("Finance:ApiBaseUrl is not set to an http(s) address");

        using var request = new HttpRequestMessage(HttpMethod.Get, $"{gateway.ToString().TrimEnd('/')}/api/erp-masterdata/{path}");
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
            return await response.Content.ReadFromJsonAsync<T>(ct);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException
                                      || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            throw new MasterDataUnavailableException($"MasterData could not be reached: {e.Message}", e);
        }
    }
}
