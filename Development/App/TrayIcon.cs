using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Threading;
using Microsoft.Win32;

namespace ProjectCalendar
{
    internal sealed class TrayIcon : IDisposable
    {
        private readonly NotifyIcon target;
        private readonly Dispatcher ui=Dispatcher.CurrentDispatcher;
        private Icon current;
        private bool light, disposed;

        internal TrayIcon(NotifyIcon target)
        {
            this.target=target;
            Update();
            SystemEvents.UserPreferenceChanged+=OnChange;
            SystemEvents.DisplaySettingsChanged+=OnChange;
        }

        private void OnChange(object sender,EventArgs args)
        {
            if(!ui.HasShutdownStarted) ui.BeginInvoke((Action)Update);
        }

        private static bool LightTaskbar()
        {
            if(SystemInformation.HighContrast) return SystemColors.Window.GetBrightness()>.5f;
            try
            {
                using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    return Equals(key?.GetValue("SystemUsesLightTheme")??key?.GetValue("AppsUseLightTheme"),1);
            }
            catch(Exception e) when(e is System.Security.SecurityException || e is UnauthorizedAccessException ||
                e is IOException) { return false; }
        }

        private void Update()
        {
            if(disposed) return;
            var taskbar=Native.WindowApi.FindWindowEx(IntPtr.Zero,IntPtr.Zero,"Shell_TrayWnd",null);
            uint dpi=GetDpiForWindow(taskbar);
            int size=dpi==0 ? SystemInformation.SmallIconSize.Width : GetSystemMetricsForDpi(49,dpi); // SM_CXSMICON
            bool nextLight=LightTaskbar();
            if(current!=null && current.Width==size && light==nextLight) return;
            var previous=current;
            target.Icon=current=Create(size,nextLight);
            light=nextLight;
            previous?.Dispose();
        }

        // A calendar with two binding tabs and six dates, snapped to device pixels.
        internal static Icon Create(int size,bool light)
        {
            int Scale(int n)=>(int)Math.Round(n*size/16.0,MidpointRounding.AwayFromZero);
            int stroke=Math.Max(1,Scale(1)),left=stroke,right=size-stroke;
            int top=Scale(2),bottom=size-stroke;
            var ink=light ? Color.FromArgb(36,38,40) : Color.White;
            using(var bitmap=new Bitmap(size,size,PixelFormat.Format32bppArgb))
            {
                using(var canvas=Graphics.FromImage(bitmap))
                using(var brush=new SolidBrush(ink))
                {
                    void Rect(int x,int y,int w,int h) => canvas.FillRectangle(brush,x,y,w,h);
                    int width=right-left;
                    Rect(Scale(4),0,Scale(2),top);
                    Rect(size-Scale(4)-Scale(2),0,Scale(2),top);
                    Rect(left+stroke,top,width-2*stroke,Scale(5)-top);
                    Rect(left,top+stroke,stroke,bottom-top-2*stroke);
                    Rect(right-stroke,top+stroke,stroke,bottom-top-2*stroke);
                    Rect(left+stroke,bottom-stroke,width-2*stroke,stroke);
                    foreach(int y in new[]{7,10})
                        foreach(int x in new[]{4,7,10})
                            Rect(Scale(x),Scale(y),Scale(x+2)-Scale(x),Scale(y+2)-Scale(y));
                }
                // Encode one transparent PNG at the exact notification area size.
                using(var png=new MemoryStream())
                using(var ico=new MemoryStream())
                using(var writer=new BinaryWriter(ico))
                {
                    bitmap.Save(png,ImageFormat.Png);
                    writer.Write(new byte[] { 0,0,1,0,1,0, (byte)size,(byte)size,0,0,1,0,32,0 });
                    writer.Write((int)png.Length);
                    writer.Write(22); // ICONDIR plus one ICONDIRENTRY
                    png.WriteTo(ico);
                    ico.Position=0;
                    return new Icon(ico,size,size);
                }
            }
        }

        public void Dispose()
        {
            if(disposed) return;
            disposed=true;
            SystemEvents.UserPreferenceChanged-=OnChange;
            SystemEvents.DisplaySettingsChanged-=OnChange;
            if(target.Icon==current) target.Icon=null;
            current?.Dispose();
        }

        [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int index,uint dpi);
    }
}
