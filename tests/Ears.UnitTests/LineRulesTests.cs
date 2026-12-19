using Ears.Application.Extraction;
using Ears.Domain.Invoices;

namespace Ears.UnitTests;

public class LineRulesTests
{
    [Theory]
    [InlineData("4/08/2026 - Fuel Levy 8 %", 3.60, LineType.Charge)]
    [InlineData("Bin / Pallet Washing", 65.60, LineType.Charge)]
    [InlineData("TRANSPORT CHARGE (TRAY TRUCK/VAN)", 197.00, LineType.Charge)]
    [InlineData("1.00 x Deliver 30M Bin (HL)", 0.00, LineType.Charge)]
    [InlineData("3.00 x Service Declined 30m Bin", 750.00, LineType.Charge)]
    [InlineData("Service Attempted - Bin Empty/Unavailable", null, LineType.Note)]
    [InlineData("Continued...", 14169.15, LineType.Subtotal)]
    [InlineData("Receive 240L Clinical Waste Bin", 355.71, LineType.Service)]
    [InlineData("3.00 x Clear 30M Bin (HL)", 750.00, LineType.Service)]
    [InlineData("August 2026 Waste Disposal - 8.25 tonnes at $167.44 per tonne", 1381.38, LineType.Service)]
    public void Classifies_lines(string description, double? amount, LineType expected)
    {
        var line = new InvoiceLine { Description = description, AmountExGst = amount is { } a ? (decimal)a : null };
        LineRules.Enrich(line);
        Assert.Equal(expected, LineRules.Classify(line));
    }

    [Theory]
    [InlineData("4/08/2026 - 3 x BAG - Plastic", 3.0, "BAG", null, null)]
    [InlineData("7/08/2026 - 2 x 1100G - Old Corrugated Cardboard", 2.0, "1100G", null, "1100G")]
    [InlineData("3.00 x Clear 30M Bin (HL)", 3.0, "EA", null, "30M")]
    [InlineData("August 2026 Waste Disposal - 8.25 tonnes at $167.44 per tonne", 8.25, "t", 8250.0, null)]
    [InlineData("CLEAR: SIZE 1 BIN-GENERAL WASTE", null, null, null, "SIZE1")]
    public void Reads_quantities_and_bin_sizes_from_the_description(string description, double? qty, string? uom, double? kg, string? bin)
    {
        var line = new InvoiceLine { Description = description };
        LineRules.Enrich(line);
        Assert.Equal(qty is { } q ? (decimal)q : null, line.Quantity);
        Assert.Equal(uom, line.Uom);
        Assert.Equal(kg is { } k ? (decimal)k : null, line.WeightKg);
        Assert.Equal(bin, line.BinSize);
    }

    [Fact]
    public void Converts_tonnes_and_kilograms_in_the_unit_column_to_weight()
    {
        var tonnes = new InvoiceLine { Description = "Cytotoxic", Quantity = 1.612m, Uom = "Metric Tons" };
        var kg = new InvoiceLine { Description = "E-WASTE (PER KG)", Quantity = 612m, Uom = "KG" };
        LineRules.Enrich(tonnes);
        LineRules.Enrich(kg);
        Assert.Equal(1612m, tonnes.WeightKg);
        Assert.Equal("t", tonnes.Uom);
        Assert.Equal(612m, kg.WeightKg);
    }

    [Fact]
    public void Takes_the_service_date_from_the_start_of_the_description()
    {
        var line = new InvoiceLine { Description = "14/08/2026 - 2 x 1100G - Old Corrugated Cardboard" };
        LineRules.Enrich(line);
        Assert.Equal(new DateOnly(2026, 8, 14), line.ServiceDate);
    }
}
