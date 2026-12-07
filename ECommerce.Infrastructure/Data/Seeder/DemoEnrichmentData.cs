using ECommerce.Domain.Enums;

namespace ECommerce.Infrastructure.Data.Seeder;

internal static class DemoEnrichmentData
{
    private static readonly IReadOnlyDictionary<string, string> SetupNotes = new Dictionary<string, string>
    {
        ["Laptops"] = "Check the keyboard layout and charging adapter for the intended region.",
        ["Desktop PCs"] = "Check the display connector and whether a monitor and input devices are included.",
        ["Monitors"] = "Match the video input, mounting pattern, and desired refresh rate to your setup.",
        ["Smartphones"] = "Confirm regional mobile network bands and SIM support.",
        ["Tablets"] = "Check stylus and keyboard compatibility by generation.",
        ["Smartwatches"] = "Confirm phone compatibility and available health features in your region.",
        ["Processors"] = "Check motherboard socket, firmware support, and cooling requirements.",
        ["Graphics Cards"] = "Check case clearance, slot space, and the power supply connectors.",
        ["Motherboards"] = "Match the CPU socket, memory generation, and case form factor.",
        ["RAM"] = "Match the memory generation and verify the supported kit speed for your board.",
        ["Storage"] = "Check the drive interface and physical format before installation.",
        ["Power Supplies"] = "Check case fit and match the connectors to the motherboard and graphics card.",
        ["Gaming Consoles"] = "Check the intended game format and the television's HDMI inputs.",
        ["Controllers"] = "Confirm platform compatibility and the supported connection modes.",
        ["Gaming Accessories"] = "Check the supported console or host device before purchase.",
        ["Keyboards"] = "Confirm the key layout and available connection methods for your workstation.",
        ["Mice"] = "Check the preferred grip and whether the host needs a USB receiver or cable.",
        ["Headphones"] = "Check the wired or wireless connection requirements and fit for extended use.",
        ["Speakers"] = "Check available audio inputs and the space for the speaker setup.",
        ["Webcams"] = "Check the USB connection and monitor or tripod mounting position.",
        ["Chargers"] = "Match the connector, charging protocol, and cable to the device.",
        ["Televisions"] = "Check the stand dimensions, viewing distance, and inputs for source devices.",
        ["Soundbars"] = "Check the TV audio output and room for any separate speakers.",
        ["Projectors"] = "Check throw distance, screen size, and ambient light before choosing placement."
    };

    internal static int OpeningStock(int ordinal, int threshold, ProductStatus status) =>
        status != ProductStatus.Active || ordinal % 9 == 0 ? 0
        : ordinal % 4 == 0 ? threshold
        : threshold + 6 + ordinal % 17;

    internal static IEnumerable<(string Name, string Value)> Specifications(DemoCatalogData.Item item, string department)
    {
        yield return ("Brand", item.Brand);
        yield return ("Model", item.Name);
        yield return ("Product type", department);
        yield return ("Typical use", item.Description);
        yield return ("Setup consideration", SetupNotes[department]);
        yield return ("Specification source", "Illustrative demo listing. Confirm technical details with the manufacturer.");
    }

    internal static IReadOnlyList<Promotion> Promotions { get; } =
    [
        new("Demo - Galaxy S24 launch offer", DiscountType.FixedAmount, 120m, -1, 21, true, Product: "Samsung Galaxy S24"),
        new("Demo - Monitor refresh", DiscountType.Percentage, 8m, -1, 14, true, Category: "Monitors"),
        new("Demo - Headphone weekend", DiscountType.Percentage, 12m, 7, 9, true, Product: "Sony WH-1000XM5"),
        new("Demo - Past storewide offer", DiscountType.FixedAmount, 20m, -21, -7, true),
        new("Demo - Disabled storewide offer", DiscountType.Percentage, 5m, -1, 21, false)
    ];

    internal sealed record Promotion(string Name, DiscountType Type, decimal Value, int StartDays, int EndDays,
        bool Active, string? Product = null, string? Category = null);
}
