using System.Text.Json;
using FocusRgb.Contracts;
using FocusRgb.Driver.Razer.Devices.Keyboards;
using FocusRgb.Driver.Razer.Protocol;
using Xunit;

namespace FocusRgb.Driver.Razer.Tests
{
    public sealed class DriverTests
    {
        private static CancellationToken Token => TestContext.Current.CancellationToken;

        private static InitializeParameters Selection(string[]? ids) => new()
        {
            ContractVersion = "1.8",
            Host = new() { Name = "test", Version = "1.0.0" },
            SelectedDeviceIds = ids
        };

        [Fact]
        public async Task InitializeAsync_DiscoversKeyboard_WhenBlackWidowV4Selected()
        {
            using var driver = FakeHid.Driver(new FakeHid());
            var result = await driver.InitializeAsync(Selection(["blackwidow-v4"]), Token);
            Assert.Equal("1.8", result.ContractVersion);
            Assert.Single((await driver.ListDriverDevicesAsync(Token)).Devices);
        }

        [Theory]
        [InlineData(null)]
        [InlineData((object)new string[0])]
        [InlineData((object)new[] { "blackwidow-v4", "blackwidow-v4" })]
        [InlineData((object)new[] { "unknown" })]
        [InlineData((object)new[] { "blackwidow-v4", "unknown" })]
        public async Task InitializeAsync_RejectsBeforeEnumeration_WhenSelectionInvalid(string[]? ids)
        {
            var enumerated = false;
            using var driver = new RazerDriver(new(false), () =>
            {
                enumerated = true;
                return [];
            }, _ => throw new InvalidOperationException());
            await Assert.ThrowsAsync<JsonException>(() => driver.InitializeAsync(Selection(ids), Token));
            Assert.False(enumerated);
        }

        [Theory]
        [InlineData("ansi", 132)]
        [InlineData("iso", 133)]
        public void DeviceView_MatchesRuntimeInPhysicalOrder_WhenLayoutSelected(string layout, int count)
        {
            var model = new BlackWidowV4(layout == "iso");
            Assert.Equal(count, Assert.Single(model.Zones).LedCount);
            var expected = JsonSerializer.SerializeToElement(new
            {
                zones = model.Zones.Select(zone => new { zone.ZoneId, zone.Leds })
            }, JsonSerializerOptions.Web);
            var path = Path.Combine(AppContext.BaseDirectory, "models", $"blackwidow-v4-{layout}.json");
            using var map = JsonDocument.Parse(File.ReadAllBytes(path));
            Assert.True(JsonElement.DeepEquals(expected, map.RootElement));
        }

        [Fact]
        public async Task Refresh_OpensOnlyAllowedPathsAndPrefersPrimary_WhenMultipleCollectionsExist()
        {
            var primary = new FakeHid();
            var fallback = new FakeHid();
            var path = FakeHid.Path;
            var other = path.Replace("03#", "03&col01#");
            using var driver = new RazerDriver(new(false), () =>
            [
                (path.Replace("0287", "0099"), 1), (path.Replace("1532", "1533"), 1),
                (path.Replace("03#", "00#"), 1), (path.Replace("03#", "01#"), 1),
                (path.Replace("03#", "02#"), 1), (path.Replace("03#", "030#"), 1),
                (other, 2), (path, 2)
            ], p => p == path ? (primary, false) : p == other ? (fallback, true) : throw new InvalidOperationException());
            Assert.True(driver.Refresh());
            Assert.False(driver.Refresh());
            var device = Assert.Single((await driver.ListDriverDevicesAsync(Token)).Devices);
            Assert.Equal(FakeHid.Id, device.PhysicalId);
            Assert.Single(primary.Sent);
            Assert.Empty(fallback.Sent);
            Assert.True(fallback.Closed);
        }

        [Theory]
        [InlineData(0x1532, 0x0287, 1, 0, 91, true)]
        [InlineData(0x1532, 0x0287, 12, 1, 91, true)]
        [InlineData(0x1532, 0x0099, 1, 0, 91, false)]
        [InlineData(0x1533, 0x0287, 1, 0, 91, false)]
        [InlineData(0x1532, 0x0287, 1, 6, 91, false)]
        [InlineData(0x1532, 0x0287, 12, 0, 91, false)]
        [InlineData(0x1532, 0x0287, 1, 0, 90, false)]
        public void Supported_ChecksIdentityUsageAndLength_WhenOpeningHid(int vid, int pid, int page,
            int usage, int length, bool expected) =>
            Assert.Equal(expected, WindowsHid.Supported(vid, pid, page, usage, length));

        [Fact]
        public async Task Refresh_SkipsUnidentifiedAndAmbiguousDevices_WhenSerialQueryFailsOrCollides()
        {
            var devices = new[] { new FakeHid(""), new FakeHid("000000000000000"), new FakeHid { Status = 1 },
                new FakeHid("AB-123456789012"), new FakeHid("ab.123456789012") };
            using var driver = FakeHid.Driver(devices);
            driver.Refresh();
            Assert.Empty((await driver.ListDriverDevicesAsync(Token)).Devices);
            Assert.All(devices, hid => Assert.True(hid.Closed));
        }

        [Theory]
        [InlineData("ansi", 114)]
        [InlineData("iso", 115)]
        [InlineData("invalid", 114)]
        public void Load_IgnoresLegacyMapAndLeavesDefaultsAbsent_WhenLayoutChanges(string layout, int count)
        {
            var dir = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N")));
            try
            {
                var log = new StringWriter();
                Assert.Equal(132, Assert.Single(Settings.Load(dir.FullName, log).Zones).LedCount);
                File.WriteAllText(Path.Combine(dir.FullName, "settings.json"),
                    JsonSerializer.Serialize(new { layout, ledMap = new { fake = true } }));
                var model = Settings.Load(dir.FullName, log);
                Assert.Equal(layout == "invalid", log.ToString().Contains("ansi"));
                Assert.False(File.Exists(Path.Combine(dir.FullName, "defaults.json")));
                var zone = Assert.Single(model.Zones);
                Assert.Equal("main", zone.ZoneId);
                Assert.Equal(count + 18, zone.LedCount);
                Assert.Equal(layout != "iso", zone.Leds!.Any(led => led.Id == "61"));
                Assert.Equal(layout == "iso", zone.Leds!.Any(led => led.Id == "83"));
                Assert.Equal(layout == "iso", zone.Leds!.Any(led => led.Id == "95"));
                var leds = zone.Leds!;
                Assert.Equal(new DriverLed("2", 2 / 23.0, 1 / 23.0, "Esc"), leds[1]);
                Assert.Contains(new DriverLed("8", 8 / 23.0, 1 / 23.0, "F5"), leds);
                Assert.Contains(new DriverLed("127", 12 / 23.0, 6 / 23.0, "Right Alt"), leds);
                Assert.Contains(new DriverLed("109", 17 / 23.0, 5 / 23.0, "Up Arrow"), leds);
                Assert.Equal(new DriverLed("138", 0, 0, "Underglow Left 1"), leds[count]);
                Assert.Equal(new DriverLed("147", 1, 8 / 23.0, "Underglow Right 9"), leds[^1]);
                Assert.Equal(zone.LedCount, leds.Count());
                Assert.Equal(zone.LedCount, leds.Select(led => led.Id).Distinct().Count());
                Assert.Equal(zone.LedCount, leds.Select(led => (led.X, led.Y)).Distinct().Count());
                Assert.All(leds, led =>
                {
                    Assert.InRange(led.X, 0, 1);
                    Assert.InRange(led.Y, 0, 8 / 23.0);
                    Assert.InRange(led.Label!.Length, 1, 128);
                });
            }
            finally
            {
                dir.Delete(true);
            }
        }

        private static DriverFrameDevice Frame(string id = FakeHid.Id)
        {
            var rgb = new byte[3 * 132];
            rgb[0] = 1;
            rgb[1] = 2;
            rgb[2] = 4;
            rgb[114 * 3 - 1] = 8;
            rgb[114 * 3] = 16;
            rgb[^1] = 32;
            return new() { DeviceId = id, Zones = [new() { ZoneId = "main", Rgb = Convert.ToBase64String(rgb) }] };
        }

        private static byte[] Packet(byte counter, byte crc, params byte[] data)
        {
            var result = new byte[91];
            result[2] = counter;
            data.CopyTo(result, 6);
            result[89] = crc;
            return result;
        }

        [Fact]
        public void Frame_MapsKeysAndUnderglowAndWrapsCounter_WhenSendingMainFrames()
        {
            var hid = new FakeHid();
            using var keyboard = new Keyboard();
            var reports = new Reports(hid);
            Assert.Equal(FakeHid.Id, reports.Identify());
            keyboard.Attach("fake", reports);
            var model = new BlackWidowV4(false);
            Assert.Equal("accepted", keyboard.Frame(model, Frame(), Token));
            Assert.Equal(Packet(0x80, 0x94, 0x16, 0, 0x82), hid.Sent[0]);
            Assert.Equal(Packet(0x81, 2, 6, 15, 2, 0, 0, 8, 0, 1), hid.Sent[1]);
            Assert.Equal(Packet(0x82, 0x57, 0x4A, 15, 3, 0, 0, 0, 0, 22, 0, 0, 0, 1, 2, 4), hid.Sent[2]);
            Assert.Equal(9, hid.Sent.Count);
            Assert.Equal(8, hid.Sent[7][14 + 21 * 3 + 2]);
            Assert.Equal(16, hid.Sent[8][14]);
            Assert.Equal(32, hid.Sent[8][14 + 9 * 3 + 2]);
            for (var i = 0; i < 4; i++)
            {
                keyboard.Frame(model, Frame(), Token);
            }
            Assert.Equal(hid.Sent[8][6..], hid.Sent[^1][6..]);
            for (var i = 2; i < hid.Sent.Count; i++)
            {
                var packet = hid.Sent[i];
                Assert.Equal(0x80 + i % 32, packet[2]);
                Assert.Equal((i - 2) % 7, packet[11]);
                Assert.Equal(0, packet[3..90].Aggregate(0, (a, b) => a ^ b));
            }
            Assert.Equal("released", keyboard.Release());
            Assert.Equal(Packet(0x85, 8, 6, 15, 2, 0, 0, 3), hid.Sent[^1]);
        }

        [Fact]
        public async Task Release_WaitsForInFlightFrame_WhenCalledDuringWrite()
        {
            using var blocked = new ManualResetEventSlim();
            using var resume = new ManualResetEventSlim();
            var hid = new FakeHid();
            using var keyboard = new Keyboard();
            keyboard.Attach("fake", new Reports(hid));
            hid.Send = packet =>
            {
                if (packet[6] == 0x4A && packet[11] == 0)
                {
                    blocked.Set();
                    return resume.Wait(TimeSpan.FromSeconds(5), Token);
                }
                return true;
            };
            var write = Task.Run(() => keyboard.Frame(new(false), Frame(), Token), Token);
            Assert.True(blocked.Wait(TimeSpan.FromSeconds(3), Token));
            Assert.Equal("unavailable", keyboard.Frame(new(false), Frame(), Token));
            var release = Task.Run(keyboard.Release, Token);
            await Task.Delay(50, Token);
            Assert.False(release.IsCompleted);
            resume.Set();
            Assert.Equal("accepted", await write);
            Assert.Equal("released", await release);
            Assert.Equal(Packet(0x88, 8, 6, 15, 2, 0, 0, 3), hid.Sent[^1]);
            Assert.Equal("nothing-to-release", keyboard.Release());
        }

        [Fact]
        public async Task Watchdog_RestoresWithoutReplaying_WhenFramesStop()
        {
            var restored = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var hid = new FakeHid();
            using var keyboard = new Keyboard();
            keyboard.Attach("fake", new Reports(hid));
            hid.Send = packet =>
            {
                if (packet[6] == 6 && packet[11] == 3)
                {
                    restored.TrySetResult();
                }
                return true;
            };
            keyboard.Frame(new(false), Frame(), Token);
            await Task.Delay(500, Token);
            keyboard.Frame(new(false), Frame(), Token);
            var start = Environment.TickCount64;
            await restored.Task.WaitAsync(TimeSpan.FromSeconds(5), Token);
            Assert.InRange(Environment.TickCount64 - start, 1900, 5000);
            Assert.Equal("nothing-to-release", keyboard.Release());
            Assert.Equal(16, hid.Sent.Count);
            Assert.Equal(Packet(0x8F, 8, 6, 15, 2, 0, 0, 3), hid.Sent[^1]);
        }

        [Fact]
        public async Task Release_ReportsUnavailableUntilRestored_WhenOneDeviceDisconnects()
        {
            var first = new FakeHid();
            var second = new FakeHid("CD1234567890123");
            var connected = true;
            using var driver = new RazerDriver(new(false),
                () => connected ? [(FakeHid.Path + "a", 1u), (FakeHid.Path + "b", 2u)] : [(FakeHid.Path + "b", 2u)],
                path => (path.EndsWith('a') ? first : second, true));
            driver.Refresh();
            first.Send = packet => packet[6] == 6 && packet[11] == 8;
            const string other = "usb:1532.0287.cd1234567890123";
            var frame = await driver.WriteDriverFrameAsync(new()
            {
                Sequence = 1, Devices = [Frame(), Frame(id: other)]
            }, Token);
            Assert.Equal(["offline", "accepted"], frame.Outcomes.Select(item => item.Outcome));
            connected = false;
            driver.Refresh();
            var inventory = await driver.ListDriverDevicesAsync(Token);
            Assert.False(inventory.Devices.Single(item => item.DeviceId == FakeHid.Id).Online);
            var request = new DriverReleaseParameters { DeviceIds = [FakeHid.Id, other] };
            var result = await driver.ReleaseDriverAsync(request, Token);
            Assert.Equal(["unavailable", "released"], result.Outcomes.Select(item => item.Outcome));
            first.Send = _ => true;
            connected = true;
            driver.Refresh();
            Assert.Equal(3, first.Sent[^1][11]);
            Assert.Equal("nothing-to-release", (await driver.ReleaseDriverAsync(request, Token)).Outcomes[0].Outcome);
        }

        [Fact]
        public async Task Shutdown_RestoresAndClosesHandle_WhenIsoFrameIsActive()
        {
            var hid = new FakeHid();
            var model = new BlackWidowV4(true);
            using var driver = new RazerDriver(model, () => [(FakeHid.Path, 1u)], _ => (hid, false));
            driver.Refresh();
            var rgb = new byte[133 * 3];
            rgb[3 * Array.FindIndex(model.Map["main"], key => key.Index == 83)] = 99;
            rgb[3 * Array.FindIndex(model.Map["main"], key => key.Index == 95)] = 88;
            var frame = new DriverFrameDevice
            {
                DeviceId = FakeHid.Id,
                Zones = [new() { ZoneId = "main", Rgb = Convert.ToBase64String(rgb) }]
            };
            await driver.WriteDriverFrameAsync(new() { Sequence = 1, Devices = [frame] }, Token);
            Assert.Equal(0, hid.Sent[4][14 + 15 * 3]);
            Assert.Equal(99, hid.Sent[5][14 + 14 * 3]);
            Assert.Equal(88, hid.Sent[6][14 + 3 * 3]);
            await driver.ShutdownAsync(Token);
            Assert.Equal(Packet(0x89, 8, 6, 15, 2, 0, 0, 3), hid.Sent[^1]);
            Assert.True(hid.Closed);
        }

        [Fact]
        public void Release_RetriesHardwareMode_WhenFirstRestoreFails()
        {
            var hid = new FakeHid();
            using var keyboard = new Keyboard();
            keyboard.Attach("fake", new Reports(hid));
            keyboard.Frame(new(false), Frame(), Token);
            hid.Send = _ => false;
            Assert.Equal("unavailable", keyboard.Release());
            Assert.Equal("offline", keyboard.Frame(new(false), Frame(), Token));
            hid.Send = _ => true;
            Assert.Equal("released", keyboard.Release());
            Assert.Equal(3, hid.Sent[^1][11]);
        }
    }
}
