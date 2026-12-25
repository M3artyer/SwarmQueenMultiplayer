using System;
using System.Runtime.InteropServices;

namespace SwarmQueenMultiplayer.UI
{
    internal static class WindowsClipboard
    {
        private const uint UnicodeText = 13;
        private const uint MoveableMemory = 2;

        internal static bool TryRead(out string value)
        {
            value = null;
            if (Environment.OSVersion.Platform != PlatformID.Win32NT || !OpenClipboard(IntPtr.Zero))
            {
                return false;
            }
            try
            {
                var data = GetClipboardData(UnicodeText);
                if (data == IntPtr.Zero)
                {
                    return false;
                }
                var text = GlobalLock(data);
                if (text == IntPtr.Zero)
                {
                    return false;
                }
                try
                {
                    var length = (int)Math.Min(GlobalSize(data).ToUInt64() / 2, 128);
                    var buffer = Marshal.PtrToStringUni(text, length);
                    var end = buffer.IndexOf('\0');
                    if (end < 0)
                    {
                        return false;
                    }
                    value = buffer.Substring(0, end).Trim();
                    return true;
                }
                finally
                {
                    GlobalUnlock(data);
                }
            }
            finally
            {
                CloseClipboard();
            }
        }

        internal static bool TryWrite(string value)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                return false;
            }
            var owner = GetActiveWindow();
            if (owner == IntPtr.Zero || !OpenClipboard(owner))
            {
                return false;
            }
            var data = IntPtr.Zero;
            try
            {
                var text = (value + '\0').ToCharArray();
                data = GlobalAlloc(MoveableMemory, new UIntPtr((uint)(text.Length * sizeof(char))));
                if (data == IntPtr.Zero)
                {
                    return false;
                }
                var buffer = GlobalLock(data);
                if (buffer == IntPtr.Zero)
                {
                    return false;
                }
                try
                {
                    Marshal.Copy(text, 0, buffer, text.Length);
                }
                finally
                {
                    GlobalUnlock(data);
                }
                if (!EmptyClipboard() || SetClipboardData(UnicodeText, data) == IntPtr.Zero)
                {
                    return false;
                }
                data = IntPtr.Zero; // Windows owns the memory after SetClipboardData succeeds.
                return true;
            }
            finally
            {
                if (data != IntPtr.Zero)
                {
                    GlobalFree(data);
                }
                CloseClipboard();
            }
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetActiveWindow();
        [DllImport("user32.dll")]
        private static extern bool OpenClipboard(IntPtr owner);
        [DllImport("user32.dll")]
        private static extern bool CloseClipboard();
        [DllImport("user32.dll")]
        private static extern bool EmptyClipboard();
        [DllImport("user32.dll")]
        private static extern IntPtr GetClipboardData(uint format);
        [DllImport("user32.dll")]
        private static extern IntPtr SetClipboardData(uint format, IntPtr memory);
        [DllImport("kernel32.dll")]
        private static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);
        [DllImport("kernel32.dll")]
        private static extern IntPtr GlobalFree(IntPtr memory);
        [DllImport("kernel32.dll")]
        private static extern IntPtr GlobalLock(IntPtr memory);
        [DllImport("kernel32.dll")]
        private static extern bool GlobalUnlock(IntPtr memory);
        [DllImport("kernel32.dll")]
        private static extern UIntPtr GlobalSize(IntPtr memory);
    }
}
