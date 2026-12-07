using ECommerce.Domain.Enums;

namespace ECommerce.Infrastructure.Data.Seeder;

internal static class DemoCatalogData
{
    internal static IReadOnlyList<Family> Families { get; } =
    [
        new("Computers & Laptops",
        [
            new("Laptops",
            [
                new("Apple", "Apple MacBook Air 13-inch (M3)", 3299m, 4, "A lightweight fanless Mac for campus work, writing, and editing on the go."),
                new("Lenovo", "Lenovo ThinkPad X1 Carbon Gen 12", 4899m, 3, "A compact business notebook with a TrackPoint and room for desk-side docking."),
                new("ASUS", "ASUS Zenbook 14 OLED (UX3405)", 2799m, 5, "A portable Windows notebook with an OLED display suited to media and creative work.")
            ]),
            new("Desktop PCs",
            [
                new("Apple", "Apple Mac mini (M2)", 1699m, 3, "A compact macOS desktop for pairing with an existing display, keyboard, and mouse."),
                new("Dell", "Dell OptiPlex 7010 Micro", 1499m, 4, "A small office PC for shared desks and workspaces with limited space."),
                new("Lenovo", "Lenovo ThinkCentre M70q Gen 4", 1399m, 2, "A tiny business desktop that fits beside a display or under a desk.", ProductStatus.Inactive)
            ]),
            new("Monitors",
            [
                new("Dell", "Dell UltraSharp U2723QE", 1399m, 4, "A 27-inch 4K desktop display with USB-C connectivity for a tidy workstation."),
                new("LG", "LG 27GP850-B", 949m, 5, "A QHD gaming monitor built for smooth motion and everyday desktop use."),
                new("ASUS", "ASUS ProArt PA278QV", 849m, 3, "A QHD monitor with an adjustable stand for photo, design, and office work.")
            ])
        ]),
        new("Smartphones & Tablets",
        [
            new("Smartphones",
            [
                new("Apple", "Apple iPhone 15", 2199m, 6, "An iOS phone with USB-C charging and a dual-camera system for everyday photos."),
                new("Samsung", "Samsung Galaxy S24", 1999m, 6, "A compact Galaxy handset for Android apps, mobile photography, and daily messaging."),
                new("Google", "Google Pixel 8", 1699m, 4, "An Android phone with Google's camera tools and a compact, rounded design.")
            ]),
            new("Tablets",
            [
                new("Apple", "Apple iPad Air 11-inch (M2)", 1899m, 4, "A slim iPad for sketching, reading, and switching between study apps."),
                new("Samsung", "Samsung Galaxy Tab S9", 1799m, 4, "An Android tablet with an AMOLED screen and S Pen support for notes and drawing."),
                new("Lenovo", "Lenovo Tab P12", 999m, 3, "A large-screen Android tablet for watching video, reading, and taking class notes.")
            ]),
            new("Smartwatches",
            [
                new("Apple", "Apple Watch Series 9", 1099m, 3, "An iPhone companion for activity tracking, workouts, and wrist notifications.", ProductStatus.Inactive),
                new("Samsung", "Samsung Galaxy Watch6", 649m, 4, "A rounded Wear OS watch for exercise tracking and phone notifications."),
                new("Garmin", "Garmin Venu 3", 1199m, 3, "An AMOLED GPS smartwatch for exercise sessions, recovery, and daily activity.")
            ])
        ]),
        new("Computer Components",
        [
            new("Processors",
            [
                new("AMD", "AMD Ryzen 5 7600", 549m, 5, "A six-core AM5 processor suited to a balanced gaming or home desktop build."),
                new("AMD", "AMD Ryzen 7 7800X3D", 1049m, 3, "An AM5 processor with 3D V-Cache for builds focused on gaming performance."),
                new("Intel", "Intel Core i5-14600K", 799m, 4, "An unlocked Intel desktop processor for gaming and mixed everyday workloads.")
            ]),
            new("Graphics Cards",
            [
                new("ASUS", "ASUS Dual GeForce RTX 4060 OC Edition 8GB", 999m, 4, "A dual-fan graphics card for compact gaming PCs and 1080p play."),
                new("Sapphire", "Sapphire PULSE Radeon RX 7800 XT", 1549m, 3, "A Radeon graphics card for QHD gaming and higher-resolution textures."),
                new("MSI", "MSI GeForce RTX 4070 SUPER 12G VENTUS 2X OC", 1999m, 3, "A dual-fan GeForce board for QHD gaming and GPU-accelerated creative apps.")
            ]),
            new("Motherboards",
            [
                new("MSI", "MSI MAG B650 TOMAHAWK WIFI", 649m, 3, "An AM5 ATX board for DDR5 builds with built-in wireless networking."),
                new("ASUS", "ASUS TUF GAMING B760-PLUS WIFI", 569m, 3, "An Intel ATX board for a DDR5 gaming build with onboard Wi-Fi."),
                new("Gigabyte", "Gigabyte B650 AORUS ELITE AX", 629m, 3, "An AM5 board with wireless networking and M.2 storage options.")
            ]),
            new("RAM",
            [
                new("Corsair", "Corsair Vengeance 32GB DDR5-6000", 329m, 6, "A desktop DDR5 kit for multitasking and recent gaming platforms."),
                new("Kingston", "Kingston FURY Beast 32GB DDR5-5600", 299m, 5, "A DDR5 desktop memory kit for a workstation or general-purpose PC upgrade."),
                new("G.SKILL", "G.SKILL Ripjaws V 16GB DDR4-3200", 139m, 4, "A DDR4 kit for upgrading a compatible older desktop.", ProductStatus.Inactive)
            ]),
            new("Storage",
            [
                new("Samsung", "Samsung 990 PRO 1TB", 329m, 6, "An M.2 NVMe SSD for a fast system drive in a compatible desktop or laptop."),
                new("Western Digital", "WD_BLACK SN850X 2TB", 499m, 5, "An NVMe SSD with room for a sizable game library and application installs."),
                new("Crucial", "Crucial MX500 1TB", 229m, 4, "A 2.5-inch SATA SSD for adding solid-state storage to older hardware.")
            ]),
            new("Power Supplies",
            [
                new("Corsair", "Corsair RM750x", 349m, 4, "A modular ATX power supply with detachable cables for a midrange desktop build."),
                new("Seasonic", "Seasonic FOCUS GX-850", 429m, 3, "A modular desktop PSU for systems that need extra graphics card power headroom."),
                new("be quiet!", "be quiet! Pure Power 12 M 650W", 299m, 4, "A modular 650-watt PSU for mainstream builds with a focus on quiet operation.")
            ])
        ]),
        new("Gaming",
        [
            new("Gaming Consoles",
            [
                new("Sony", "Sony PlayStation 5 Slim", 1499m, 4, "A compact PS5 console for living-room play and the PlayStation game library."),
                new("Microsoft", "Microsoft Xbox Series X", 1599m, 3, "A home Xbox console with a disc drive and support for compatible earlier Xbox titles."),
                new("Nintendo", "Nintendo Switch - OLED Model", 1199m, 5, "A hybrid console with an OLED handheld display and TV play through the dock.")
            ]),
            new("Controllers",
            [
                new("Sony", "Sony DualSense Wireless Controller", 219m, 6, "A PS5 controller with haptic feedback and adaptive triggers in supported games."),
                new("Microsoft", "Microsoft Xbox Wireless Controller", 189m, 6, "A wireless gamepad for Xbox and compatible Windows PCs."),
                new("Nintendo", "Nintendo Switch Pro Controller", 229m, 4, "A full-size wireless controller for longer Switch play sessions.")
            ]),
            new("Gaming Accessories",
            [
                new("Logitech", "Logitech G29 Driving Force", 869m, 2, "A force-feedback racing wheel and pedal set for supported PlayStation and PC titles."),
                new("Elgato", "Elgato Stream Deck MK.2", 449m, 3, "A programmable button pad for streaming controls and desktop shortcuts."),
                new("HyperX", "HyperX ChargePlay Duo for PS5", 109m, 3, "A dock for charging two DualSense controllers between play sessions.", ProductStatus.Inactive)
            ])
        ]),
        new("Peripherals & Accessories",
        [
            new("Keyboards",
            [
                new("Logitech", "Logitech MX Keys S", 279m, 4, "A low-profile wireless keyboard for shared desks and multi-device workflows."),
                new("Keychron", "Keychron K2", 259m, 5, "A compact mechanical keyboard that keeps arrow and function keys within reach."),
                new("Razer", "Razer BlackWidow V4 75%", 499m, 3, "A compact mechanical gaming keyboard with a customizable switch setup.")
            ]),
            new("Mice",
            [
                new("Logitech", "Logitech MX Master 3S", 299m, 5, "A sculpted wireless mouse with a fast scroll wheel for document and spreadsheet work."),
                new("Razer", "Razer DeathAdder V3", 219m, 4, "A lightweight wired mouse with an ergonomic right-handed shape for gaming."),
                new("Logitech", "Logitech G305 LIGHTSPEED", 149m, 6, "A compact battery-powered wireless mouse for desktop gaming and travel.")
            ]),
            new("Headphones",
            [
                new("Sony", "Sony WH-1000XM5", 899m, 4, "Wireless over-ear headphones with active noise cancellation for commuting and work."),
                new("Bose", "Bose QuietComfort Ultra Headphones", 1199m, 3, "Wireless noise-cancelling over-ear headphones for frequent travel."),
                new("Sennheiser", "Sennheiser HD 560S", 519m, 3, "Wired open-back headphones for listening in a quiet room.")
            ]),
            new("Speakers",
            [
                new("Edifier", "Edifier R1280DB", 349m, 4, "A powered bookshelf speaker pair for a desk, turntable setup, or small room."),
                new("JBL", "JBL Flip 6", 299m, 5, "A portable Bluetooth speaker for music at home and outdoors."),
                new("Logitech", "Logitech Z407", 279m, 3, "A desktop speaker system with a separate subwoofer and wireless control dial.")
            ]),
            new("Webcams",
            [
                new("Logitech", "Logitech C920s HD Pro Webcam", 199m, 6, "A USB webcam with a privacy shutter for lessons, meetings, and video calls."),
                new("Elgato", "Elgato Facecam MK.2", 399m, 3, "A USB camera for desk-based streaming and video with adjustable image controls."),
                new("Razer", "Razer Kiyo Pro", 329m, 2, "A USB streaming camera with an adjustable field of view.", ProductStatus.Inactive)
            ]),
            new("Chargers",
            [
                new("Anker", "Anker 735 Charger (GaNPrime 65W)", 169m, 6, "A compact multiport adapter for charging a phone and other compatible devices."),
                new("UGREEN", "UGREEN Nexode 65W USB-C Charger", 139m, 6, "A travel-friendly charger for USB-C phones, tablets, and compatible notebooks."),
                new("Apple", "Apple 20W USB-C Power Adapter", 69m, 8, "A single-port USB-C wall adapter for compatible Apple mobile devices.")
            ])
        ]),
        new("TV & Home Entertainment",
        [
            new("Televisions",
            [
                new("LG", "LG OLED C3 55-inch", 3199m, 2, "A 55-inch OLED television for films, streaming, and console gaming."),
                new("Samsung", "Samsung S90C 55-inch OLED", 3299m, 2, "A 55-inch smart OLED television for living-room movie and gaming setups."),
                new("Sony", "Sony BRAVIA XR A80L 55-inch", 3499m, 2, "A 55-inch OLED TV with Google TV for a compact home theater.")
            ]),
            new("Soundbars",
            [
                new("Sonos", "Sonos Beam (Gen 2)", 1199m, 3, "A compact television soundbar that also works with the Sonos multiroom system."),
                new("Samsung", "Samsung HW-Q990C", 2499m, 2, "A surround package with a soundbar, subwoofer, and rear speakers."),
                new("Bose", "Bose Smart Soundbar 600", 1249m, 3, "A slim soundbar for adding clearer dialogue and streaming audio to a TV setup.")
            ]),
            new("Projectors",
            [
                new("Epson", "Epson Home Cinema 2350", 2499m, 2, "A home theater projector for a larger image than a typical living-room TV."),
                new("BenQ", "BenQ TH685P", 1899m, 2, "A living-room projector aimed at big-screen console play and movies.", ProductStatus.Inactive),
                new("XGIMI", "XGIMI HORIZON Pro", 2999m, 2, "An all-in-one 4K projector for movie nights with flexible room placement.")
            ])
        ])
    ];

    internal sealed record Family(string Name, IReadOnlyList<Department> Departments);
    internal sealed record Department(string Name, IReadOnlyList<Item> Items);
    internal sealed record Item(string Brand, string Name, decimal Price, int MinimumStock, string Description,
        ProductStatus Status = ProductStatus.Active);
}
