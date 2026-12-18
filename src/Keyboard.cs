using FocusRgb.Contracts;
using FocusRgb.Driver.Razer.Devices.Keyboards;
using FocusRgb.Driver.Razer.Protocol;

namespace FocusRgb.Driver.Razer
{
    internal sealed class Keyboard : IDisposable
    {
        private readonly Lock _gate = new();
        private readonly Timer _watchdog;
        private readonly byte[] _pixels = new byte[7 * 69];
        private Reports? _reports;
        private bool _active;
        private long _deadline;
        private volatile bool _failed;

        public Keyboard()
        {
            _watchdog = new Timer(_ => Expire());
        }

        public string? Path { get; private set; }
        public uint Parent { get; private set; }
        public bool Online => Path != null && !_failed;

        public void Attach(string? path, Reports? reports, uint parent = 0)
        {
            lock (_gate)
            {
                Restore();
                _reports?.Dispose();
                _reports = reports;
                Path = path;
                Parent = parent;
                _failed = false;
                Array.Clear(_pixels);
                if (_active && reports != null)
                {
                    Restore();
                }
            }
        }

        public string Frame(BlackWidowV4 model, DriverFrameDevice device, CancellationToken token)
        {
            // A timed-out native write may still own the handle. Never queue another frame behind it.
            if (!_gate.TryEnter())
            {
                return "unavailable";
            }
            try
            {
                if (_reports == null || _failed)
                {
                    return "offline";
                }
                token.ThrowIfCancellationRequested();
                // The SDK validates all zone IDs, lengths and RGB data against the published inventory.
                foreach (var zone in device.Zones)
                {
                    var map = model.Map[zone.ZoneId];
                    var rgb = Convert.FromBase64String(zone.Rgb);
                    for (var i = 0; i < map.Length; i++)
                    {
                        rgb.AsSpan(i * 3, 3).CopyTo(_pixels.AsSpan(map[i].Index * 3));
                    }
                }
                var enter = !_active;
                _active = true;
                try
                {
                    if ((enter && !_reports.Software()) || !_reports.Write(_pixels, token))
                    {
                        _failed = true;
                        Restore();
                        return "offline";
                    }
                    return "accepted";
                }
                catch (OperationCanceledException)
                {
                    Restore();
                    throw;
                }
                finally
                {
                    if (_active)
                    {
                        _deadline = Environment.TickCount64 + 2000;
                        _watchdog.Change(2000, Timeout.Infinite);
                    }
                }
            }
            finally
            {
                _gate.Exit();
            }
        }

        private void Expire()
        {
            lock (_gate)
            {
                // A callback queued before a newer frame must respect the renewed deadline.
                if (_active && _reports != null)
                {
                    var remaining = _deadline - Environment.TickCount64;
                    if (remaining > 0)
                    {
                        _watchdog.Change(remaining, Timeout.Infinite);
                    }
                    else
                    {
                        Restore();
                    }
                }
            }
        }

        public string Release()
        {
            lock (_gate)
            {
                return !_active ? "nothing-to-release" : Restore() ? "released" : "unavailable";
            }
        }

        private bool Restore()
        {
            if (_active && _reports?.Hardware() != true)
            {
                // Do not resume a partial frame with uncertain device mode or stale zone colors.
                _failed = true;
                if (_reports != null)
                {
                    _watchdog.Change(2000, Timeout.Infinite);
                }
                return false;
            }
            _active = false;
            Array.Clear(_pixels);
            _watchdog.Change(Timeout.Infinite, Timeout.Infinite);
            return true;
        }

        public void Dispose()
        {
            Attach(null, null);
            _watchdog.Dispose();
        }
    }
}
