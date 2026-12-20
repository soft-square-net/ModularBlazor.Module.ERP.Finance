namespace ModularBlazor.Module.ERP.Finance.UseCases;

/// <summary>Module settings (section <c>Finance</c>; defaults in the manifest, changed on the Host Modules page).</summary>
public sealed class FinanceOptions
{
    /// <summary>The gateway's address, to ask MasterData about a company this module has not heard of yet.</summary>
    public string ApiBaseUrl { get; set; } = "";
}
