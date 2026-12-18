using System.Globalization;
using FocusRgb.Contracts;

namespace FocusRgb.Driver.Razer.Devices.Keyboards
{
    internal sealed class BlackWidowV4
    {
        internal sealed record Pixel(int Index, string Label, int X, int Y);

        private static readonly Pixel[] Keys =
        [
            new(1, "M6", 1, 1), new(2, "Esc", 2, 1), new(4, "F1", 4, 1),
            new(5, "F2", 5, 1), new(6, "F3", 6, 1), new(7, "F4", 7, 1),
            new(8, "F5", 9, 1), new(9, "F6", 10, 1), new(10, "F7", 11, 1),
            new(11, "F8", 12, 1), new(12, "F9", 13, 1), new(13, "F10", 14, 1),
            new(14, "F11", 15, 1), new(15, "F12", 16, 1), new(16, "Print Screen", 17, 1),
            new(17, "Scroll Lock", 18, 1), new(18, "Pause Break", 19, 1), new(19, "Rewind", 20, 1),
            new(20, "Pause", 21, 1), new(21, "Skip", 22, 1), new(22, "Mute", 23, 1),

            new(24, "M5", 1, 2), new(25, "`", 2, 2), new(26, "1", 3, 2),
            new(27, "2", 4, 2), new(28, "3", 5, 2), new(29, "4", 6, 2),
            new(30, "5", 7, 2), new(31, "6", 8, 2), new(32, "7", 9, 2),
            new(33, "8", 10, 2), new(34, "9", 11, 2), new(35, "0", 12, 2),
            new(36, "-", 13, 2), new(37, "+", 14, 2), new(38, "Backspace", 15, 2),
            new(39, "Insert", 17, 2), new(40, "Home", 18, 2), new(41, "Page Up", 19, 2),
            new(42, "NumLock", 20, 2), new(43, "Num /", 21, 2), new(44, "Num *", 22, 2),
            new(45, "Num -", 23, 2),

            new(47, "M4", 1, 3), new(48, "Tab", 2, 3), new(49, "Q", 3, 3),
            new(50, "W", 4, 3), new(51, "E", 5, 3), new(52, "R", 6, 3),
            new(53, "T", 7, 3), new(54, "Y", 8, 3), new(55, "U", 9, 3),
            new(56, "I", 10, 3), new(57, "O", 11, 3), new(58, "P", 12, 3),
            new(59, "[", 13, 3), new(60, "]", 14, 3), new(61, "\\", 15, 3),
            new(62, "Del", 17, 3), new(63, "End", 18, 3), new(64, "Page Down", 19, 3),
            new(65, "Num 7", 20, 3), new(66, "Num 8", 21, 3), new(67, "Num 9", 22, 3),
            new(68, "Num +", 23, 3),

            new(70, "M3", 1, 4), new(71, "CapsLock", 2, 4), new(72, "A", 3, 4),
            new(73, "S", 4, 4), new(74, "D", 5, 4), new(75, "F", 6, 4),
            new(76, "G", 7, 4), new(77, "H", 8, 4), new(78, "J", 9, 4),
            new(79, "K", 10, 4), new(80, "L", 11, 4), new(81, ";", 12, 4),
            new(82, "'", 13, 4), new(83, "ISO_#", 14, 4), new(84, "Enter", 15, 4),
            new(88, "Num 4", 20, 4), new(89, "Num 5", 21, 4), new(90, "Num 6", 22, 4),

            new(93, "M2", 1, 5), new(94, "Left Shift", 2, 5), new(95, "ISO_<", 3, 5),
            new(96, "Z", 4, 5), new(97, "X", 5, 5), new(98, "C", 6, 5),
            new(99, "V", 7, 5), new(100, "B", 8, 5), new(101, "N", 9, 5),
            new(102, "M", 10, 5), new(103, ",", 11, 5), new(104, ".", 12, 5),
            new(105, "/", 13, 5), new(107, "Right Shift", 14, 5), new(109, "Up Arrow", 18, 5),
            new(111, "Num 1", 20, 5), new(112, "Num 2", 21, 5), new(113, "Num 3", 22, 5),
            new(114, "Num Enter", 23, 5),

            new(116, "M1", 1, 6), new(117, "Left Ctrl", 2, 6), new(118, "Left Win", 3, 6),
            new(119, "Left Alt", 4, 6), new(123, "Space", 9, 6), new(127, "Right Alt", 13, 6),
            new(128, "Fn", 14, 6), new(129, "Menu", 15, 6), new(130, "Right Ctrl", 16, 6),
            new(131, "Left Arrow", 17, 6), new(132, "Down Arrow", 18, 6), new(133, "Right Arrow", 19, 6),
            new(135, "Num 0", 20, 6), new(136, "Num .", 22, 6),
        ];

        public Dictionary<string, Pixel[]> Map { get; }
        public DriverZone[] Zones { get; }

        public BlackWidowV4(bool iso)
        {
            Map = new()
            {
                ["keys"] = Keys.Where(key => iso ? key.Index != 61 : key.Index is not (83 or 95)).ToArray(),
                ["underglow"] = Enumerable.Range(0, 9).SelectMany(y => new[]
                {
                    new Pixel(138 + y, $"Underglow Left {y + 1}", 0, y),
                    new Pixel(155 - y, $"Underglow Right {y + 1}", 24, y)
                }).ToArray()
            };
            Zones = Map.Select(zone => new DriverZone
            {
                ZoneId = zone.Key,
                LedCount = zone.Value.Length,
                Leds = zone.Value.Select(p => new DriverLed(p.Index.ToString(CultureInfo.InvariantCulture),
                    p.X / 24.0, p.Y / 8.0, p.Label)).ToArray()
            }).ToArray();
        }
    }
}
