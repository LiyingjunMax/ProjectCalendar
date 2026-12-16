using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ProjectCalendar.Core;
using ProjectCalendar.UI;

namespace ProjectCalendar.Tests
{
    internal static partial class DesktopTests
    {
        private static Border MonthArea(Border panel) =>
            Find<Border>(panel).Single(b=>AutomationProperties.GetName(b)=="桌面月历");

        private static void WaitForPlainWheel()
        {
            // Synthetic WPF wheel events still read the user's current buttons and modifiers.
            bool Neutral() => Keyboard.Modifiers==ModifierKeys.None && Mouse.LeftButton==MouseButtonState.Released;
            if(!Neutral()) Runner.Wait(Neutral);
        }

        private static void RaiseWheel(Border panel,int delta,int timestamp,UIElement source=null)
        {
            var args=new MouseWheelEventArgs(Mouse.PrimaryDevice,timestamp,delta) {
                RoutedEvent=Mouse.PreviewMouseWheelEvent
            };
            (source??MonthArea(panel)).RaiseEvent(args);
            if(source==null) Expect(args.Handled,"unhandled wheel at "+timestamp+
                ", modifiers "+Keyboard.Modifiers+", left button "+args.LeftButton);
        }

        // Pump the dispatcher past the pending commit even when no zoom is expected.
        private static void SettleWheel(Border panel)
        {
            var watch=Stopwatch.StartNew();
            Runner.Wait(()=>watch.ElapsedMilliseconds>=65);
            panel.Dispatcher.Invoke(new Action(()=>{}),DispatcherPriority.ContextIdle);
            Runner.Arrange(panel);
        }

        private static void CheckDateFrames(Schedule model,int count,double scale)
        {
            var panel=Widget.Build(model,Today,new Preferences { DesktopMonths=count, Scale=scale });
            panel.Width=Math.Round(panel.Width*scale);
            panel.Height=Math.Round(panel.Height*scale);
            panel.UseLayoutRounding=true;
            Runner.Arrange(panel);

            void Frame(string date,bool selected)
            {
                var button=ButtonFor(panel,"选择"+date);
                var ring=DateRing(panel,date);
                Rect Bounds(FrameworkElement element) =>
                    element.TransformToAncestor(button).TransformBounds(new Rect(element.RenderSize));
                var box=Bounds(ring);
                var center=new Point(button.ActualWidth/2,button.ActualHeight/2);
                Expect(box.Left>=.4 && box.Right<=button.ActualWidth-.4 &&
                    box.Top>=.4 && box.Bottom<=button.ActualHeight-.4 &&
                    Math.Abs(box.Left+box.Width/2-center.X)<.1 &&
                    Math.Abs(box.Top+box.Height/2-center.Y)<.1,
                    "inset centered fill at "+date+" in "+count+" months at "+scale+" frame "+box);
                if(selected) Expect(ring.BorderThickness.Right>0,"visible selection at "+date);
                var marks=Find<System.Windows.Shapes.Ellipse>(button).ToArray();
                foreach(var mark in marks)
                    Expect(Bounds(mark).Bottom<=box.Bottom-1,"node dot inside the frame at "+date);
                if(date=="2027年1月8日") Expect(marks.Length>0,"milestone dot retained");
            }

            Click(panel,"选择2026年12月14日");
            Frame("2026年12月14日",true);
            Frame("2026年12月15日",false);
            Frame("2027年1月8日",false);
            if(scale==1.5) Runner.Render(panel,"frames-"+count);
            Click(panel,"选择2027年1月8日");
            Frame("2027年1月8日",true);
            if(scale==1.5) Runner.Render(panel,"marked-"+count);
            if(scale==1.5 && count==4)
            {
                // Render the public example on a wallpaper so labels stay readable on GitHub.
                var scene=new Grid { Width=panel.Width+32, Height=panel.Height+32,
                    Background=new System.Windows.Media.LinearGradientBrush(
                        Design.Paint("#152F3D").Color,Design.Paint("#576261").Color,45) };
                scene.Children.Add(panel);
                Runner.Render(scene,"overview-150");
            }
        }

        private static void CheckMonthPair(Schedule model,double scale,bool stacked)
        {
            var panel=Widget.Build(model,Today,new Preferences { DesktopMonths=2, Scale=scale });
            panel.Width=Math.Round(panel.Width*scale);
            panel.Height=Math.Round(panel.Height*scale);
            Runner.Arrange(panel);
            var area=MonthArea(panel);
            Rect Bounds(FrameworkElement view) =>
                view.TransformToAncestor(panel).TransformBounds(new Rect(view.RenderSize));
            var available=Bounds(area);
            available.Inflate(.5,.5);
            var december=Rect.Empty;
            var january=Rect.Empty;
            foreach(var button in Find<Button>(area))
            {
                var name=AutomationProperties.GetName(button);
                if(!name.StartsWith("选择",StringComparison.Ordinal)) continue;
                var cell=Bounds(button);
                Expect(cell.Width>0 && cell.Height>0 && available.Contains(cell),"visible date at "+scale+" "+name);
                if(name.StartsWith("选择2026年12月",StringComparison.Ordinal)) december.Union(cell);
                if(name.StartsWith("选择2027年1月",StringComparison.Ordinal)) january.Union(cell);
            }
            Expect(!december.IsEmpty && !january.IsEmpty &&
                (stacked ? december.Bottom<=january.Top+.5 : december.Right<=january.Left+.5),
                "two months fit without overlap at "+scale);
        }

        private static void CheckMultiMonth(Schedule model)
        {
            var prefs=new Preferences { Glass=.25, Scale=.9 };
            var page=new DesktopPage();
            var panel=page.Build(model,Today,prefs,"",null);
            var december=new DateTime(2026,12,1);
            const string last="选择2027年3月31日";

            void Check(int count,DateTime? firstMonth=null)
            {
                Runner.Arrange(panel);
                Expect(prefs.DesktopMonths==count,"expected "+count+" desktop months, got "+prefs.DesktopMonths);
                Expect(panel.Width==Widget.BaseWidth && panel.Height==Widget.BaseHeight && prefs.Scale==.9,
                    "changing the month count must preserve desktop size and zoom");
                if(!firstMonth.HasValue) return;
                var start=firstMonth.Value;
                int days=(start.AddMonths(count)-start).Days;
                if(count==1)
                {
                    string format=prefs.Style==CalendarStyle.Mono ? "yyyy / MM" : "yyyy年M月";
                    Expect(Has(panel,start.ToString(format)),"single month heading");
                    start=start.AddDays(-((int)start.DayOfWeek+6)%7);
                    days=42;
                }
                var buttons=Find<Button>(MonthArea(panel)).Select(AutomationProperties.GetName).ToArray();
                var dates=buttons.Where(s=>s.StartsWith("选择",StringComparison.Ordinal))
                    .Select(s=>s.Substring(0,s.IndexOf('日')+1)).ToArray();
                Expect(buttons.Length==dates.Length+2 && buttons.Contains("上个月") && buttons.Contains("下个月"),
                    "month header has only navigation arrows, no numeric zoom buttons");
                var expected=Enumerable.Range(0,days).Select(i=>"选择"+start.AddDays(i).ToString("yyyy年M月d日"));
                Expect(dates.Length==days && !expected.Except(dates).Any(),
                    "calendar dates must appear exactly once from "+start.ToShortDateString());
            }

            int timestamp=0, changes=0;
            page.MonthCountChanged+=()=>changes++;
            void Gesture(int count,Action send,DateTime? firstMonth=null)
            {
                var area=MonthArea(panel);
                var content=area.Child;
                bool same=count==prefs.DesktopMonths;
                int expected=changes+(same ? 0 : 1);
                WaitForPlainWheel();
                send();
                SettleWheel(panel);
                Check(count,firstMonth);
                Expect(changes==expected,"at most one month change per gesture at "+timestamp);
                Expect(ReferenceEquals(area,MonthArea(panel)),"zoom replaced the calendar's hover area");
                Expect(!same || ReferenceEquals(content,area.Child),"ignored gesture rebuilt the calendar at "+timestamp);
            }
            void Send(int delta,int gap=200,UIElement source=null) => RaiseWheel(panel,delta,timestamp+=gap,source);
            void Wheel(int delta,int count,UIElement source=null) => Gesture(count,()=>Send(delta,200,source));
            void CheckRecoil(int count,int outward)
            {
                // Each report arrives after the previous dispatcher queue drained.
                // Check for *any* transient redraw, even if the final count is unchanged.
                Wheel(outward,count);
                Gesture(count,()=>Send(-outward,30));
                Gesture(count,()=>Send(outward,30));
                // A reversed first pulse can also be followed by the real direction.
                Gesture(count,()=>{
                    Send(-outward);
                    panel.Dispatcher.Invoke(new Action(()=>{}),DispatcherPriority.ContextIdle);
                    Send(outward,12);
                });
            }

            Check(1,december);
            Wheel(-120,1,Find<TextBlock>(panel).Single(t=>t.Text=="2026年12月15日"));
            CheckRecoil(1,120);
            // A single non-zero delta only supplies direction, even below one detent.
            Wheel(0,1);
            Wheel(-1,2,ButtonFor(panel,"选择2026年12月15日"));
            Wheel(60,1);
            Wheel(-720,2);
            Wheel(1,1);
            // Even after the first step has painted, the rest of a long spin
            // must not advance again. Each gap is measured from the last report.
            Wheel(-120,2);
            for(int i=0;i<8;i++) Gesture(2,()=>Send(-120,80));
            Gesture(2,()=>Send(-720,119));
            Check(2,december);
            Runner.Render(panel,"multi-2");
            Gesture(4,()=>Send(-60,120));
            CheckRecoil(4,-120);
            Gesture(4,()=>{ Send(-120); Send(120,15); Send(-120,15); });
            Check(4,december);
            Runner.Render(panel,"multi-4");
            Gesture(2,()=>{ Send(720); Send(120,0); Send(120,0); });
            Gesture(2,()=>Send(120,80));
            Wheel(120,1);
            Gesture(2,()=>{ Send(-1); for(int i=0;i<9;i++) Send(-1,1); });
            Wheel(-120,4);

            Click(panel,"下个月");
            Check(4,december.AddMonths(1));
            Click(panel,"上个月");
            Check(4,december);

            Click(panel,last);
            Check(4,december);
            panel=page.Build(model,Today,prefs,"",null);
            Check(4,december);
            var target=new DateTime(2027,3,31);
            var line="距离目标日有"+(target-Today).Days+"天("+model.Workdays(Today,target)+"个工作日)";
            CheckTargetLine(panel,line);
            foreach(int count in new[]{2,1})
            {
                Wheel(120,count,ButtonFor(panel,last));
                Expect(ButtonFor(panel,last).IsEnabled,"zoom keeps the selected date visible");
                CheckTargetLine(panel,line);
            }
            Click(panel,"回到今天");
            Check(1,december);
            CheckTargetLine(panel);

            prefs.DesktopMonths=3;
            panel=page.Build(model,Today,prefs,"",null);
            Check(3,december);
            Runner.Render(panel,"multi-3");
            Wheel(120,2);
            prefs.DesktopMonths=3;
            panel=page.Build(model,Today,prefs,"",null);
            Check(3,december);
            Wheel(-120,4);
            Wheel(120,2);
            Check(2,december);
            Click(panel,"选择2027年1月8日");
            CheckTargetLine(panel,ArtTarget);
            Click(panel,"回到今天");
            Check(2,december);
            CheckTargetLine(panel);
            Wheel(120,1);
            Check(1,december);

            // Ctrl+wheel steps through all four counts, including three months.
            foreach(int count in new[]{2,3,4,4})
                Gesture(count,()=>{ page.ZoomByWheel(-720,true,timestamp+=200); page.ZoomByWheel(-120,true,timestamp+=30); },december);
            foreach(int count in new[]{3,2,1,1})
                Gesture(count,()=>page.ZoomByWheel(1,true,timestamp+=200),december);
            foreach(int count in new[]{2,4})
                foreach(double scale in new[]{.7,.9,1.0,1.5}) CheckDateFrames(model,count,scale);
            CheckMonthPair(model,.7,true);
            CheckMonthPair(model,.9,false);
            // August 2026 starts on Saturday and requires a sixth week.
            var august=new DateTime(2026,8,1);
            foreach(CalendarStyle style in Enum.GetValues(typeof(CalendarStyle)))
            {
                prefs.Style=style;
                panel=page.Build(model,august,prefs,"",null);
                Check(1,august);
                Wheel(-240,2);
                Wheel(-240,4);
                Check(4,august);
                Click(panel,"选择2026年8月31日");
                Check(4,august);
                Expect(DateRing(panel,"2026年8月31日").BorderThickness.Top>0,"sixth week can be selected");
                if(style==CalendarStyle.Clear) Runner.Render(panel,"six-week-frame");
                Click(panel,"回到今天");
                Wheel(240,2);
                Wheel(240,1);
            }
            panel=page.Build(model,new DateTime(2100,12,20),prefs,"",null);
            Check(1,new DateTime(2100,12,1));
            Wheel(-240,2);
            Wheel(-240,4);
            Click(panel,"下个月");
            Check(4,new DateTime(2100,9,1));
            Click(panel,"选择2100年12月31日");
            Wheel(240,2);
            Wheel(240,1);
            Check(1,new DateTime(2100,12,1));
            Console.WriteLine("OK  Desktop month counts, wheel limits, cross-year selection and fixed panel size");
        }
    }
}
