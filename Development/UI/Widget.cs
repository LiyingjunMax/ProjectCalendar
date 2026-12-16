using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using ProjectCalendar.Core;
using ProjectCalendar.Native;
using static ProjectCalendar.UI.Design;

namespace ProjectCalendar.UI
{
    internal sealed class Widget : Window
    {
        public const int BaseWidth=432, BaseHeight=344+MonthView.DesktopRowsHeight;
        private readonly DesktopPage page=new DesktopPage();
        internal double LogicalHeight=>page.LogicalHeight;
        internal int Corner=>page.Corner;

        public Widget()
        {
            Title="项目日历 · 桌面";
            WindowStyle=WindowStyle.None;
            ResizeMode=ResizeMode.NoResize;
            AllowsTransparency=true;
            Background=Brushes.Transparent;
            ShowActivated=false;
            ShowInTaskbar=false;
            UseLayoutRounding=true;
        }

        internal void Update(Schedule data,DateTime today,Preferences pref,string error,WeeklyTodos todos)
        {
            var surface=page.Build(data,today,pref,error,todos);
            Width=Math.Round(BaseWidth*pref.Scale);
            Height=Math.Round(LogicalHeight*pref.Scale);
            surface.Width=surface.Height=double.NaN;
            Content=surface;
        }

        internal static Border Build(Schedule data,DateTime today,Preferences pref,string error="",WeeklyTodos todos=null)
            => new DesktopPage().Build(data,today,pref,error,todos);
    }

    // Navigation lives outside each workbook snapshot. Only an explicit version choice
    // overrides the automatic nearest release, and a new day returns to the live view.
    internal sealed partial class DesktopPage
    {
        private readonly Grid body=new Grid();
        private Schedule data;
        private DateTime today,month;
        private DateTime? target;
        private bool ShowTarget=>target.HasValue && target.Value>today;
        private string versionName;
        private DesktopInk ink;
        private bool warning;
        private ProjectVersion current,version;

        internal int Corner=>ink.Corner;
        internal Border Build(Schedule model,DateTime day,Preferences pref,string error,WeeklyTodos weekly)
        {
            data=model;
            todos=weekly;
            if(today!=day || todoPage>=PageCount) todoPage=0;
            ink=new DesktopInk(pref.DarkText,pref.Style);
            warning=!string.IsNullOrWhiteSpace(error);
            current=data.Current(day) ?? data.Versions.Where(v=>v.Start>day).OrderBy(v=>v.Start).FirstOrDefault()
                ?? data.Versions.LastOrDefault();
            if(today!=day || (versionName!=null && !model.Versions.Any(v=>v.Name==versionName)))
            {
                today=day.Date;
                versionName=null;
                month=MonthView.MonthOf(today);
                target=null;
            }
            Draw();
            if(body.Parent is Border old) old.Child=null;
            var pane=DesktopGlass.Make(body,pref.Glass,pref.DarkText,ink.Corner,LogicalHeight);
            pane.Width=Widget.BaseWidth;
            pane.Height=LogicalHeight;
            return pane;
        }

        private void Draw()
        {
            version=data.Versions.FirstOrDefault(v=>v.Name==versionName) ?? current;
            if(version==current) versionName=null;
            var next=version?.NextStage(today);
            // Keep the calendar grid under the pointer when the extra row appears.
            var heading=Header();
            var versionRow=VersionLine();
            var stages=Stages(next);
            var navigation=MonthHeader();
            var panel=Column(heading,versionRow,stages,NextLine(next));
            if(ShowTarget)
            {
                versionRow.Height=34;
                stages.Height=60;
                navigation.Height=32;
                panel.Children.Add(TargetLine(target.Value));
            }
            panel.Children.Add(navigation.Space(4,ShowTarget ? 0 : 13));
            panel.Children.Add(MonthView.Build(data,month,today,target??today,SelectDate,ink));
            panel.Children.Add(Divider().Space(3,4,3,TodoRows==0 ? 10 : 0));
            panel.Children.Add(HolidayLine());
            if(TodoRows>0) panel.Children.Add(Tasks());
            body.Children.Clear();
            body.Children.Add(panel);
        }

        private FrameworkElement Divider()
        {
            var line=new Border { Height=1,Background=Paint(ink.Rule) };
            if(!ink.Song) return line;
            var center=Box(ink.Type("◆",7,ink.Accent),"#00000000",0);
            var marked=new Grid { Height=1 };
            marked.Children.Add(line);
            center.Height=12;
            center.Margin=new Thickness(0,-6,0,-5);
            marked.Children.Add(center);
            return marked;
        }

        private static Button Control(UIElement face,string label,Action click,double height,double width=double.NaN)
        {
            var button=ActionButton(face,label,click,height,width);
            button.Focusable=false;
            return button;
        }
        private Button Arrow(int step,string label,Action click)
            => Control(Icon(step<0 ? ArrowLeft : ArrowRight,16,ink.Sub),label,click,31,30);

        private Grid Header()
        {
            string stamp=today.ToString(ink.Mono ? "yyyy.MM.dd" : ink.Song ? "yyyy 年 M 月 d 日" : "yyyy年M月d日");
            var date=ink.Type(stamp,ink.Mono ? 32 : 26,ink.Main,ink.Mono);
            var weekday=ink.Type(Week(today),14,ink.Song ? "#FFFFFF" : ink.Sub);
            var label=Box(weekday,ink.Song ? "#AA4835" : "#00000000",2,ink.Song ? 5 : 0,ink.Song ? 2 : 0);
            var browsing=target!=null || month!=MonthView.MonthOf(today);
            var caption=Row(date);
            if(browsing && ink.Clear)
            {
                var detail=Column(label,ink.Type(LunarCalendar.Full(today),11,ink.Quiet));
                detail.VerticalAlignment=VerticalAlignment.Center;
                caption.Children.Add(detail.Space(10));
            }
            else
            {
                caption.Children.Add(label.Space(12,4));
                if(ink.Clear) caption.Children.Add(ink.Type(LunarCalendar.Full(today),12.5,ink.Quiet).Space(9,5));
            }
            var grip=Box(Icon(Move,18,ink.Quiet),"#01000000",2,8,8);
            grip.Cursor=Cursors.SizeAll;
            grip.ToolTip="长按拖动日历，拖动边缘等比缩放";
            AutomationProperties.SetName(grip,"长按移动日历");
            DesktopHost.SetMoveHandle(grip,true);
            var actions=Row();
            if(browsing) actions.Children.Add(TodayButton(ReturnToday,ink).Space(0,0,4));
            actions.Children.Add(grip);
            return Pair(caption,actions,46).Space(3,-5,0,5);
        }

        private FrameworkElement NavigationPair(Button previous,Button following)
        {
            var hairline=new Border { Width=.7,Height=14,Background=Paint(ink.Rule) };
            return Row(previous,hairline,following);
        }

        private Grid VersionLine()
        {
            if(version==null) return Pair(ink.Type("近期安排",18,ink.Main,true),
                ink.Type("从托盘打开团队排期添加版本",12,ink.Quiet),38).Space(4,0,4);
            var name=ink.Type(version.Name,17,ink.Main,!ink.Clear);
            name.ToolTip=version.Name;
            name.HorizontalAlignment=HorizontalAlignment.Left;
            var actions=Row();
            if(version!=current)
                actions.Children.Add(Control(ink.Type("返回当前版本",12.5,ink.Accent),
                    "返回当前版本",()=>{ versionName=null; ReturnToday(); },30,100));
            if(data.Versions.Count>1)
                actions.Children.Add(NavigationPair(VersionArrow(data,version,-1,ChangeVersion,ink),
                    VersionArrow(data,version,1,ChangeVersion,ink)));
            return Pair(name.Space(4,0,8),actions,38);
        }
        private void ChangeVersion(ProjectVersion chosen)
        {
            versionName=chosen.Name;
            if(chosen==current) ReturnToday();
            else GoTo(chosen.NextStage(today)?.Date ?? chosen.Release);
        }

        private FrameworkElement Stages(Milestone next)
        {
            var list=new UniformGrid { Rows=2,Columns=2,Height=64 };
            if(version==null)
            {
                foreach(var item in data.Milestones.Where(x=>x.Date>=today).Take(4))
                    list.Children.Add(Stage(item,item.Kind,item==next));
                if(list.Children.Count==0) return Pair(ink.Type("暂无排期",15,ink.Quiet),Row(),64).Space(4);
            }
            else foreach(var kind in new[]{MilestoneKind.Art,MilestoneKind.Branch,MilestoneKind.Preview,MilestoneKind.Release})
            {
                var item=version.Milestones.FirstOrDefault(x=>x.Kind==kind);
                list.Children.Add(Stage(item,kind,item!=null && item==next));
            }
            return list;
        }

        private FrameworkElement Stage(Milestone item,MilestoneKind kind,bool upcoming)
        {
            string color=ink.DotColor(kind);
            var marker=new Border {
                Child=Dot(color,upcoming ? 7 : 6), Width=13, Height=13, CornerRadius=new CornerRadius(8),
                BorderBrush=Paint(color),BorderThickness=new Thickness(upcoming ? .8 : 0)
            };
            string title=item==null ? StageName(kind) : StageName(item);
            var label=ink.Type(title,13.5,upcoming ? color : ink.Main,upcoming && !ink.Clear);
            label.Width=68;
            var line=Row(marker.Space(0,0,7),label,
                ink.Type(item==null ? "待定" : item.Date.ToString("MM/dd"),13,ink.Sub),
                ink.Type(item==null ? "" : Week(item.Date),12,ink.Quiet).Space(7)).Space(4);
            if(item==null) { line.Opacity=.61; return line; }
            var go=Control(line,"跳转到"+title+"  "+item.Date.ToString("yyyy年M月d日"),()=>GoTo(item.Date),30);
            go.HorizontalContentAlignment=HorizontalAlignment.Left;
            if(item.Date<today) go.Opacity=.68;
            return go;
        }

        private FrameworkElement NextLine(Milestone item)
        {
            if(item==null) return Pair(ink.Type(version==null ? "暂无版本排期" : "本版本节点已完成",14,ink.Quiet),Row(),39).Space(4);
            var color=ink.DotColor(item.Kind);
            string prefix=item.Date==today ? "今天" : "下个节点";
            var heading=Row(ink.Type(prefix,13,ink.Sub).Space(0,0,10),ink.Type(StageName(item),14,color,!ink.Clear));
            var remaining=WorkdayPhrase(data,today,item.Date,color,ink);
            var row=Pair(heading.Space(0,0,8),remaining,33);
            var strip=Box(row,ink.Dark ? "#25FFFFFF" : "#390D1215",2,9);
            var go=Control(strip,prefix+"  "+StageName(item)+"  "+item.Date.ToString("yyyy年M月d日")+"  "+PlainText(remaining),()=>GoTo(item.Date),39);
            go.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            return go;
        }

        private FrameworkElement TargetLine(DateTime date)
        {
            var day=Row(Icon(DateIcon,15,ink.Accent).Space(0,0,6),ink.Type(date.ToString("MM/dd")+" "+Week(date),13,ink.Sub));
            var distance=DayDistance(date,"距离目标日有",ink.Accent,13);
            return Pair(day,distance,28).Space(9,0,10);
        }

        private void SelectDate(DateTime date)
        {
            if(target!=date) { GoTo(date); return; }
            target=null;
            Draw();
        }

        private void GoTo(DateTime date)
        {
            if(date.Year<1901 || date.Year>2100) return;
            month=MonthView.MonthForSelection(month,date);
            target=date==today ? (DateTime?)null : date;
            Draw();
        }
        private void ReturnToday()
        {
            month=MonthView.MonthOf(today);
            target=null;
            Draw();
        }
        private void ShiftMonth(int step)
        {
            var next=month.AddMonths(step);
            if(next.Year<1901 || next.Year>2100) return;
            month=next;
            target=null;
            Draw();
        }
        private FrameworkElement MonthHeader()
        {
            var nav=NavigationPair(Arrow(-1,"上个月",()=>ShiftMonth(-1)),Arrow(1,"下个月",()=>ShiftMonth(1)));
            var title=ink.Type(month.ToString(ink.Mono ? "yyyy / MM" : "yyyy年M月"),16,ink.Main,!ink.Clear);
            var legend=Row(MonthView.Bar(ink.Work,11,2),ink.Type("工作",11.5,ink.Sub).Space(5,0,11),
                MonthView.Bar(ink.Rest,11,2),ink.Type("休息",11.5,ink.Sub).Space(5));
            return Pair(Row(title,legend.Space(18,1)),nav,39);
        }

        private TextBlock DayDistance(DateTime date,string prefix,string color,double size,int? length=null)
        {
            // One line box and one typeface keep CJK, punctuation and digits on a
            // shared baseline. Use colour and weight alone for emphasis.
            var phrase=ink.Type("",size);
            phrase.FontFamily=new FontFamily(ink.Song ? "STKaiti, KaiTi, Microsoft YaHei UI" : "Microsoft YaHei UI");
            phrase.TextAlignment=TextAlignment.Center;
            Run Highlight(int n) => new Run(n.ToString()) { Foreground=Paint(color),FontWeight=FontWeights.SemiBold };
            phrase.Inlines.Add(new Run(prefix));
            phrase.Inlines.Add(Highlight((date-today).Days));
            phrase.Inlines.Add(new Run(data.IsEstimated(today,date) ? "天(约" : "天("));
            phrase.Inlines.Add(Highlight(data.Workdays(today,date)));
            phrase.Inlines.Add(new Run("个工作日)"));
            if(length.HasValue)
            {
                phrase.Inlines.Add(new Run("，"));
                phrase.Inlines.Add(Highlight(length.Value));
                phrase.Inlines.Add(new Run("天假期！"));
            }
            AutomationProperties.SetName(phrase,PlainText(phrase));
            return phrase;
        }

        private FrameworkElement HolidayLine()
        {
            if(warning) return Pair(ink.Type("排期未更新",14,ink.Warn,true),ink.Type("请在托盘查看原因",13,ink.Sub),40).Space(4,0,4);
            var holiday=data.NextHoliday(today);
            if(holiday==null) return Pair(ink.Type("下一假期尚未公布",14,ink.Sub),Row(),40).Space(4);
            var phrase=DayDistance(holiday.Start,"下个假期还有",ink.Rest,14,holiday.Length);
            string label=PlainText(phrase);
            string range=holiday.Start.ToString("yyyy年M月d日");
            if(holiday.End!=holiday.Start)
                range+=" 至 "+holiday.End.ToString(holiday.Start.Year==holiday.End.Year ? "M月d日" : "yyyy年M月d日");
            var button=Control(phrase,label+"  "+holiday.Name+"  "+range,()=>GoTo(holiday.Start),40);
            button.ToolTip=holiday.Name+"  "+range;
            return button;
        }
    }
}
