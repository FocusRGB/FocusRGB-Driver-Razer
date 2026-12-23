using System.Text.Json;
using FocusRgb.Driver.Razer.Devices.Keyboards;

namespace FocusRgb.Driver.Razer
{
    internal static class Settings
    {
        public static BlackWidowV4 Load(string? directory, TextWriter log)
        {
            if (string.IsNullOrWhiteSpace(directory))
            {
                return new(false);
            }

            var iso = false;
            try
            {
                var file = new FileInfo(Path.Combine(directory, "settings.json"));
                if (file.Exists)
                {
                    if (file.Length > 1024 * 1024)
                    {
                        throw new JsonException();
                    }
                    using var json = JsonDocument.Parse(File.ReadAllBytes(file.FullName));
                    if (json.RootElement.TryGetProperty("layout", out var value))
                    {
                        iso = value.GetString() switch
                        {
                            "ansi" => false,
                            "iso" => true,
                            _ => throw new JsonException()
                        };
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
            {
                log.WriteLine("Invalid or unreadable keyboard layout. Using ansi.");
            }

            return new(iso);
        }
    }
}
