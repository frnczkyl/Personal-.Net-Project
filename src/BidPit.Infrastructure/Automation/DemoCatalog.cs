namespace BidPit.Infrastructure.Automation;

public record CatalogEntry(
    string Title,
    string CategorySlug,
    string Description,
    decimal StartingPrice,
    decimal? ReservePrice,
    string SellerName,
    string ImageSeed);

/// <summary>
/// The demo lots. Deliberately specific rather than "Test Item 1" — a reviewer
/// spends about ninety seconds here, and placeholder junk spends all of it.
/// </summary>
public static class DemoCatalog
{
    public static readonly (string Slug, string Name)[] Categories =
    [
        ("cameras", "Cameras & Optics"),
        ("watches", "Watches"),
        ("audio", "Audio"),
        ("furniture", "Design & Furniture"),
        ("instruments", "Instruments"),
    ];

    public static readonly CatalogEntry[] Lots =
    [
        new("Leica M6 Classic, 0.72x finder", "cameras",
            "1994 body in chrome. Meter accurate, rangefinder recently calibrated. Light brassing at the strap lugs, glass clean with no separation or haze.",
            900m, 1_450m, "Northfield Camera Co.", "leica-m6"),

        new("Hasselblad 500C/M with 80mm Planar", "cameras",
            "Complete kit: body, A12 back, waist-level finder, 80mm f/2.8 CF. Shutter fires accurately at all speeds. Foam seals replaced last year.",
            600m, 950m, "Northfield Camera Co.", "hasselblad-500"),

        new("Nikon F3HP, chrome", "cameras",
            "Professional body with high-eyepoint finder. Honest wear consistent with working use. Meter and shutter both dead accurate.",
            180m, null, "Ruth Kalani", "nikon-f3"),

        new("Seiko 6139-6002 'Pogue', 1974", "watches",
            "Yellow dial automatic chronograph, unpolished case with sharp lines. Running strong, chronograph resets clean. Original bracelet included.",
            750m, 1_100m, "Halberd Watch Works", "seiko-pogue"),

        new("Omega Seamaster 300, 1965 reference", "watches",
            "Service dial, correct hands. Movement serviced eighteen months ago with paperwork. Bezel insert shows even fade.",
            2_400m, 3_800m, "Halberd Watch Works", "omega-seamaster"),

        new("Cartier Tank Must, steel on strap", "watches",
            "Quartz movement, recent battery. Sapphire crystal unmarked. Deployant buckle, box and outer card present.",
            1_200m, null, "Estate of M. Devereux", "cartier-tank"),

        new("Quad ESL-57 electrostatic speakers, pair", "audio",
            "Panels rebuilt by a specialist in 2021 and biased correctly. Original grilles, one small dent to the rear cage. Sound is exactly what you hope for.",
            1_100m, 1_800m, "Fenwick Audio Salvage", "quad-esl"),

        new("Technics SL-1200MK2, serviced", "audio",
            "Full service: new pitch fader, rebuilt tonearm bearings, fresh RCA leads. Platter runs dead steady against a strobe.",
            450m, null, "Fenwick Audio Salvage", "technics-1200"),

        new("Marantz 2270 receiver", "audio",
            "Recapped power supply, all lamps replaced with warm-white LEDs. Wood case refinished. Both channels strong and balanced.",
            550m, 800m, "Fenwick Audio Salvage", "marantz-2270"),

        new("Eames lounge chair and ottoman, 1970s", "furniture",
            "Rosewood shells with original black leather. Cushions firm, no cracks to the veneer. Shock mounts intact and sound.",
            2_800m, 4_200m, "Verity Salvage & Co.", "eames-lounge"),

        new("Poul Henningsen PH5 pendant", "furniture",
            "Original Louis Poulsen production in matte white. Complete shade set, no dents. Rewired to current standards.",
            320m, null, "Verity Salvage & Co.", "ph5-pendant"),

        new("Hans Wegner CH24 Wishbone chairs, set of four", "furniture",
            "Oak frames with original paper cord seats. Cord is taut on all four. Light patina, one chair with a repaired stretcher.",
            1_400m, 2_000m, "Verity Salvage & Co.", "wishbone-chairs"),

        new("Fender Precision Bass, 1978", "instruments",
            "Natural ash body, maple neck. Original pickups and pots, frets at roughly seventy percent. Plays low and clean with no dead spots.",
            1_600m, 2_400m, "Bracken Street Instruments", "fender-precision"),

        new("Rhodes Mark I Stage 73", "instruments",
            "Tines aligned and voiced, new grommets throughout. Action set up evenly across the keyboard. Legs and sustain pedal included.",
            1_300m, null, "Bracken Street Instruments", "rhodes-mk1"),

        new("Selmer Mark VI tenor saxophone, 1962", "instruments",
            "Original lacquer at about sixty percent. Full repad two years ago, action fast and even. Case is a later replacement.",
            4_500m, 7_000m, "Bracken Street Instruments", "selmer-mkvi"),
    ];

    /// <summary>
    /// Names the market-maker bids under. Labelled as automated in the UI rather than
    /// dressed up as real users.
    /// </summary>
    public static readonly string[] BotBidders =
    [
        "auto_harbourline", "auto_gable", "auto_westmere", "auto_pellham",
        "auto_stonecrop", "auto_ferris", "auto_lindqvist", "auto_marrow",
    ];
}
