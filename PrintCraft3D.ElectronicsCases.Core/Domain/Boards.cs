namespace PrintCraft3D.ElectronicsCases.Domain;

/// <summary>A kind of connector, with an opening that has room for the plug.</summary>
/// <param name="Up">Height of its middle above the upper side of the board.</param>
public sealed record PortKind(string Name, double Width, double Height, double Up, double Overhang = 0, bool IsRound = false)
{
    public Port At(PortSide side, double along, double? overhang = null, string? name = null, double? up = null) => new() { Name = name ?? Name, Side = side, Along = along, Up = up ?? Up, Width = Width, Height = Height, IsRound = IsRound, Overhang = overhang ?? Overhang };
}

public static class PortKinds
{
    public static readonly PortKind UsbC = new("USB-C", 12.6, 7, 1.6, 1.3), MicroUsb = new("Micro USB", 11.5, 7.5, 1.4, 1.2), MiniUsb = new("Mini USB", 12, 8, 2, 1.2), UsbA = new("USB-A", 15, 8.5, 3.6, 3), UsbDouble = new("USB-A, double", 15.6, 17, 8, 3), UsbB = new("USB-B", 13, 12, 5.6, 6.4),
        Hdmi = new("HDMI", 20, 10.5, 3.3, 1.5), MiniHdmi = new("Mini HDMI", 14.5, 8, 1.7, 1), MicroHdmi = new("Micro HDMI", 11.5, 7.4, 1.7, 1.5), Ethernet = new("Ethernet", 17, 14.6, 6.8, 3), Audio = new("Audio, 3.5 mm", 7.5, 7.5, 3, 2.5, true), Barrel = new("Power jack", 11.6, 11.6, 6.4, 1.6, true),
        Sd = new("Memory card", 13.5, 4.5, -2.6, 2.4), Cable = new("Cable", 6, 6, 5, 0, true), Button = new("Button", 4, 4, 2, .8, true), Light = new("Light, LED of 5 mm", 5.3, 5.3, 3, 0, true), Toggle = new("Switch or push button, 12 mm", 12.3, 12.3, 10, 0, true), Keystone = new("Keystone jack", 14.9, 16.4, 10), Plain = new("Opening", 10, 6, 3);

    public static IReadOnlyList<PortKind> All { get; } = new[] { UsbC, MicroUsb, MiniUsb, UsbA, UsbDouble, UsbB, Hdmi, MiniHdmi, MicroHdmi, Ethernet, Audio, Barrel, Sd, Cable, Button, Light, Toggle, Keystone, Plain };
}

/// <summary>The measures of a known board. Everything that is not about the board stays as it is when a case gets one.</summary>
public sealed record BoardPreset(string Group, string Name, string Description, double Width, double Depth, IReadOnlyList<BoardHole> Holes, double HoleDiameter, double Above, IReadOnlyList<Port> Ports)
{
    public double Bolt { get; init; } = 2.5;
    public double Standoff { get; init; } = 4;
    public double ExtraRight { get; init; }
    public BoardHold Hold { get; init; }

    public Enclosure ApplyTo(Enclosure e) => e with
    {
        Board = Name, BoardWidth = Width, BoardDepth = Depth, BoardThickness = 1.6, Holes = Holes, HoleDiameter = HoleDiameter, Above = Above, Ports = Ports, Bolt = Bolt, Standoff = Standoff, Hold = Hold, ExtraLeft = 0, ExtraRight = ExtraRight, ExtraFront = 0, ExtraBack = 0
    };
}

/// <summary>Common boards, seen from above with their left front corner at zero. Raspberry Pi, Arduino UNO and the ESP32 kit follow the drawings of their makers.</summary>
public static class Boards
{
    const string Pi = "Raspberry Pi", Arduino = "Arduino", Others = "ESP32 and others";
    static BoardHole[] Corners(double width, double depth, double left = 3.5, double front = 3.5) => new BoardHole[] { new(left, front), new(left + width, front), new(left + width, front + depth), new(left, front + depth) };
    static readonly BoardHole[] Large = Corners(58, 49);
    static readonly BoardHole[] Uno = { new(13.97, 2.54), new(66.04, 7.62), new(66.04, 35.56), new(15.24, 50.8) };

    public static IReadOnlyList<BoardPreset> All { get; } = new BoardPreset[]
    {
        new(Pi, "Raspberry Pi 5", "With openings for power, two screens, network, USB, the power button and the memory card.", 85, 56, Large, 2.7, 17, new[]
        {
            PortKinds.UsbC.At(PortSide.Front, 11.2), PortKinds.MicroHdmi.At(PortSide.Front, 25.8, name: "Micro HDMI 1"), PortKinds.MicroHdmi.At(PortSide.Front, 39.2, name: "Micro HDMI 2"), PortKinds.Ethernet.At(PortSide.Right, 10.2),
            PortKinds.UsbDouble.At(PortSide.Right, 29.1, name: "USB 1"), PortKinds.UsbDouble.At(PortSide.Right, 47, name: "USB 2"), PortKinds.Button.At(PortSide.Left, 18.4, name: "Power button"), PortKinds.Sd.At(PortSide.Left, 28)
        }),
        new(Pi, "Raspberry Pi 4 B", "With openings for power, two screens, audio, network, USB and the memory card.", 85, 56, Large, 2.7, 17, new[]
        {
            PortKinds.UsbC.At(PortSide.Front, 11.2), PortKinds.MicroHdmi.At(PortSide.Front, 26, name: "Micro HDMI 1"), PortKinds.MicroHdmi.At(PortSide.Front, 39.5, name: "Micro HDMI 2"), PortKinds.Audio.At(PortSide.Front, 54),
            PortKinds.UsbDouble.At(PortSide.Right, 9, name: "USB 1"), PortKinds.UsbDouble.At(PortSide.Right, 27, name: "USB 2"), PortKinds.Ethernet.At(PortSide.Right, 45.75), PortKinds.Sd.At(PortSide.Left, 28)
        }),
        new(Pi, "Raspberry Pi 3 B+", "With openings for power, a screen, audio, network, USB and the memory card.", 85, 56, Large, 2.75, 17, new[]
        {
            PortKinds.MicroUsb.At(PortSide.Front, 10.6), PortKinds.Hdmi.At(PortSide.Front, 32), PortKinds.Audio.At(PortSide.Front, 53.5), PortKinds.Ethernet.At(PortSide.Right, 10.25),
            PortKinds.UsbDouble.At(PortSide.Right, 29, name: "USB 1"), PortKinds.UsbDouble.At(PortSide.Right, 47, name: "USB 2"), PortKinds.Sd.At(PortSide.Left, 28)
        }),
        new(Pi, "Raspberry Pi Zero 2 W", "A flat case with openings for a screen, USB, power and the memory card.", 65, 30, Corners(58, 23), 2.7, 9, new[]
        {
            PortKinds.MiniHdmi.At(PortSide.Front, 12.4), PortKinds.MicroUsb.At(PortSide.Front, 41.4, name: "USB"), PortKinds.MicroUsb.At(PortSide.Front, 54, name: "Power"), PortKinds.Sd.At(PortSide.Left, 17, up: 1)
        }),
        new(Pi, "Raspberry Pi Pico", "With an opening for USB. Its pins may point up, or down with higher posts.", 51, 21, Corners(47, 11.4, 2, 4.8), 2.1, 9, new[] { PortKinds.MicroUsb.At(PortSide.Left, 10.5) }) { Bolt = 2 },
        new(Arduino, "Arduino UNO R3", "With openings for USB and power.", 68.6, 53.3, Uno, 3.2, 13, new[] { PortKinds.UsbB.At(PortSide.Left, 38), PortKinds.Barrel.At(PortSide.Left, 7.6) }) { Bolt = 3 },
        new(Arduino, "Arduino Mega 2560", "With openings for USB and power.", 101.6, 53.3, Uno.Append(new(90.17, 50.8)).Append(new(96.52, 2.54)).ToArray(), 3.2, 13, new[] { PortKinds.UsbB.At(PortSide.Left, 38), PortKinds.Barrel.At(PortSide.Left, 7.6) }) { Bolt = 3 },
        new(Arduino, "Arduino Nano", "Clips hold it, with its pins down.", 43.2, 17.8, Array.Empty<BoardHole>(), 1.6, 8, new[] { PortKinds.MiniUsb.At(PortSide.Left, 8.9) }) { Hold = BoardHold.Clips, Standoff = 10 },
        new(Others, "ESP32-DevKitC V4", "Clips hold it, with its pins down and room for the antenna.", 48.3, 27.9, Array.Empty<BoardHole>(), 3.2, 8, new[] { PortKinds.MicroUsb.At(PortSide.Left, 13.95) }) { Hold = BoardHold.Clips, Standoff = 10, ExtraRight = 7 },
        new(Others, "Board of 70 × 50 mm", "A start for a board of your own, with four holes and an opening for a cable.", 70, 50, Corners(64, 44, 3, 3), 3.2, 15, new[] { PortKinds.Cable.At(PortSide.Back, 35) }) { Bolt = 3 }
    };

    public static BoardPreset Of(string name) => All.Single(b => b.Name == name);
}
