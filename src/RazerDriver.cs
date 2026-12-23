using System.Text.Json;
using System.Text.RegularExpressions;
using FocusRgb.Contracts;
using FocusRgb.Driver.Razer.Devices.Keyboards;
using FocusRgb.Driver.Razer.Protocol;
using FocusRgb.PluginSdk;

namespace FocusRgb.Driver.Razer
{
    internal sealed class RazerDriver(BlackWidowV4 model, Func<IEnumerable<(string Path, uint Parent)>> paths,
        Func<string, (IHid Hid, bool Fallback)?> open) : IFocusRgbPlugin, IDisposable
    {
        private readonly CancellationTokenSource _stop = new();
        private volatile Dictionary<string, Keyboard> _devices = [];
        private Task? _monitor;
        private IPluginHost? _host;

        public static async Task Main()
        {
            var model = Settings.Load(Environment.GetEnvironmentVariable("FOCUSRGB_PLUGIN_DATA_DIRECTORY"), Console.Error);
            using var driver = new RazerDriver(model, WindowsHid.Paths, WindowsHid.Open);
            await PluginServer.RunAsync(driver, Console.In, Console.Out, Console.Error);
        }

        public void Connect(IPluginHost host) => _host = host;

        public Task<InitializeResult> InitializeAsync(InitializeParameters parameters, CancellationToken cancellationToken)
        {
            if (parameters.SelectedDeviceIds is not ["blackwidow-v4"])
            {
                throw new JsonException("Select only blackwidow-v4 to initialize the Razer driver.");
            }

            if (_monitor == null)
            {
                Refresh();
                _monitor = MonitorAsync(_stop.Token);
            }
            return Task.FromResult(new InitializeResult
            {
                PluginId = "driver-razer", PluginVersion = "0.1.0", ContractVersion = "1.8",
                Capabilities =
                [
                    new() { Id = DriverCapabilities.Devices, Support = "supported" },
                    new() { Id = DriverCapabilities.Frames, Support = "supported" },
                    new() { Id = DriverCapabilities.Status, Support = "supported" }
                ]
            });
        }

        private async Task MonitorAsync(CancellationToken token)
        {
            try
            {
                while (true)
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), token);
                    if (Refresh() && _host != null)
                    {
                        await _host.NotifyDriverStatusChangedAsync(token);
                    }
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // Shutdown
            }
        }

        // Match before CreateFileW, including the boundary after the interface number.
        private static readonly Regex Allowed = new(
            @"^\\\\\?\\hid#vid_1532&pid_0287&mi_03(?:&col[0-9a-f]{2})?#",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        internal bool Refresh()
        {
            var next = new Dictionary<string, Keyboard>(_devices);
            var present = paths().Where(item => Allowed.IsMatch(item.Path)).ToLookup(item => item.Parent);
            var retained = new HashSet<uint>();
            var changed = false;
            foreach (var keyboard in next.Values)
            {
                if (keyboard.Path is not { } path)
                {
                    continue;
                }
                if (keyboard.Online && present[keyboard.Parent].Any(item => item.Path == path))
                {
                    retained.Add(keyboard.Parent);
                    continue;
                }
                keyboard.Attach(null, null);
                changed = true;
            }

            var found = Discover(present.Where(group => !retained.Contains(group.Key)));
            foreach (var group in found.GroupBy(item => item.Id))
            {
                next.TryGetValue(group.Key, out var keyboard);
                if (group.Count() != 1 || keyboard?.Online == true || (keyboard == null && next.Count == 64))
                {
                    foreach (var candidate in group)
                    {
                        candidate.Reports.Dispose();
                    }
                    if (keyboard?.Online == true)
                    {
                        keyboard.Attach(null, null);
                        changed = true;
                    }
                    continue;
                }
                var item = group.Single();
                keyboard ??= new Keyboard();
                keyboard.Attach(item.Path, item.Reports, item.Parent);
                next[group.Key] = keyboard;
                changed = true;
            }
            _devices = next;
            return changed;
        }

        private IEnumerable<(string Id, string Path, uint Parent, Reports Reports)> Discover(
            IEnumerable<IGrouping<uint, (string Path, uint Parent)>> parents)
        {
            foreach (var parent in parents)
            {
                // Prefer the primary collection over the firmware 1.5.0 consumer collection.
                var candidates = new List<(string Path, IHid Hid, bool Fallback)>();
                foreach (var item in parent)
                {
                    if (open(item.Path) is { } handle)
                    {
                        candidates.Add((item.Path, handle.Hid, handle.Fallback));
                    }
                }
                var identified = false;
                foreach (var candidate in candidates.OrderBy(item => item.Fallback))
                {
                    var reports = new Reports(candidate.Hid);
                    if (!identified && reports.Identify() is { } id)
                    {
                        identified = true;
                        yield return (id, candidate.Path, parent.Key, reports);
                    }
                    else
                    {
                        reports.Dispose();
                    }
                }
            }
        }

        public Task<DriverDevicesListResult> ListDriverDevicesAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new DriverDevicesListResult
            {
                Devices = _devices.Select(pair => new DriverDevice
                {
                    DeviceId = pair.Key, PhysicalId = pair.Key, DisplayName = "Razer BlackWidow V4",
                    Online = pair.Value.Online, Zones = model.Zones
                }).ToArray()
            });

        public async Task<DriverFrameResult> WriteDriverFrameAsync(DriverFrameParameters parameters,
            CancellationToken cancellationToken)
        {
            var devices = _devices;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(350);
            var token = timeout.Token;
            var outcomes = await Task.WhenAll(parameters.Devices.Select(async device =>
            {
                var outcome = "rejected";
                if (devices.TryGetValue(device.DeviceId, out var keyboard))
                {
                    try
                    {
                        outcome = await Task.Run(() => keyboard.Frame(model, device, token), token).WaitAsync(token);
                    }
                    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                    {
                        outcome = "unavailable";
                    }
                }
                return new DriverFrameOutcome { DeviceId = device.DeviceId, Outcome = outcome };
            }));
            return new DriverFrameResult { Outcomes = outcomes };
        }

        public Task<DriverReleaseResult> ReleaseDriverAsync(DriverReleaseParameters parameters,
            CancellationToken cancellationToken)
        {
            var devices = _devices;
            return Task.FromResult(new DriverReleaseResult
            {
                Outcomes = parameters.DeviceIds.Select(id => new DriverReleaseOutcome
                {
                    DeviceId = id, Outcome = devices.GetValueOrDefault(id)?.Release() ?? "nothing-to-release"
                }).ToArray()
            });
        }

        public Task<PluginStatusResult> GetStatusAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new PluginStatusResult { Availability = "available" });

        public Task<PluginCatalogResult> ListCatalogAsync(CatalogListParameters parameters,
            CancellationToken cancellationToken) => Task.FromResult(new PluginCatalogResult { Support = "unsupported" });

        public Task<BindingApplyResult> ApplyBindingAsync(BindingApplyParameters parameters,
            CancellationToken cancellationToken) => Task.FromResult(new BindingApplyResult { Outcome = "unsupported" });

        public Task<BindingReleaseResult> ReleaseBindingAsync(BindingReleaseParameters parameters,
            CancellationToken cancellationToken) => Task.FromResult(new BindingReleaseResult { Outcome = "nothing-to-release" });

        public async Task ShutdownAsync(CancellationToken cancellationToken)
        {
            _stop.Cancel();
            if (_monitor != null)
            {
                await _monitor.WaitAsync(cancellationToken);
            }
            foreach (var keyboard in _devices.Values)
            {
                keyboard.Attach(null, null);
            }
        }

        public void Dispose()
        {
            _stop.Cancel();
            _monitor?.GetAwaiter().GetResult();
            foreach (var keyboard in _devices.Values)
            {
                keyboard.Dispose();
            }
            _stop.Dispose();
        }
    }
}
