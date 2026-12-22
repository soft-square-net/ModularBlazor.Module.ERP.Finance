namespace ModularBlazor.Module.ERP.Finance.UseCases.Sales;

/// <summary>The QR code ETA wants on a printed e-invoice: it holds the document's address on ETA's portal.</summary>
public static class EtaQr
{
    /// <returns>SVG markup (black on white, with the quiet zone), made here, with nothing from outside in it.</returns>
    public static string Svg(string url)
    {
        using var data = new QRCoder.QRCodeGenerator().CreateQrCode(url, QRCoder.QRCodeGenerator.ECCLevel.M);
        return new QRCoder.SvgQRCode(data).GetGraphic(4, "#000000", "#ffffff", drawQuietZones: true);
    }
}
