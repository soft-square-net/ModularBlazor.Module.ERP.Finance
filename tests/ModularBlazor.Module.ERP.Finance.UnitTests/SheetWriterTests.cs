using ModularBlazor.Module.ERP.Finance.UseCases.Accounts;
using ModularBlazor.Module.ERP.Finance.UseCases.Reports;

namespace ModularBlazor.Module.ERP.Finance.UnitTests;

public class SheetWriterTests
{
    [Fact]
    public void WhatIsWrittenReadsBack()
    {
        var file = SheetWriter.Write(
            [["1101", "النقدية <&>"], [1250.5m, null, new DateOnly(2027, 3, 1), "=1+1"]], rightToLeft: true);

        var rows = SheetReader.Read(file);

        rows[0].ShouldBe(["1101", "النقدية <&>"]);
        rows[1].ShouldBe(["1250.5", "", "2027-03-01", "=1+1"]);
    }
}
