using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using ProjectCalendar.UI;
using ProjectCalendar.Native;
using ProjectCalendar.Core;
using Forms=System.Windows.Forms;

namespace ProjectCalendar
{
    internal sealed class Controller : IDisposable
    {
        internal readonly Preferences Prefs;
        internal readonly ScheduleStore Store=new ScheduleStore();
        internal readonly WeeklyTodos Todos=new WeeklyTodos();
        private Widget widget;
        private DesktopHost desktop;
        private CalendarPopup popup;
        private Forms.NotifyIcon tray;
        private readonly DispatcherTimer midnight=new DispatcherTimer { Interval=TimeSpan.FromSeconds(8) };
        private readonly DispatcherTimer redraw=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(54) };
        private DateTime today=DateTime.Today;
        private bool closing;
        private bool saveWarning;

        internal Controller(Preferences prefs) { Prefs=prefs; }

        internal void Start()
        {
            widget=new Widget();
            popup=new CalendarPopup(this);
            widget.Closing+=(s,e)=>{ if(!closing) e.Cancel=true; };
            popup.Closing+=(s,e)=>{ if(!closing){ e.Cancel=true; popup.Hide(); } };
            Redraw();
            desktop=new DesktopHost(widget,Prefs.Left,Prefs.Top);
            desktop.EnableInteractions(Widget.BaseWidth,widget.LogicalHeight,widget.Corner);
            desktop.ScaleChanged+=value=>Prefs.Scale=value;
            desktop.PlacementChanged+=Remember;
            desktop.SetFrosted(Prefs.Frosted);
            if(Prefs.ShowDesktop) widget.Show();
            CreateTray();
            Store.Changed+=Render;
            Store.Observe(Prefs.Workbook);
            redraw.Tick+=(s,e)=>{ redraw.Stop(); Redraw(); };
            midnight.Tick+=(s,e)=>CheckDate();
            midnight.Start();
        }

        private void CheckDate()
        {
            if(today==DateTime.Today) return;
            today=DateTime.Today;
            Render();
        }
        internal void Activate() => ShowPage(CalendarPopup.Page.Calendar);

        private void ShowPage(CalendarPopup.Page page)
        {
            if(closing || popup==null) return;
            CheckDate();
            popup.Prepare(Store.Data,today,Store.Error,page);
            DesktopHost.ShowPopup(popup);
        }
        private void CreateTray()
        {
            var menu=new Forms.ContextMenuStrip { ShowImageMargin=false };
            menu.Items.Add("打开日历",null,(s,e)=>Activate());
            menu.Items.Add("打开 Excel 排期表",null,(s,e)=>OpenWorkbook());
            menu.Items.Add("刷新排期",null,(s,e)=>Store.Refresh());
            menu.Items.Add(new Forms.ToolStripSeparator());
            var show=menu.Items.Add("",null,(s,e)=>Display(!Prefs.ShowDesktop));
            var styleMenu=new Forms.ToolStripMenuItem("桌面风格");
            foreach(CalendarStyle style in Enum.GetValues(typeof(CalendarStyle)))
            {
                var entry=new Forms.ToolStripMenuItem(DesktopInk.Title(style),null,(s,e)=>ApplyStyle(style));
                styleMenu.DropDownItems.Add(entry);
                styleMenu.DropDownOpening+=(s,e)=>entry.Checked=style==Prefs.Style;
            }
            menu.Items.Add(styleMenu);
            var start=menu.Items.Add("",null,(s,e)=>ToggleStartup());
            menu.Items.Add("设置",null,(s,e)=>ShowPage(CalendarPopup.Page.Settings));
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("退出项目日历",null,(s,e)=>Application.Current.Dispatcher.BeginInvoke((Action)(()=>{
                Dispose();
                Application.Current.Shutdown();
            })));
            menu.Opening+=(s,e)=>{
                show.Text=Prefs.ShowDesktop ? "隐藏桌面日历" : "显示桌面日历";
                start.Text=Preferences.AutoStart ? "关闭开机启动" : "开启开机启动";
            };
            tray=new Forms.NotifyIcon {
                Icon=System.Drawing.Icon.ExtractAssociatedIcon(Forms.Application.ExecutablePath),
                Text="项目日历",ContextMenuStrip=menu,Visible=true
            };
            tray.MouseClick+=(s,e)=>{
                if(e.Button!=Forms.MouseButtons.Left || popup.Hold) return;
                if(popup.IsVisible) popup.Hide();
                // A tray click can deactivate the flyout before NotifyIcon sends MouseClick.
                else if((DateTime.UtcNow-popup.HiddenAt).TotalMilliseconds>290) Activate();
            };
        }
        internal void Save()
        {
            try { Prefs.Save(); }
            catch(Exception e) {
                if(!saveWarning && !closing) { saveWarning=true; Report("无法保存本机设置。"+e.Message); }
            }
        }
        private void Remember()
        {
            if(!widget.IsVisible) return;
            desktop.GetPosition(out int x,out int y);
            Prefs.Left=x;
            Prefs.Top=y;
            Save();
        }
        private void Redraw()
        {
            Todos.Sync(Store.LastLoadedPath??Prefs.Workbook,Store.Data,today);
            widget.Update(Store.Data,today,Prefs,Store.Error,Todos);
            desktop?.EnableInteractions(Widget.BaseWidth,widget.LogicalHeight,widget.Corner);
            desktop?.SetFrosted(Prefs.Frosted);
            desktop?.Refresh();
        }
        internal void PreviewWidget()
        {
            if(!redraw.IsEnabled) redraw.Start();
        }
        private void Render()
        {
            if(closing) return;
            Redraw();
            popup.Sync(Store.Data,today,Store.Error);
            tray.Text=Store.Error=="" ? "项目日历   "+today.ToString("M月d日")+"  "+Design.Week(today) : "排期未更新，点击查看原因";
        }
        internal void Display(bool show)
        {
            Prefs.ShowDesktop=show;
            if(show) widget.Show();
            else widget.Hide();
            Save();
            Render();
        }
        internal void ApplyStyle(CalendarStyle value)
        {
            Prefs.Style=value;
            Save();
            Render();
        }
        internal void Reset()
        {
            Prefs.Left=null;
            Prefs.Top=null;
            Prefs.Glass=Preferences.DefaultGlass;
            Prefs.Frosted=false;
            Prefs.DarkText=false;
            Prefs.Style=CalendarStyle.Clear;
            Prefs.Scale=1;
            desktop.ResetPosition();
            Save();
            Render();
        }
        internal void ToggleStartup()
        {
            try { Preferences.AutoStart=!Preferences.AutoStart; }
            catch(Exception e) { Report("开机启动设置失败。"+e.Message); }
            Render();
        }

        internal void OpenWorkbook()
        {
            if(!File.Exists(Prefs.Workbook))
            {
                ShowPage(CalendarPopup.Page.Settings);
                return;
            }
            try {
                popup.Hide();
                Process.Start(new ProcessStartInfo(Prefs.Workbook) { UseShellExecute=true });
            } catch(Exception e) { Report("请用 Excel 或 WPS 打开排期表。"+e.Message); }
        }
        internal void OpenFolder()
        {
            try {
                string dir=Path.GetDirectoryName(Prefs.Workbook);
                if(!Directory.Exists(dir)) dir=AppDomain.CurrentDomain.BaseDirectory;
                Process.Start(new ProcessStartInfo(dir) { UseShellExecute=true });
            } catch(Exception e) { Report("无法打开文件夹。"+e.Message); }
        }
        internal async void ChooseWorkbook()
        {
            var picker=new Microsoft.Win32.OpenFileDialog {
                Title="选择项目日历排期表",Filter="Excel 工作簿 (*.xlsx)|*.xlsx",CheckFileExists=true,
                InitialDirectory=Path.GetDirectoryName(Prefs.Workbook)
            };
            popup.Hold=true;
            try
            {
                if(picker.ShowDialog(popup)!=true) return;
                var path=picker.FileName;
                if(!string.Equals(Path.GetExtension(path),".xlsx",StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("请选择 .xlsx 文件。");
                await Task.Run(()=>ExcelScheduleReader.Load(path));
                if(closing) return;
                Prefs.CustomPath=path.Equals(Preferences.TemplatePath,StringComparison.OrdinalIgnoreCase) ? null : path;
                Store.Observe(path);
                Save();
                Render();
            }
            catch(Exception e) { Report(ScheduleStore.Describe(e)); }
            finally { popup.Hold=false; }
        }
        private void Report(string message)
        {
            bool hold=popup.Hold;
            popup.Hold=true;
            try {
                if(popup.IsVisible) MessageBox.Show(popup,message,"项目日历",MessageBoxButton.OK,MessageBoxImage.Warning);
                else MessageBox.Show(message,"项目日历",MessageBoxButton.OK,MessageBoxImage.Warning);
            } finally { popup.Hold=hold; }
        }

        public void Dispose()
        {
            if(closing) return;
            closing=true;
            midnight.Stop();
            redraw.Stop();
            Store.Dispose();
            if(tray!=null) {
                tray.Visible=false;
                tray.ContextMenuStrip.Dispose();
                tray.Icon?.Dispose();
                tray.Dispose();
            }
            if(desktop!=null) {
                desktop.Dispose();
                Save();
            }
        }
    }
}
