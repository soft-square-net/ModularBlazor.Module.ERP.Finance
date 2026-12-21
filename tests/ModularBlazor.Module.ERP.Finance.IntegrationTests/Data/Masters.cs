using ModularBlazor.Module.ERP.Finance.UseCases.Sales;

namespace ModularBlazor.Module.ERP.Finance.IntegrationTests.Data;

/// <summary>MasterData as the document tests need it: customer C001, supplier S001, one tax code.</summary>
internal sealed class Masters : IPartyLookup, ITaxCodeLookup, IPaymentTermLookup
{
    private static readonly PartyInfo Customer = new("C001", "Acme", "أكمي", true, false, "123-456-789", null, true);
    private static readonly PartyInfo Supplier = new("S001", "Paper Co", "شركة الورق", false, true, "987-654-321", null, true);

    Task<PartyInfo?> IPartyLookup.FindAsync(string code, CancellationToken ct) =>
        Task.FromResult<PartyInfo?>(code == "C001" ? Customer : code == "S001" ? Supplier : null);

    public Task<IReadOnlyList<PartyInfo>> SearchCustomersAsync(string? text, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PartyInfo>>([Customer]);

    public Task<IReadOnlyList<PartyInfo>> SearchSuppliersAsync(string? text, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PartyInfo>>([Supplier]);

    Task<IReadOnlyList<TaxCodeInfo>> ITaxCodeLookup.ListAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<TaxCodeInfo>>([new("VAT14", "VAT 14%", "ضريبة 14%", "Vat", 14m, true), new("WHT5", "Withholding 5%", "خصم 5%", "Withholding", 5m, true)]);

    Task<PaymentTermInfo?> IPaymentTermLookup.FindAsync(string code, CancellationToken ct) => Task.FromResult<PaymentTermInfo?>(null);
}
