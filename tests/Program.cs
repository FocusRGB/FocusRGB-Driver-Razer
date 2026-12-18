using FocusRgb.Driver.Razer.Protocol;
using FocusRgb.PluginSdk;

namespace FocusRgb.Driver.Razer.Tests
{
    internal static class Program
    {
        public static async Task<int> Main(string[] args)
        {
            if (args is ["--fake-hid"])
            {
                using var driver = FakeHid.Driver(new FakeHid());
                await PluginServer.RunAsync(driver, Console.In, Console.Out, Console.Error);
                return 0;
            }
            return await Xunit.MicrosoftTestingPlatform.TestPlatformTestFramework.RunAsync(args,
                SelfRegisteredExtensions.AddSelfRegisteredExtensions);
        }
    }

    internal sealed class FakeHid(string serial = "AB1234567890123") : IHid
    {
        public const string Path = @"\\?\hid#vid_1532&pid_0287&mi_03#";
        public const string Id = "usb:1532.0287.ab1234567890123";
        public List<byte[]> Sent { get; } = [];
        public Func<byte[], bool> Send { get; set; } = _ => true;
        public byte Status { get; init; } = 2;
        public bool Closed { get; private set; }

        public static RazerDriver Driver(params FakeHid[] devices) => new(new(false),
            () => devices.Select((_, i) => (Path + i, (uint)i)),
            path => (devices[int.Parse(path[Path.Length..])], false));

        public bool Set(byte[] report)
        {
            Sent.Add(report);
            return Send(report);
        }

        public bool Get(byte[] report)
        {
            report[1] = Status;
            System.Text.Encoding.ASCII.GetBytes(serial).CopyTo(report, 9);
            return true;
        }

        public void Dispose() => Closed = true;
    }
}
