using System.Net;
using System.Text;
using Microsoft.Extensions.Localization;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.ModularBlazor.Abstractions.Shell;
using soft.square.net.Share.All.Localization;

namespace ModularBlazor.Module.ERP.Finance.Admin.Tests;

/// <summary>What every component test registers: the module's texts through the platform's own localizer, a fake API.</summary>
public abstract class FinanceTestContext : BunitContext
{
    protected FakeApi Api { get; } = new();

    protected FinanceTestContext()
    {
        // The host's localizer: each assembly's embedded i18n/{culture}.json, keys are the English texts.
        Services.AddSingleton<IStringLocalizerFactory>(new EmbeddedJsonStringLocalizerFactory());
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(Api) { BaseAddress = new Uri("http://localhost/") });
        Services.AddSingleton(factory);
        Services.AddScoped<MudTailRuntime>();
        JSInterop.Mode = JSRuntimeMode.Loose;
        ComponentFactories.AddStub<PageHeader>();
    }

    /// <summary>Runs <paramref name="test"/> with the UI in <paramref name="culture"/>, as a user who chose that language.</summary>
    protected static void InCulture(string culture, Action test)
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            test();
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }
}

/// <summary>The module's API, answered from memory; every call is recorded.</summary>
public sealed class FakeApi : HttpMessageHandler
{
    public List<(string Method, string Path)> Calls { get; } = [];

    /// <summary>The body of each request that had one, by "METHOD path" (the last one wins).</summary>
    public Dictionary<string, string> Bodies { get; } = [];

    /// <summary>A status other than 200 for "METHOD path" (a create answers 201).</summary>
    public Dictionary<string, HttpStatusCode> Statuses { get; } = [];

    public Dictionary<string, string> Answers { get; } = new()
    {
        ["/api/erp-masterdata/companies"] = """
            [ { "code": "HQ", "nameEn": "Nile Press", "nameAr": "دار النيل" } ]
            """,
        ["/api/erp-finance/accounts/HQ"] = "[]",
        ["/api/erp-finance/reconciliation/HQ/bank-rules"] = "[]",
        ["/api/erp-finance/currencies/HQ"] = "[]",
    };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath.TrimEnd('/');
        Calls.Add((request.Method.Method, path));
        if (request.Content is not null) Bodies[request.Method.Method + " " + path] = await request.Content.ReadAsStringAsync(cancellationToken);
        return (Answers.TryGetValue(path, out var json)
            ? new HttpResponseMessage(Statuses.GetValueOrDefault(request.Method.Method + " " + path, HttpStatusCode.OK)) { Content = new StringContent(json, Encoding.UTF8, "application/json") }
            : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
