using Ears.Application.Abstractions;
using Ears.Application.Adapters.Vendors;

namespace Ears.Application.Adapters;

public static class VendorAdapters
{
    /// <summary>
    /// All Tier 1 adapters. Adapters that recognise their vendor by ABN come first; name-only adapters last,
    /// so a strong ABN match always wins.
    /// </summary>
    public static IReadOnlyList<IVendorAdapter> All() =>
    [
        new NorthgateMedicalAdapter(),
        new NorthgateAdapter(),
        new BprRecyclingAdapter(),
        new VoltcycleAdapter(),
        new HarboursideEnergyRecoveryAdapter(),
        new SummitThermalAdapter(),
        new RiverbendWasteAdapter(),
    ];
}
