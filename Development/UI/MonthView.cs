using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ProjectCalendar.Core;
using static ProjectCalendar.UI.Design;

namespace ProjectCalendar.UI
{
    internal static partial class MonthView
    {
        // The space between weeks belongs to neither date. Keep fills and frames
        // at their original height, including at fractional display scales.
        private const int Weeks=6, DesktopCell=49, PopupCell=46;
        private const int DesktopRow=DesktopCell+6, PopupRow=PopupCell+4;
        internal const int DesktopRowsHeight=Weeks*DesktopRow, PopupRowsHeight=Weeks*PopupRow;

        internal static DateTime MonthOf(DateTime date) => new DateTime(date.Year,date.Month,1);

        private static DateTime GridStart(DateTime month)
        {
            var first=MonthOf(month);
            return first.AddDays(-((int)first.DayOfWeek+6)%7);
        }

        // A page includes the leading and trailing dates of adjacent months.
        internal static DateTime MonthForSelection(DateTime month,DateTime date)
        {
            var start=GridStart(month);
            return date>=start && date<start.AddDays(Weeks*7) ? month : MonthOf(date);
        }

        internal static Border Bar(string color,double width,double height=3)
        {
            var line=Box(null,color,1);
            line.Width=width;
            line.Height=height;
            line.SnapsToDevicePixels=true;
            return line;
        }

        // Fixed bands keep the baselines aligned across a week, including dates
        // with no markers. Font fallback must not change a neighbouring band.
        private static void Band(Grid rows,FrameworkElement child,int height)
        {
            Grid.SetRow(child,rows.RowDefinitions.Count);
            rows.RowDefinitions.Add(new RowDefinition { Height=new GridLength(height) });
            if(child is TextBlock text)
            {
                text.TextAlignment=TextAlignment.Center;
                text.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;
                text.LineHeight=height;
            }
            child.VerticalAlignment=VerticalAlignment.Center;
            rows.Children.Add(child);
        }

        private static Grid MoreMark(string color,int size)
        {
            var plus=new Grid { Width=size,Height=size,SnapsToDevicePixels=true };
            plus.Children.Add(new Border { Width=size,Height=1,Background=Paint(color) });
            plus.Children.Add(new Border { Width=1,Height=size,Background=Paint(color) });
            return plus;
        }

        // A single set of fine rules behind the dates keeps the grid independent
        // of the 42 hit targets, even at fractional scale factors.
        private static FrameworkElement RuledMonth(UniformGrid dates,DesktopInk ink)
        {
            var table=new Grid { Height=dates.Height };
            var lines=new Grid { IsHitTestVisible=false };
            var stroke=Paint(ink.Dark ? "#2D1A3638" : "#22FFFFFF");
            for(int i=0;i<7;i++) lines.ColumnDefinitions.Add(new ColumnDefinition());
            for(int i=0;i<Weeks;i++) lines.RowDefinitions.Add(new RowDefinition());
            for(int i=0;i<Weeks;i++)
            {
                var line=new Border { Background=stroke,Height=.7,VerticalAlignment=VerticalAlignment.Top };
                Grid.SetRow(line,i);
                Grid.SetColumnSpan(line,7);
                lines.Children.Add(line);
            }
            for(int i=1;i<7;i++)
            {
                var line=new Border { Background=stroke,Width=.7,HorizontalAlignment=HorizontalAlignment.Left };
                Grid.SetColumn(line,i);
                Grid.SetRowSpan(line,Weeks);
                lines.Children.Add(line);
            }
            table.Children.Add(lines);
            table.Children.Add(dates);
            return table;
        }

        // Both calendars use the same workday rules, event colours and Monday-first weeks.
        internal static FrameworkElement Build(Schedule data,DateTime month,DateTime today,
            DateTime selected,Action<DateTime> select,DesktopInk ink=null)
            => BuildMonth(data,month,today,selected,select,ink,Layout.Full);

        private static FrameworkElement BuildMonth(Schedule data,DateTime month,DateTime today,
            DateTime selected,Action<DateTime> select,DesktopInk ink,Layout layout,int weeks=Weeks)
        {
            bool desktop=ink!=null;
            ink=ink??new DesktopInk(false);
            bool full=layout==Layout.Full;
            bool compact=layout==Layout.Mini || layout==Layout.Wide;
            bool narrow=layout==Layout.Narrow || layout==Layout.Mini;
            int height=compact ? (weeks<6 ? 25 : 22) : desktop ? DesktopCell : PopupCell;
            int weekHeight=compact ? 15 : desktop ? 25 : 28;
            var names=new UniformGrid { Rows=1,Columns=7,Height=weekHeight };
            foreach(char name in "一二三四五六日")
            {
                var label=ink.Type(full && ink.Clear ? "周"+name : name.ToString(),compact ? 10 : 11.5,desktop ? ink.Quiet : Soft);
                label.TextAlignment=TextAlignment.Center;
                names.Children.Add(label);
            }
            int gridHeight=compact ? 138 : !full ? 306 : desktop ? DesktopRowsHeight : PopupRowsHeight;
            var grid=new UniformGrid { Rows=weeks,Columns=7,Height=gridHeight };
            var monday=GridStart(month);
            for(int i=0;i<weeks*7;i++)
            {
                DateTime date=monday.AddDays(i);
                if(!full && date.Month!=month.Month)
                {
                    grid.Children.Add(new Border());
                    continue;
                }
                var day=data.Day(date);
                var items=data.On(date);
                bool current=date==today,active=date==selected,spill=date.Month!=month.Month;
                var cell=new Grid { Width=narrow ? 26 : desktop ? 54 : 48,Height=height,VerticalAlignment=VerticalAlignment.Center,UseLayoutRounding=false };
                var fill=DateFill.Resolve(data,date);
                bool lightToday=current && fill==null;
                bool rest=!day.IsWorkday;
                bool dim=spill && !current && !active && fill==null;
                string green=lightToday ? "#075437" : ink.Rest;
                string todayFill=rest ? "#D9F9E8" : ink.Today;
                string todayText=rest ? green : ink.TodayText;
                int frameWidth=narrow ? 24 : compact ? 52 : desktop ? 48 : 45;
                if(fill!=null || current || active || ink.Mono)
                {
                    int radius=ink.Mono ? 1 : ink.Song ? (full ? 14 : 6) : (full ? 2 : 3);
                    var ring=Box(null,lightToday ? todayFill : active ? "#2498CFEA" : "#0E8194A6",
                        radius);
                    ring.Width=frameWidth;
                    ring.Height=height-(compact ? 1 : 2);
                    ring.SnapsToDevicePixels=true;
                    if(fill!=null)
                    {
                        ring.Background=fill;
                        if(spill && !current && !active) ring.Opacity=.80;
                    }
                    if(!lightToday && (current || active))
                    {
                        ring.BorderThickness=new Thickness(current ? 1.5 : 1);
                        ring.BorderBrush=Paint(current ? ink.Today : ink.Main);
                    }
                    cell.Children.Add(ring);
                }

                var work=lightToday && !ink.Dark && !ink.Song ? "#AA571B" : ink.Work;
                var bar=Bar(rest ? green : work,compact ? 8 : narrow ? 12 : ink.Mono ? 34 : ink.Song ? 15 : 16,
                    compact ? 1.2 : ink.Clear ? 1.7 : 2);
                if(dim) bar.Opacity=.75;
                var normal=dim ? ink.Spill : ink.Main;
                double size=compact ? (weeks<6 ? 13 : 12) : desktop ? 15.5 : 15;
                var digits=ink.Type(date.Day.ToString(ink.Mono ? "00" : "0"),size,
                    rest ? green : lightToday ? todayText : normal,current || active || ink.Mono);
                string festival=FestivalCalendar.Name(date);
                TextBlock lunar=null;
                if(layout!=Layout.Mini)
                {
                    string sub=festival.Length>0 ? festival : LunarCalendar.Short(date);
                    if(rest && day.IsOverride && day.Name.Length>0 && day.Name.Length<=3 && festival=="")
                        sub=day.Name;
                    string color=rest ? green : festival!="" ? (lightToday ? ink.TodayFestival : ink.Festival) :
                        lightToday ? todayText : dim ? ink.Spill : desktop ? ink.Quiet : Muted;
                    lunar=ink.Type(sub,!full ? 10.5 : sub.Length>3 ? 10 : desktop ? 11.5 : 10.5,color,festival!="");
                    if(rest && dim) digits.Opacity=lunar.Opacity=bar.Opacity;
                }
                StackPanel marks=null;
                if(items.Count>0)
                {
                    marks=Row();
                    marks.HorizontalAlignment=HorizontalAlignment.Center;
                    double gap=narrow && items.Count>3 ? .5 : 1;
                    foreach(var item in items.Take(3))
                        marks.Children.Add(Dot(lightToday ? todayText : ink.DotColor(item.Kind),compact ? 3 : 4).Space(gap,0,gap));
                    if(items.Count>3) marks.Children.Add(MoreMark(lightToday ? todayText : ink.Main,compact ? 3 : 5));
                }
                if(compact) CompactFace(cell,bar,digits,lunar,!narrow,marks);
                else
                {
                    var rows=new Grid { Width=frameWidth-(narrow ? 2 : 6),Margin=new Thickness(0,5,0,5) };
                    Band(rows,bar,desktop ? 3 : 2);
                    Band(rows,digits,desktop ? 17 : 16);
                    FrameworkElement subtitle=lunar;
                    if(narrow) subtitle=new Viewbox { Width=rows.Width,Height=14,StretchDirection=StretchDirection.DownOnly,Child=lunar };
                    Band(rows,subtitle,desktop ? 14 : 13);
                    if(marks!=null) Band(rows,marks,5);
                    cell.Children.Add(rows);
                }
                string caption=date.ToString("yyyy年M月d日 ")+Week(date)+"  "+LunarCalendar.Full(date)+"  "+
                    festival+"  "+day.Name+(day.IsWorkday ? "  工作日" : "  休息日");
                if(data.Background(date)!="") caption+="  "+data.Background(date);
                if(items.Count>0) caption+="\n"+string.Join("\n",items.Take(10).Select(x=>
                    string.Join("  ",new[]{SourceLabel(x),x.VersionName,StageName(x)}.Where(t=>!string.IsNullOrWhiteSpace(t)))));
                var btn=ActionButton(cell,(desktop ? "选择" : "")+caption.Trim(),()=>select(date),height);
                if(desktop)
                {
                    btn.Width=cell.Width;
                    // The template applies system button padding inside the fixed hit target.
                    // In a half-width month this used to clip the right edge of the date.
                    if(!full)
                    {
                        btn.Padding=new Thickness(0);
                        btn.UseLayoutRounding=false;
                    }
                    btn.Focusable=false;
                    btn.ToolTip=caption.Trim();
                }
                ToolTipService.SetInitialShowDelay(btn,520);
                grid.Children.Add(btn);
            }
            return Column(names,ink.Clear && full ? RuledMonth(grid,ink) : grid);
        }
    }
}
