using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace FocusRgb.Driver.Razer.Protocol
{
    internal interface IHid : IDisposable
    {
        bool Set(byte[] report);
        bool Get(byte[] report);
    }

    internal sealed class WindowsHid(SafeFileHandle handle) : IHid
    {
        public void Dispose() => handle.Dispose();
        public bool Set(byte[] report) => HidD_SetFeature(handle, report, report.Length);
        public bool Get(byte[] report) => HidD_GetFeature(handle, report, report.Length);

        public static IEnumerable<(string Path, uint Parent)> Paths()
        {
            HidD_GetHidGuid(out var guid);
            var set = SetupDiGetClassDevsW(ref guid, 0, 0, 0x12); // Present device interfaces
            if (set == -1)
            {
                yield break;
            }
            try
            {
                var data = new InterfaceData { Size = Marshal.SizeOf<InterfaceData>() };
                var device = new DeviceInfo { Size = Marshal.SizeOf<DeviceInfo>() };
                for (uint i = 0; SetupDiEnumDeviceInterfaces(set, 0, ref guid, i, ref data); i++)
                {
                    SetupDiGetDeviceInterfaceDetailW(set, ref data, null, 0, out var size, ref device);
                    if (size < 8)
                    {
                        continue;
                    }
                    var detail = new byte[size];
                    // Native cbSize includes alignment on x64/arm64. The UTF-16 path starts at byte 4.
                    detail[0] = 8;
                    if (SetupDiGetDeviceInterfaceDetailW(set, ref data, detail, size, out _, ref device)
                        && CM_Get_Parent(out var parent, device.Instance, 0) == 0)
                    {
                        yield return (System.Text.Encoding.Unicode.GetString(detail, 4, size - 4).TrimEnd('\0'), parent);
                    }
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(set);
            }
        }

        public static (IHid Hid, bool Fallback)? Open(string path)
        {
            var file = CreateFileW(path, 0xC0000000, 3, 0, 3, 0, 0);
            var attributes = new Attributes { Size = Marshal.SizeOf<Attributes>() };
            if (!file.IsInvalid && HidD_GetAttributes(file, ref attributes)
                && HidD_GetPreparsedData(file, out var data))
            {
                try
                {
                    if (HidP_GetCaps(data, out var caps) == 0x110000
                        && Supported(attributes.Vendor, attributes.Product, caps.Page, caps.Usage, caps.FeatureLength))
                    {
                        return (new WindowsHid(file), caps.Page == 12);
                    }
                }
                finally
                {
                    HidD_FreePreparsedData(data);
                }
            }
            file.Dispose();
            return null;
        }

        internal static bool Supported(int vendor, int product, int page, int usage, int length) =>
            vendor == 0x1532 && product == 0x0287 && length == 91 && (page, usage) is (1, 0) or (12, 1);

        [StructLayout(LayoutKind.Sequential)]
        private struct InterfaceData
        {
            public int Size;
            public Guid Guid;
            public int Flags;
            public nint Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DeviceInfo
        {
            public int Size;
            public Guid Guid;
            public uint Instance;
            public nint Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Attributes
        {
            public int Size;
            public ushort Vendor, Product, Version;
        }

        [StructLayout(LayoutKind.Sequential, Size = 64)]
        private struct Caps
        {
            public ushort Usage, Page, InputLength, OutputLength, FeatureLength;
        }

        [DllImport("setupapi.dll", ExactSpelling = true)]
        private static extern nint SetupDiGetClassDevsW(ref Guid guid, nint enumerator, nint window, uint flags);
        [DllImport("setupapi.dll")]
        private static extern bool SetupDiEnumDeviceInterfaces(nint set, nint device, ref Guid guid, uint index,
            ref InterfaceData data);
        [DllImport("setupapi.dll", ExactSpelling = true)]
        private static extern bool SetupDiGetDeviceInterfaceDetailW(nint set, ref InterfaceData data,
            [In, Out] byte[]? detail, int length, out int required, ref DeviceInfo device);
        [DllImport("cfgmgr32.dll")]
        private static extern int CM_Get_Parent(out uint parent, uint instance, uint flags);
        [DllImport("setupapi.dll")]
        private static extern bool SetupDiDestroyDeviceInfoList(nint set);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, nint security,
            uint creation, uint flags, nint template);
        [DllImport("hid.dll")]
        private static extern void HidD_GetHidGuid(out Guid guid);
        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetAttributes(SafeFileHandle file, ref Attributes attributes);
        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetPreparsedData(SafeFileHandle file, out nint data);
        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_FreePreparsedData(nint data);
        [DllImport("hid.dll")]
        private static extern int HidP_GetCaps(nint data, out Caps caps);
        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_SetFeature(SafeFileHandle file, byte[] report, int length);
        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetFeature(SafeFileHandle file, [In, Out] byte[] report, int length);
    }
}
