using System;
using System.Diagnostics;
using System.IO;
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
        private readonly RunLog log;
        private VersionListSync versionList;
        internal string VersionNotice=>versionList?.Notice??"";
        private Widget widget;
        private DesktopHost desktop;
        private CalendarPopup popup;
        private Forms.NotifyIcon tray;
        private TrayIcon trayIcon;
        private readonly DispatcherTimer midnight=new DispatcherTimer { Interval=TimeSpan.FromSeconds(8) };
        private readonly DispatcherTimer redraw=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(54) };
        private DateTime today=DateTime.Today;
        private bool closing;
        private bool saveWarning,monthSaveQueued;

        internal Controller(Preferences prefs,RunLog runLog=null) { Prefs=prefs; log=runLog; }

        internal void Start()
        {
            widget=new Widget();
            widget.MonthCountChanged+=QueueMonthSave;
            popup=new CalendarPopup(this);
            widget.Closing+=(s,e)=>{ if(!closing) e.Cancel=true; };
            popup.Closing+=(s,e)=>{ if(!closing){ e.Cancel=true; popup.Hide(); } };
            Redraw();
            desktop=new DesktopHost(widget,Prefs.Left,Prefs.Top);
            desktop.EnableInteractions(Widget.BaseWidth,widget.LogicalHeight,widget.Corner);
            desktop.ScaleChanged+=value=>{
                bool rearrange=Prefs.DesktopMonths==2 && MonthView.StackPair(Prefs.Scale)!=MonthView.StackPair(value);
                Prefs.Scale=value;
                if(rearrange) PreviewWidget();
            };
            desktop.PlacementChanged+=Remember;
            desktop.SetFrosted(Prefs.Frosted);
            if(Prefs.ShowDesktop) widget.Show();
            CreateTray();
            Store.Changed+=Render;
            versionList=new VersionListSync(Store,Prefs);
            versionList.StatusChanged+=()=>{
                if(popup.IsVisible) popup.Sync(Store.Data,today,Store.Error);
            };
            Store.Observe(Prefs);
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
            menu.Items.Add("打开团队排期",null,(s,e)=>OpenWorkbook(WorkbookKind.Team));
            menu.Items.Add("打开个人节点",null,(s,e)=>OpenWorkbook(WorkbookKind.Personal));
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
            menu.Items.Add("打开日志文件夹",null,(s,e)=>OpenLogs());
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("退出项目日历",null,(s,e)=>Application.Current.Dispatcher.BeginInvoke((Action)(()=>{
                log?.Write("从托盘请求退出");
                Dispose();
                Application.Current.Shutdown();
            })));
            menu.Opening+=(s,e)=>{
                show.Text=Prefs.ShowDesktop ? "隐藏桌面日历" : "显示桌面日历";
                start.Text=Preferences.AutoStart ? "关闭开机启动" : "开启开机启动";
            };
            tray=new Forms.NotifyIcon { Text="项目日历",ContextMenuStrip=menu };
            trayIcon=new TrayIcon(tray);
            tray.Visible=true;
            tray.MouseClick+=(s,e)=>{
                if(e.Button!=Forms.MouseButtons.Left || popup.Hold) return;
                if(popup.IsVisible) popup.Hide();
                // A tray click can deactivate the flyout before NotifyIcon sends MouseClick.
                else if((DateTime.UtcNow-popup.HiddenAt).TotalMilliseconds>290) Activate();
            };
        }
        private void QueueMonthSave()
        {
            if(monthSaveQueued || closing) return;
            monthSaveQueued=true;
            // Let WPF lay out and paint the new calendar before writing preferences.
            widget.Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{
                monthSaveQueued=false;
                if(!closing) Save();
            }));
        }
        internal void Save()
        {
            try { Prefs.Save(); }
            catch(Exception e) {
                if(!saveWarning) log?.Write("设置保存失败",e);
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
            Todos.Sync(Store.Personal.LastLoadedPath??Prefs.Workbook(WorkbookKind.Personal),Store.Data,today);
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
            log?.Write(show ? "显示桌面日历" : "隐藏桌面日历");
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
            Prefs.DesktopMonths=1;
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

        internal async void OpenWorkbook(WorkbookKind kind)
        {
            string path=Prefs.Workbook(kind);
            if(!File.Exists(path))
            {
                ShowPage(CalendarPopup.Page.Settings);
                return;
            }
            try {
                popup.Hide();
                if(kind==WorkbookKind.Personal && versionList!=null) await versionList.Pending;
                if(closing || path!=Prefs.Workbook(kind)) return;
                Process.Start(new ProcessStartInfo(path) { UseShellExecute=true });
            } catch(Exception e) { Report("请用 Excel 或 WPS 打开排期表。"+e.Message); }
        }
        private void OpenLogs()
        {
            try {
                Directory.CreateDirectory(log.Folder);
                Process.Start(new ProcessStartInfo(log.Folder) { UseShellExecute=true });
            } catch(Exception e) { Report("无法打开日志文件夹。"+e.Message); }
        }
        internal void OpenFolder(WorkbookKind kind)
        {
            try {
                string dir=Path.GetDirectoryName(Prefs.Workbook(kind));
                if(!Directory.Exists(dir)) dir=AppDomain.CurrentDomain.BaseDirectory;
                Process.Start(new ProcessStartInfo(dir) { UseShellExecute=true });
            } catch(Exception e) { Report("无法打开文件夹。"+e.Message); }
        }
        internal async void ChooseWorkbook(WorkbookKind kind)
        {
            if(popup.Hold) return;
            string title=Preferences.Title(kind);
            var picker=new Microsoft.Win32.OpenFileDialog {
                Title="选择"+title+"表",Filter="Excel 工作簿 (*.xlsx)|*.xlsx",CheckFileExists=true,
                InitialDirectory=Path.GetDirectoryName(Prefs.Workbook(kind))
            };
            popup.Hold=true;
            try
            {
                if(picker.ShowDialog(popup)!=true) return;
                await Prefs.SelectWorkbook(kind,picker.FileName);
                if(closing) return;
                Store.Source(kind).Observe(Prefs.Workbook(kind));
                Save();
                Render();
            }
            catch(Exception e) { Report(title+"表未更换。\n"+WorkbookSource.Describe(e)); }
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
            versionList?.Dispose();
            Store.Dispose();
            if(tray!=null) {
                tray.Visible=false;
                tray.ContextMenuStrip.Dispose();
                trayIcon?.Dispose();
                tray.Dispose();
            }
            if(desktop!=null) {
                desktop.Dispose();
                Save();
            }
        }
    }
}
