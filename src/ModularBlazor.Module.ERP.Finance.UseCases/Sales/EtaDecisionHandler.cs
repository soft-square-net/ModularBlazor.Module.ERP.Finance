using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Finance.Core.SalesAggregate;

namespace ModularBlazor.Module.ERP.Finance.UseCases.Sales;

/// <summary>
/// Keeps on a posted invoice or credit note where the tax authority left it: valid (with ETA's id and the address the printed QR code
/// holds), rejected (with the reasons) or cancelled. A document this module does not have, or that is not posted, is ignored; the handler never saves.
/// </summary>
public sealed class EtaDocumentDecidedHandler(IRepository<SalesDocument> documents) : IIntegrationEventHandler
{
    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        var d = envelope.DataAs<EtaDocumentDecided>();
        var document = await documents.FirstOrDefaultAsync(new SalesDocumentByNumberSpec(d.CompanyCode.Trim().ToUpperInvariant(), d.DocumentNumber), ct);
        if (document is not { Status: SalesStatus.Posted }) return;
        if (document.RecordEta(d.Status, d.EtaUuid, d.EtaLongId, d.ShareUrl, d.Reasons, d.DecidedAt)) await documents.UpdateAsync(document, ct);
    }
}
