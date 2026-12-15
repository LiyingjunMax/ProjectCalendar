using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows;
using Microsoft.Win32;

namespace ProjectCalendar.Native
{
    // Optional Windows 10 backdrop for the desktop widget. The WPF surface
    // retains its own alpha, outline, text and rounded corners. DWM samples
    // the rectangular HWND behind it and tracks movement and DPI changes.
    internal sealed class GlassBackdrop
    {
        private const int AccentPolicyAttribute = 19;
        private const int Disabled = 0, BlurBehind = 3;
        private const string Personalize =
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        private readonly IntPtr hwnd;
        private bool requested;

        internal GlassBackdrop(IntPtr desktopHandle) { hwnd = desktopHandle; }
        internal bool Enabled { get; private set; }

        internal void SetFrosted(bool value)
        {
            if (requested == value) return;
            requested = value;
            Refresh();
        }

        internal void Refresh()
        {
            if (requested && CanBlur() && SetAccent(BlurBehind))
            {
                Enabled = true;
                return;
            }
            if (Enabled) SetAccent(Disabled);
            Enabled = false;
        }

        private static bool CanBlur()
        {
            // This particular accent policy is not available on recent Windows 11.
            var version = Environment.OSVersion.Version;
            if (version.Major != 10 || version.Build < 10240 || version.Build >= 22621 ||
                SystemParameters.HighContrast) return false;
            try
            {
                return Equals(Registry.GetValue(Personalize, "EnableTransparency", 1), 1)
                    && DwmIsCompositionEnabled(out bool on) == 0 && on;
            }
            catch (Exception e) when (e is SecurityException || e is UnauthorizedAccessException ||
                                      e is IOException || e is DllNotFoundException || e is EntryPointNotFoundException)
            {
                return false;
            }
        }

        private bool SetAccent(int state)
        {
            var size = Marshal.SizeOf(typeof(AccentPolicy));
            var data = new CompositionData
            {
                Attribute = AccentPolicyAttribute,
                Data = Marshal.AllocHGlobal(size),
                Size = (UIntPtr)size
            };
            try
            {
                // No tint here. Keeping it on the WPF brush avoids dimming the
                // text or applying the user's opacity setting twice.
                Marshal.StructureToPtr(new AccentPolicy { State = state }, data.Data, false);
                return SetWindowCompositionAttribute(hwnd, ref data);
            }
            catch (EntryPointNotFoundException) { return false; }
            catch (DllNotFoundException) { return false; }
            finally { Marshal.FreeHGlobal(data.Data); }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct AccentPolicy
        {
            public int State, Flags, GradientColor, AnimationId;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CompositionData
        {
            public int Attribute;
            public IntPtr Data;
            public UIntPtr Size;
        }

        [DllImport("dwmapi.dll", ExactSpelling = true)]
        private static extern int DwmIsCompositionEnabled(out bool enabled);
        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern bool SetWindowCompositionAttribute(IntPtr hwnd, ref CompositionData data);
    }
}
