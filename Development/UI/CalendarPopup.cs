using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ProjectCalendar.Core;
using static ProjectCalendar.UI.Design;

namespace ProjectCalendar.UI
{
    internal sealed partial class CalendarPopup : Window
    {
        private readonly Controller app;
        private readonly Viewbox box=new Viewbox();
        private readonly ResourceDictionary styles;
        private TextBlock clock;
        private Schedule data=Schedule.Empty;
        private DateTime today, month, selected;
        private string versionName;
        internal bool Hold;
        internal enum Page { Calendar, Versions, Settings }
        private Page page;
        private string error="";
        private const int PanelWidth=390,PanelHeight=418+MonthView.PopupRowsHeight;
        internal DateTime HiddenAt { get; private set; }
        private readonly DispatcherTimer clockTimer=new DispatcherTimer { Interval=TimeSpan.FromSeconds(1) };

        public CalendarPopup(Controller app)
        {
            this.app=app;
            using(var source=typeof(CalendarPopup).Assembly.GetManifestResourceStream("ProjectCalendar.Chrome.xaml"))
                styles=(ResourceDictionary)System.Windows.Markup.XamlReader.Load(source);
            Title="项目日历";
            WindowStyle=WindowStyle.None;
            ShowInTaskbar=false;
            AllowsTransparency=true;
            ResizeMode=ResizeMode.NoResize;
            Background=Brushes.Transparent;
            Topmost=true;
            Content=box;
            Width=PanelWidth;
            Height=PanelHeight;
            TextOptions.SetTextFormattingMode(this,TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(this,TextRenderingMode.Grayscale);
            clockTimer.Tick+=(s,e)=>{ if(clock!=null) clock.Text=DateTime.Now.ToString("HH:mm:ss"); };
            IsVisibleChanged+=(s,e)=>{
                if(IsVisible) clockTimer.Start();
                else { clockTimer.Stop(); HiddenAt=DateTime.UtcNow; }
            };
            Deactivated+=(s,e)=>{ if(!Hold && IsVisible) Hide(); };
            PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Escape) { Hide(); e.Handled=true; }
                else if(NavigateCalendar(e.Key)) e.Handled=true;
            };
        }

        internal bool NavigateCalendar(Key key)
        {
            if(page!=Page.Calendar) return false;
            switch(key)
            {
                case Key.PageDown: ShiftMonth(1); break;
                case Key.PageUp: ShiftMonth(-1); break;
                case Key.Home: ReturnToday(); break;
                case Key.Right: SelectDay(selected.AddDays(1)); break;
                case Key.Left: SelectDay(selected.AddDays(-1)); break;
                case Key.Up: SelectDay(selected.AddDays(-7)); break;
                case Key.Down: SelectDay(selected.AddDays(7)); break;
                default: return false;
            }
            return true;
        }

        internal void Prepare(Schedule model, DateTime now, string message, Page target=Page.Calendar)
        {
            data=model;
            today=selected=now.Date;
            month=MonthView.MonthOf(today);
            error=message;
            versionName=null;
            page=target;
            Render();
        }
        internal void Sync(Schedule model, DateTime day, string message)
        {
            if(today!=day.Date && selected==today)
            {
                selected=day.Date;
                month=MonthView.MonthOf(selected);
            }
            today=day.Date;
            data=model;
            error=message;
            if(IsVisible) Render();
        }
        internal void SelectDay(DateTime date) => SelectDay(date,MonthView.MonthForSelection(month,date));
        private void SelectDay(DateTime date,DateTime displayedMonth)
        {
            if(date.Year<1901 || date.Year>2100) return;
            month=displayedMonth;
            selected=date.Date;
            Navigate(Page.Calendar);
        }
        private void ReturnToday() => SelectDay(today,MonthView.MonthOf(today));
        private void ShiftMonth(int offset)
        {
            var next=month.AddMonths(offset);
            int day=Math.Min(selected.Day,DateTime.DaysInMonth(next.Year,next.Month));
            SelectDay(next.AddDays(day-1),next);
        }
        internal void Navigate(Page target)
        {
            page=target;
            Render();
        }
        internal FrameworkElement Surface => (FrameworkElement)box.Child;
        private void Render()
        {
            clock=null;
            var pane=page==Page.Calendar ? Calendar() : page==Page.Versions ? Versions() : Settings();
            var root=PopupFrame(pane);
            root.Resources=styles;
            root.Width=PanelWidth;
            root.Height=PanelHeight;
            box.Child=root;
        }
        private Grid PageLayout(UIElement header, UIElement content, UIElement footer)
        {
            var panel=new Grid();
            panel.RowDefinitions.Add(new RowDefinition { Height=GridLength.Auto });
            panel.RowDefinitions.Add(new RowDefinition());
            panel.RowDefinitions.Add(new RowDefinition { Height=GridLength.Auto });
            panel.Children.Add(header);
            var scroll=new ScrollViewer { Content=content, VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled, Focusable=false, PanningMode=PanningMode.VerticalOnly };
            Grid.SetRow(scroll,1);
            panel.Children.Add(scroll);
            Grid.SetRow(footer,2);
            panel.Children.Add(footer);
            return panel;
        }
        private Grid Calendar()
        {
            clock=Text(DateTime.Now.ToString("HH:mm:ss"),32);
            clock.FontFamily=new FontFamily("Segoe UI");
            clock.FontWeight=FontWeights.Light;
            var tools=Row();
            if(selected!=today || month!=MonthView.MonthOf(today))
                tools.Children.Add(TodayButton(ReturnToday).Space(0,0,8));
            tools.Children.Add(IconButton(SettingsIcon,"设置",()=>Navigate(Page.Settings)));
            tools.Children.Add(IconButton(CloseIcon,"关闭",Hide));
            var head=Pair(clock,tools,43);
            var subtitle=Text(today.ToString("yyyy年M月d日  ")+Week(today)+"    农历"+LunarCalendar.Full(today),12.5,Soft);
            subtitle.ToolTip=subtitle.Text;
            var holiday=data.NextHoliday(today);
            FrameworkElement holidayLink=new Border();
            if(holiday!=null)
            {
                var label=Text("距"+holiday.Name+" "+Countdown(data,today,holiday.Start),12,Aqua);
                label.MaxWidth=141;
                string range=holiday.Start.ToString("M月d日");
                if(holiday.Start!=holiday.End) range+=" 至 "+holiday.End.ToString("M月d日");
                holidayLink=ActionButton(label.Space(5,0,3),"查看"+holiday.Name+"假期  "+range,
                    ()=>SelectDay(holiday.Start),27);
            }
            var nav=Pair(Text(month.ToString("yyyy 年 M 月"),16),
                Row(IconButton(ArrowLeft,"上个月",()=>ShiftMonth(-1)),
                    IconButton(ArrowRight,"下个月",()=>ShiftMonth(1))),40);
            var days=MonthView.Build(data,month,today,selected,SelectDay);
            var date=(selected==today ? "今天   " : "")+selected.ToString("M 月 d 日   ")+Week(selected);
            var versions=ActionButton(Row(Icon(Layers,15,Aqua),Text("版本排期",13,Aqua).Space(5,0,3),Icon(ArrowRight,14,Aqua)),
                "查看所有版本的排期",()=>Navigate(Page.Versions),32,102);
            var tab=Pair(Text(date,15),versions,37);
            var header=Column(head,Pair(subtitle,holidayLink,27).Space(1,0,0,8),Rule(),nav.Space(0,4),days,
                Rule().Space(0,8),tab.Space(0,3));
            return PageLayout(header,Agenda(),Footer());
        }

        private Button NextNode(Milestone next,DateTime from,bool showVersion)
        {
            var date=next.Date.ToString(next.Date.Year==from.Year ? "M 月 d 日" : "yyyy.MM.dd");
            var top=Text((next.IsStage ? "下个节点" : SourceLabel(next)+"节点")+"    "+date+"  "+Week(next.Date),12,Muted);
            var title=StageName(next);
            if(showVersion && !string.IsNullOrEmpty(next.VersionName)) title+="    "+next.VersionName;
            var color=Tint(next.Kind);
            var text=Column(top,Text(title,14.5).Space(0,4));
            text.VerticalAlignment=VerticalAlignment.Center;
            var caption=WorkdayPhrase(data,from,next.Date,color,prefix:from==today ? "剩余" : "相隔");
            var right=Row(caption,Icon(ArrowRight,15,Muted).Space(7));
            var main=Pair(text,right,56);
            var line=new Border { Child=main, BorderBrush=Paint(color), BorderThickness=new Thickness(2,0,0,0),
                Padding=new Thickness(11,0,6,0), Background=Paint("#0DD5E9FA") };
            var link=ActionButton(line,"查看 "+next.Title,()=>SelectDay(next.Date),64);
            link.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            link.Padding=new Thickness(0);
            link.ToolTip=title+"    "+date+"  "+Week(next.Date);
            return link;
        }

        private StackPanel Agenda()
        {
            var body=Column();
            var day=data.Day(selected);
            if(error.Length>0)
            {
                var warning=Text(error,12.5,Amber);
                warning.TextWrapping=TextWrapping.Wrap;
                body.Children.Add(warning.Space(0,1,0,8));
            }
            var items=data.On(selected);
            var festival=FestivalCalendar.Name(selected);
            var status=day.IsWorkday ? "工作日" : "休息日";
            if(day.IsOverride) status="公司安排  "+(day.IsWorkday ? "上班" : "休息");
            var lunar=selected==today ? "" : LunarCalendar.Full(selected);
            var detail=Text("",12.5,day.IsWorkday ? Soft : Aqua);
            foreach(var part in new[]{status,festival,day.Name,lunar}.Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct())
            {
                if(detail.Inlines.Count!=0) detail.Inlines.Add(new Run("    "));
                var run=new Run(part);
                if(day.IsWorkday && part==festival) run.Foreground=Paint(FestivalGold);
                detail.Inlines.Add(run);
            }
            detail.TextWrapping=TextWrapping.Wrap;
            var summary=new DockPanel();
            var count=Text(items.Count==0 ? "暂无安排" : items.Count+" 项安排",12,Muted).Space(8);
            DockPanel.SetDock(count,Dock.Right);
            summary.Children.Add(count);
            summary.Children.Add(detail);
            body.Children.Add(summary.Space(0,0,2,10));
            if(day.IsEstimated)
            {
                body.Children.Add(Text("该年度未配置官方假期，暂按双休计算",12.5,Amber).Space(0,0,0,6));
            }
            bool firstItem=true;
            foreach(var item in items)
            {
                if(!firstItem) body.Children.Add(Rule().Space(15));
                firstItem=false;
                var title=Text(StageName(item),14);
                title.TextWrapping=TextWrapping.Wrap;
                var first=new DockPanel();
                first.Children.Add(Dot(Tint(item.Kind),6).Space(1,0,8));
                first.Children.Add(title);
                var details=string.Join("   ·   ",new[] {SourceLabel(item),item.VersionName,item.Kind==MilestoneKind.Custom ? null : item.Owner,item.Note}.Where(x=>!string.IsNullOrWhiteSpace(x)));
                var block=Column(first);
                if(details.Length>0) {
                    var sub=Text(details,12.5,Muted);
                    sub.TextWrapping=TextWrapping.Wrap;
                    block.Children.Add(sub.Space(15,4));
                }
                body.Children.Add(block.Space(0,8,4,9));
            }
            var next=app.Todos.Next(data,selected.AddDays(1));
            if(next!=null && items.Count==0) body.Children.Add(NextNode(next,selected,true));
            return body;
        }
        private UIElement Footer()
        {
            Button Open(WorkbookKind kind)
            {
                var name=Preferences.Title(kind);
                var button=ActionButton(Row(Icon(File,15,Aqua),Text(name,13,Aqua).Space(5)),
                    "打开"+name+"表",()=>app.OpenWorkbook(kind),34,92);
                button.ToolTip="打开"+name+"表\n"+app.Prefs.Workbook(kind);
                return button;
            }
            var open=Row(Open(WorkbookKind.Team),Open(WorkbookKind.Personal));
            string status=error!="" ? "更新失败" : app.Store.LastRead?.ToString("HH:mm:ss 已读取") ?? "等待读取";
            var read=Text(status,12,error!="" ? Amber : Muted);
            var refresh=IconButton(RefreshIcon,"重新读取排期表",()=>{
                read.Text="正在读取…";
                app.Store.Refresh();
            });
            return Column(Rule().Space(0,8),Pair(open,Row(read.Space(0,0,7),refresh),40).Space(0,7));
        }

        private UIElement PageTitle(string name)
        {
            return Column(Pair(Row(IconButton(ArrowBack,"返回日历",()=>Navigate(Page.Calendar)),Text(name,17).Space(6)),
                IconButton(CloseIcon,"关闭",Hide),48),Rule().Space(0,5,0,12));
        }
        private ProjectVersion DisplayedVersion()
        {
            // A null selection follows the current release across reloads and day changes.
            var all=data.Versions;
            return all.FirstOrDefault(x=>x.Name==versionName) ?? data.Current(today) ??
                all.FirstOrDefault(x=>x.Start>today) ?? all.LastOrDefault();
        }
        private void ChangeVersion(ProjectVersion chosen)
        {
            versionName=chosen==data.Current(today) ? null : chosen.Name;
            Navigate(Page.Versions);
        }
        private Grid Versions()
        {
            var body=Column();
            var all=data.Versions;
            if(all.Count==0)
            {
                body.Children.Add(Text("请在 Excel 的「版本排期」中添加一个版本。",13,Soft).Space(2,16));
                return PageLayout(PageTitle("版本排期"),body,Footer());
            }
            var v=DisplayedVersion();
            var current=data.Current(today);
            var title=Text(v.Name,19);
            title.ToolTip=v.Name;
            var switcher=all.Count>1 ? Row(Text((all.ToList().IndexOf(v)+1)+" / "+all.Count,12,Muted),
                VersionArrow(data,v,-1,ChangeVersion),VersionArrow(data,v,1,ChangeVersion)) : Row();
            body.Children.Add(Pair(title,switcher,39));
            FrameworkElement shortcut=new Border();
            if(current!=null && current!=v)
            {
                shortcut=LabelButton("回到当前版本",()=>{
                    versionName=null;
                    Navigate(Page.Versions);
                },Aqua);
            }
            else if(current==v) shortcut=Text("当前版本",12.5,Aqua);
            body.Children.Add(Pair(Text(SpanText(v),14,Soft),shortcut,32));
            var remaining=v.Release<today ? "已上线" : v.Start>today ? "未开始" : v.Release==today ? "今日上线" :
                "剩余 "+Countdown(data,today,v.Release);
            body.Children.Add(Pair(Text(Duration(data,v),13,Soft),Text(remaining,13,White),32).Space(0,0,0,9));
            if(data.IsEstimated(v.Start,v.Release))
                body.Children.Add(Text("部分日期暂按双休计算",12,Amber).Space(0,0,0,10));
            var next=v.NextStage(today);
            if(next!=null) body.Children.Add(NextNode(next,today,false).Space(0,1,0,12));
            body.Children.Add(Pair(Text("版本节点",13,Soft),Text(v.Milestones.Count+" 项",12,Muted),32));
            body.Children.Add(Rule());
            foreach(var item in v.Milestones)
            {
                var color=Tint(item.Kind);
                var name=Text(StageName(item),14);
                var caption=Countdown(data,today,item.Date);
                if(app.Todos.Done(item)) caption="已完成";
                else if(item.Date>today) caption="还有 "+caption;
                if(!item.IsStage) caption=SourceLabel(item)+"   ·   "+caption;
                if(item.Kind!=MilestoneKind.Custom && !string.IsNullOrEmpty(item.Owner)) caption+="   ·   "+item.Owner;
                var text=Column(name,Text(caption,12,Muted).Space(0,3));
                text.VerticalAlignment=VerticalAlignment.Center;
                var date=Text(item.Date.ToString("MM/dd  ")+Week(item.Date),13.5,Soft);
                var line=new DockPanel();
                line.Children.Add(Dot(color,6).Space(1,0,8));
                line.Children.Add(Pair(text,Row(date,Icon(ArrowRight,15,Muted).Space(8)),50));
                var jump=ActionButton(line,"查看 "+item.Title+" 当天的安排",()=>SelectDay(item.Date),57);
                jump.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                jump.Padding=new Thickness(0,0,5,0);
                if(item.Date<today) jump.Opacity=0.72;
                body.Children.Add(jump.Space(0,2,0,3));
            }
            return PageLayout(PageTitle("版本排期"),body,Footer());
        }
    }
}
