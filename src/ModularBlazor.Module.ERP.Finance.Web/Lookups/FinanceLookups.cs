using soft.square.net.WebApi.Contracts.Lookups;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;

namespace ModularBlazor.Module.ERP.Finance.Web.Lookups;

/// <summary>
/// <c>erp-finance.accounts</c>: the posting accounts, to pick for an entry. Filter by <c>CompanyCode</c>, since codes
/// repeat between companies. Inactive accounts stay listed, marked, so a stored one still resolves.
/// </summary>
public sealed class FinanceLookups : ILookupModule
{
    public void Register(ILookupBuilder lookups) =>
        lookups.For<Account>("accounts")
            .Label("Accounts", "Posting accounts of the chart.")
            .Key(a => a.Id)
            .Text(a => a.Code + " " + a.NameEn + (a.IsActive ? "" : " (inactive)"))
            .Text("ar", a => a.Code + " " + a.NameAr + (a.IsActive ? "" : " (غير نشط)"))
            .SearchOn(nameof(Account.Code), nameof(Account.NameEn), nameof(Account.NameAr))
            .FilterOn(nameof(Account.CompanyCode), "Company")
            .Where(a => !a.IsGroup)
            .OrderBy(a => a.Code)
            .Permission(FinancePermissions.AccountsRead);
}
