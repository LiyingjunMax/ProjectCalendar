using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ProjectCalendar.Native;
using static ProjectCalendar.UI.Design;

namespace ProjectCalendar.UI
{
    internal sealed partial class DesktopPage
    {
        private Preferences preferences;
        private Border calendarArea;
        // WM_MOUSEWHEEL has no gesture-end event. A gap between adjacent reports
        // separates rolls, even when one spin spans many dispatcher passes.
        private const int WheelQuietMs=120;
        private int? lastWheelReport;
        private int edgeMonthCount;
        private readonly DispatcherTimer edgeConfirmation=new DispatcherTimer(DispatcherPriority.Background)
            { Interval=TimeSpan.FromMilliseconds(32) };

        internal DesktopPage()
        {
            edgeConfirmation.Tick+=(s,e)=>CommitEdgeStep();
        }

        private int MonthCount => preferences.DesktopMonths;
        internal event Action MonthCountChanged;

        private DateTime ClampMonth(DateTime first)
        {
            var lastStart=new DateTime(2100,13-MonthCount,1);
            if(first.Year<1901) return new DateTime(1901,1,1);
            return first>lastStart ? lastStart : first;
        }

        private DateTime MonthForTarget(DateTime date)
        {
            if(MonthCount==1) return MonthView.MonthForSelection(month,date);
            if(date>=month && date<month.AddMonths(MonthCount)) return month;
            return ClampMonth(MonthView.MonthOf(date));
        }

        private void ShowMonths(int count)
        {
            if(count==MonthCount) return;
            preferences.DesktopMonths=count;
            month=ClampMonth(month);
            if(target.HasValue) month=MonthForTarget(target.Value);
            calendarArea.Child=CalendarContent();
            MonthCountChanged?.Invoke();
        }

        private void ZoomCalendar(object sender,MouseWheelEventArgs e)
        {
            if((Keyboard.Modifiers & ~ModifierKeys.Control)!=0 || e.LeftButton==MouseButtonState.Pressed) return;
            e.Handled=true;
            ZoomByWheel(e.Delta,Keyboard.Modifiers==ModifierKeys.Control,e.Timestamp);
        }

        internal void ZoomByWheel(int delta,bool fine,int timestamp)
        {
            if(delta==0) return;
            int gap=lastWheelReport.HasValue ? unchecked(timestamp-lastWheelReport.Value) : WheelQuietMs;
            if(gap<0) return; // delayed native callback
            lastWheelReport=timestamp;
            if(gap<WheelQuietMs)
            {
                // A reversed first pulse at an endpoint can precede the real motion.
                // Discard the candidate before it reaches the screen or settings.
                if(edgeConfirmation.IsEnabled && AtWheelLimit(delta)) edgeConfirmation.Stop();
                return;
            }

            // The input queue can advance to a new roll before WPF runs the timer.
            if(edgeConfirmation.IsEnabled) CommitEdgeStep();
            if(AtWheelLimit(delta)) return;

            int next;
            if(fine) next=MonthCount-Math.Sign(delta);
            else if(delta<0) next=MonthCount==1 ? 2 : 4;
            else next=MonthCount<=2 ? 1 : 2;

            if(MonthCount==1 || MonthCount==4)
            {
                edgeMonthCount=next;
                edgeConfirmation.Start();
            }
            else ShowMonths(next);
        }

        private bool AtWheelLimit(int delta) => (MonthCount==1 && delta>0) || (MonthCount==4 && delta<0);

        private void CommitEdgeStep()
        {
            edgeConfirmation.Stop();
            ShowMonths(edgeMonthCount);
        }

        private Border CalendarArea()
        {
            calendarArea=new Border { Background=Brushes.Transparent,Child=CalendarContent() };
            AutomationProperties.SetName(calendarArea,"桌面月历");
            DesktopHost.SetWheelAction(calendarArea,ZoomByWheel);
            calendarArea.PreviewMouseWheel+=ZoomCalendar;
            return calendarArea;
        }

        private FrameworkElement CalendarContent()
        {
            var navigation=MonthHeader();
            if(ShowTarget) navigation.Height=32;
            var calendar=MonthCount==1
                ? MonthView.Build(data,month,today,target??today,SelectDate,ink)
                : MonthView.Overview(data,month,MonthCount,today,target??today,SelectDate,ink,preferences.Scale);
            return Column(navigation.Space(4,ShowTarget ? 0 : 13),calendar);
        }

        private FrameworkElement MonthHeader()
        {
            var last=month.AddMonths(MonthCount-1);
            var stamp=MonthCount==1 ? month.ToString(ink.Mono ? "yyyy / MM" : "yyyy年M月")
                : month.Year==last.Year ? month.ToString("yyyy年") : month.Year+" – "+last.Year;
            var title=ink.Type(stamp,16,ink.Main,!ink.Clear);
            var legend=Row(MonthView.Bar(ink.Work,10,2),ink.Type("工作",11,ink.Sub).Space(4,0,8),
                MonthView.Bar(ink.Rest,10,2),ink.Type("休息",11,ink.Sub).Space(4));
            var nav=NavigationPair(Arrow(-1,"上个月",()=>ShiftMonth(-1)),Arrow(1,"下个月",()=>ShiftMonth(1)));
            return Pair(Row(title,legend.Space(18,1)),nav,39);
        }
    }
}
