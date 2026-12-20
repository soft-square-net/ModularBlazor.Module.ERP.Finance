using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.Shell;

// Default settings of this client module: read by the WebApi's client-modules core module when the file is uploaded.
// Open to every signed-in user: what each one may do is decided by the API (erp-finance.* permissions in the user's
// tenant), and the page shows its answer.
[assembly: ClientModule(Name = "Finance", Layout = "default", RoutePrefixes = new[] { "erp-finance" },
    Dependencies = new[] { "ModularBlazor.Module.ERP.Finance.Client" }, Styles = new[] { "erp-finance.css" })]

// Its entry in the main menu. The title is English; i18n/ar.json translates it.
[assembly: MenuLink("erp-finance", "Finance", "erp-finance", Icon = "notebook-pen", Order = 51)]
