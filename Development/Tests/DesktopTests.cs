using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DocumentFormat.OpenXml.Packaging;
using Sheet=DocumentFormat.OpenXml.Spreadsheet;
using ProjectCalendar.Core;
using ProjectCalendar.UI;
using static ProjectCalendar.UI.Design;

namespace ProjectCalendar.Tests
{
    internal static partial class DesktopTests
    {
        private static readonly DateTime Today=new DateTime(2026,12,15);
        private const string HolidayText="下个假期还有17天(13个工作日)，3天假期！";
        private const string FridayTarget="距离目标日有3天(3个工作日)";
        private const string ArtTarget="距离目标日有24天(17个工作日)";

        private static IEnumerable<T> Find<T>(DependencyObject parent) where T : DependencyObject
        {
            if(parent is T item) yield return item;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
                foreach(var child in Find<T>(VisualTreeHelper.GetChild(parent,i))) yield return child;
        }
        private static void Expect(bool ok,string message)
        {
            if(!ok) throw new Exception("Desktop: "+message);
        }
        internal static Button ButtonFor(FrameworkElement root,string label)
        {
            var target=Find<Button>(root).FirstOrDefault(b=>AutomationProperties.GetName(b).StartsWith(label,StringComparison.Ordinal));
            Expect(target!=null,"Missing "+label);
            return target;
        }
        internal static void Click(FrameworkElement root,string label)
        {
            var target=ButtonFor(root,label);
            Expect(target.IsEnabled,"Disabled "+label);
            target.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            root.UpdateLayout();
        }
        private static bool Has(Border root,string label) => Find<TextBlock>(root).Any(t=>PlainText(t)==label);
        // Two different months can contribute a cell with the same day number.
        private static Border DateRing(FrameworkElement root,string date) =>
            ((Grid)ButtonFor(root,"选择"+date).Content).Children.OfType<Border>().Single();

        internal static void Run(Schedule model)
        {
            var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".xml");
            var other=new ProjectVersion("示例 1.1",new DateTime(2027,1,22),new DateTime(2027,3,11),
                new[]{new Milestone(new DateTime(2027,2,26),"美术",MilestoneKind.Art,"示例 1.1"),
                    new Milestone(new DateTime(2027,3,11),"正式",MilestoneKind.Release,"示例 1.1")});
            var versions=model.Versions.Concat(new[]{other}).ToList();
            var events=model.Milestones.Concat(other.Milestones).ToList();
            var rules=new Dictionary<DateTime,DayInfo>();
            var prefs=new Preferences { Glass=.25 };
            var todos=new WeeklyTodos(path);
            var original=new Schedule(versions,events,rules);
            CheckMultiMonth(original);
            var page=new DesktopPage();
            var clean=page.Build(original,Today,prefs,"",todos);
            Runner.Render(clean,"current");
            Expect(clean.Height==Widget.BaseHeight && !Has(clean,"本周工作节点"),"no empty list");
            Expect(Has(clean,"剩余17个工作日") && Has(clean,HolidayText) && Has(clean,"冬至"),"two working-day counts and festival");
            CheckHolidayLine(clean);
            CheckFestivalColors(clean);
            Expect(!Has(clean,"当前") && !Has(clean,"12/11  –  01/22"),"hide redundant period");
            Expect(!ButtonFor(clean,"上个版本").IsEnabled,"first version has no predecessor");
            var amount=Find<TextBlock>(clean).Single(x=>PlainText(x)=="剩余17个工作日");
            var parts=amount.Inlines.OfType<System.Windows.Documents.Run>().ToArray();
            Expect(parts.Length==3 && parts[1].Text=="17" && parts[1].Foreground==Paint(Amber)
                && parts[0].Foreground==amount.Foreground && parts[2].Foreground==amount.Foreground,"only number accented");
            Expect(Find<TextBlock>(ButtonFor(clean,"下个节点")).Any(x=>x.Text=="美术截止" && x.Foreground==Paint(Amber)),"next title tinted");
            foreach(var title in new[]{"美术截止","切分支","开灰度","正式上线"})
            {
                var stage=ButtonFor(clean,"跳转到"+title);
                var dot=Find<System.Windows.Shapes.Ellipse>(stage).Single();
                var texts=Find<TextBlock>(stage).ToArray();
                Expect(texts.Single(t=>t.Text==title).Foreground==dot.Fill,"stage title matches marker "+title);
                Expect(texts.Where(t=>t.Text!=title).All(t=>t.Foreground!=dot.Fill),"neutral date and weekday "+title);
            }
            Click(clean,"下个版本");
            Expect(Has(clean,"示例 1.1") && Has(clean,"2027年2月"),"version navigation");
            Expect(!ButtonFor(clean,"下个版本").IsEnabled,"last version has no successor");
            Click(clean,"回到今天");
            Expect(Has(clean,"示例 1.1") && Has(clean,"2026年12月"),"today independent of version");
            Click(clean,"跳转到正式上线");
            Expect(Has(clean,"2027年3月"),"jump to release");
            var updated=page.Build(original,Today,prefs,"",todos);
            Runner.Render(updated,"version-jump");
            Expect(Has(updated,"2027年3月") && Has(updated,"示例 1.1"),"selection survives refresh");
            Click(updated,"返回当前版本");
            Expect(Has(updated,"示例 1.0") && Has(updated,"2026年12月"),"return to current");
            Click(updated,"上个月");
            Expect(Has(updated,"2026年11月"),"previous month");
            Click(updated,"下个月");
            Click(updated,"跳转到美术截止");
            Expect(Has(updated,"2026年12月") && Has(updated,"2026年12月15日"),"visible stage keeps month and today");
            updated=page.Build(original,Today,prefs,"",todos);
            Runner.Arrange(updated);
            Expect(Has(updated,"2026年12月") && DateRing(updated,"2027年1月8日").BorderThickness.Top>0,
                "refresh keeps the visible stage selected on its original page");
            CheckTargetLine(updated,ArtTarget);
            Click(updated,"跳转到切分支");
            Expect(Has(updated,"2027年1月") && DateRing(updated,"2027年1月13日").BorderThickness.Top>0,
                "stage beyond the last row opens its month");
            Click(updated,"回到今天");
            CheckTargetLine(updated);
            Click(updated,HolidayText);
            Expect(Has(updated,"2026年12月"),"visible holiday keeps month");
            CheckTargetLine(updated,"距离目标日有17天(13个工作日)");
            Runner.Render(updated,"holiday-jump");
            CheckCalendarGrid(updated,true);
            Click(updated,"回到今天");
            Expect(!Has(updated,"回到今天") && Has(updated,"2026年12月"),"clear holiday selection");
            CheckTargetDay(updated);
            CheckHolidayAtScale(original);
            var adjacent=page.Build(original,new DateTime(2026,12,30),prefs,"",todos);
            Runner.Arrange(adjacent);
            Click(adjacent,"下个月");
            Click(adjacent,"选择2026年12月30日");
            Expect(Has(adjacent,"2027年1月") && Has(adjacent,"回到今天"),"today in a leading cell stays on January");
            Click(adjacent,"回到今天");
            Expect(Has(adjacent,"2026年12月") && !Has(adjacent,"回到今天"),"today button restores December");
            try
            {
                events.Add(new Milestone(Today.AddDays(1),"确认设计素材清单",MilestoneKind.Custom,"","美术"));
                events.Add(new Milestone(Today.AddDays(3),"整理本周测试反馈",MilestoneKind.Custom,""));
                var schedule=new Schedule(versions,events,rules);
                todos.Sync("preview.xlsx",schedule,Today);
                var sheet=page.Build(schedule,Today,prefs,"",todos);
                Runner.Render(sheet,"todo");
                var tasksTop=ButtonFor(sheet,"标记完成 确认设计素材清单").TranslatePoint(new Point(),sheet);
                int wheelTime=0;
                void Step(int delta,int count)
                {
                    WaitForPlainWheel();
                    RaiseWheel(sheet,delta,wheelTime+=200);
                    SettleWheel(sheet);
                    Expect(prefs.DesktopMonths==count,"single zoom step with weekly tasks");
                }
                Step(-240,2);
                Step(-240,4);
                var expandedTop=ButtonFor(sheet,"标记完成 确认设计素材清单").TranslatePoint(new Point(),sheet);
                Expect((expandedTop-tasksTop).Length<.5,"calendar zoom leaves the weekly tasks in place");
                Step(240,2);
                Step(240,1);
                Click(sheet,"标记完成 确认设计素材清单");
                Expect(Has(sheet,"1 / 2 已完成"),"done count");
                Expect(todos.Next(schedule,Today).Title=="整理本周测试反馈","next skips completed tasks");
                Expect(Find<TextBlock>(sheet).Any(t=>t.Text=="确认设计素材清单" && t.TextDecorations.Count>0),"strike");
                Compare(schedule,todos);
                Click(sheet,"取消完成 确认设计素材清单");
                Expect(Has(sheet,"0 / 2 已完成"),"uncheck");
                Click(sheet,"跳转到 整理本周测试反馈");
                Expect(Has(sheet,"回到今天"),"jump from task in same month");
                CheckTargetLine(sheet,FridayTarget);
                Click(sheet,"回到今天");
                Expect(!Has(sheet,"回到今天"),"clear same-month jump");
                CheckTargetLine(sheet);
                for(int i=0;i<3;i++) events.Add(new Milestone(Today.AddDays(5),"检查清单第"+(i+1)+"项",MilestoneKind.Custom,""));
                schedule=new Schedule(versions,events,rules);
                todos.Sync("preview.xlsx",schedule,Today);
                sheet=page.Build(schedule,Today,prefs,"",todos);
                Runner.Render(sheet,"todo-three");
                Click(sheet,"下一页待办");
                Expect(Has(sheet,"检查清单第3项"),"paged todos");
                Click(sheet,"标记完成 检查清单第3项");
                Click(sheet,"上一页待办");
                Expect(Has(sheet,"1 / 5 已完成"),"page count");
                todos.Sync("preview.xlsx",schedule,Today.AddDays(7));
                sheet=page.Build(schedule,Today.AddDays(7),prefs,"",todos);
                Runner.Arrange(sheet);
                Expect(Has(sheet,"0 / 4 已完成") && Has(sheet,"1/2"),"only unfinished tasks roll into next week");
                Click(sheet,"下一页待办");
                Expect(Has(sheet,"检查清单第2项") && !Has(sheet,"检查清单第3项"),"last page skips previous completion");
                Click(sheet,"标记完成 检查清单第2项");
                Expect(Has(sheet,"0 / 3 已完成") && Has(sheet,"确认设计素材清单") && !Has(sheet,"检查清单第2项"),
                    "removing the last carryover on a page clamps pagination");
                CheckCarryover(original,todos);
                CheckRemainingTasks(original,todos);
            }
            finally { System.IO.File.Delete(path); }
            Console.WriteLine("OK  Desktop navigation, holiday, WPF todo actions, three styles");
        }

        private static void CheckCarryover(Schedule original,WeeklyTodos todos)
        {
            var prior=new Milestone(Today.AddDays(-2),"上周复盘",MilestoneKind.Custom,"示例 1.0");
            var current=new Milestone(Today,"本周评审",MilestoneKind.Custom,"");
            var future=new Milestone(Today.AddDays(6),"下周周会",MilestoneKind.Custom,"");
            var schedule=new Schedule(original.Versions.ToList(),
                original.Milestones.Concat(new[]{current,future,prior}).ToList(),new Dictionary<DateTime,DayInfo>());
            todos.Sync("carryover.xlsx",schedule,Today);
            foreach(bool dark in new[]{false,true})
            {
                var panel=Widget.Build(schedule,Today,new Preferences { DarkText=dark },"",todos);
                if(dark) Runner.Arrange(panel);
                else Runner.Render(panel,"todo-overdue");
                var first=ButtonFor(panel,"跳转到 上周复盘");
                var second=ButtonFor(panel,"跳转到 本周评审");
                var date=Find<TextBlock>(first).Single(t=>t.Text.StartsWith("12/13",StringComparison.Ordinal));
                var color=((SolidColorBrush)date.Foreground).Color;
                Expect(first.TranslatePoint(new Point(),panel).Y<second.TranslatePoint(new Point(),panel).Y &&
                    color.R>color.G+80 && color.R>color.B+80 && AutomationProperties.GetName(first).Contains("已逾期"),
                    "overdue item is first with a red date for either wallpaper");
                Expect(!AutomationProperties.GetName(second).Contains("已逾期"),"today is not overdue");
                if(!dark) continue;
                Click(panel,"标记完成 本周评审");
                Click(panel,"标记完成 上周复盘");
                Expect(Has(panel,"1 / 1 已完成") && Has(panel,"本周评审") && !Has(panel,"上周复盘"),
                    "only prior completion is removed");
                Click(panel,"剩余工作节点");
                Expect(Has(panel,"下周周会") && !Has(panel,"撤销"),"no cross-tab undo");
                Click(panel,"标记完成 下周周会");
                Click(panel,"本周工作节点");
                Click(panel,"撤销完成 上周复盘");
                Expect(Has(panel,"上周复盘") && Has(panel,"1 / 2 已完成"),"undo restores the carried item");
                Click(panel,"剩余工作节点");
                Click(panel,"撤销完成 下周周会");
                Expect(Has(panel,"下周周会"),"independent future undo");
            }
        }

        private static void CheckRemainingTasks(Schedule original,WeeklyTodos todos)
        {
            var tasks=new[] {
                new Milestone(Today.AddDays(30),"下月复盘",MilestoneKind.Custom,""),
                new Milestone(Today.AddDays(7),"提交评审",MilestoneKind.Custom,"",note:"带上测试报告"),
                new Milestone(Today.AddDays(6),"周一例会",MilestoneKind.Custom,"示例 1.0"),
                new Milestone(Today.AddDays(8),"检查清单",MilestoneKind.Custom," ",note:"  ")
            };
            var schedule=new Schedule(original.Versions.ToList(),original.Milestones.Concat(tasks).ToList(),
                new Dictionary<DateTime,DayInfo>());
            todos.Sync("future.xlsx",schedule,Today);
            var panel=Widget.Build(schedule,Today,new Preferences(),"",todos);
            Runner.Render(panel,"todo-remaining");
            Expect(Has(panel,"4 项未完成") && Has(panel,"1/2"),"open upcoming when this week is empty");
            var first=ButtonFor(panel,"跳转到 周一例会");
            var second=ButtonFor(panel,"跳转到 提交评审");
            var third=ButtonFor(panel,"跳转到 检查清单");
            double Top(Button button)=>button.TranslatePoint(new Point(),panel).Y;
            Expect(Top(first)<Top(second) && Top(second)<Top(third) && !Has(panel,"下月复盘"),
                "first page shows the earliest three tasks in order");
            var details=Find<Button>(panel).Select(b=>AutomationProperties.GetName(b))
                .Where(s=>s.StartsWith("查看节点详情 ",StringComparison.Ordinal)).ToArray();
            Expect(details.SequenceEqual(new[]{"查看节点详情 周一例会","查看节点详情 提交评审"}),
                "version or note alone enables details, whitespace does not");
            var noteOnly=DesktopPage.TaskTipContent(tasks[1]);
            noteOnly.Measure(new Size(noteOnly.Width,double.PositiveInfinity));
            noteOnly.Arrange(new Rect(noteOnly.DesiredSize));
            Expect(Has(noteOnly,"带上测试报告") && !Has(noteOnly,"所属版本"),"omit absent version from details");
            var versionOnly=DesktopPage.TaskTipContent(tasks[2]);
            versionOnly.Measure(new Size(versionOnly.Width,double.PositiveInfinity));
            versionOnly.Arrange(new Rect(versionOnly.DesiredSize));
            Expect(Has(versionOnly,"示例 1.0") && !Has(versionOnly,"备注"),"omit absent note from details");
            Click(panel,"下一页待办");
            Expect(Has(panel,"下月复盘") && Has(panel,"2/2"),"remaining page two");
            Click(panel,"标记完成 下月复盘");
            Expect(Has(panel,"3 项未完成") && Has(panel,"周一例会") && !Has(panel,"下月复盘"),
                "completion clamps the last page");
            Click(panel,"撤销完成 下月复盘");
            Expect(Has(panel,"4 项未完成"),"undo upcoming task");
            Click(panel,"下一页待办");
            Expect(Has(panel,"下月复盘"),"restored at original date");
            Click(panel,"本周工作节点");
            Expect(Has(panel,"本周暂无工作节点") && !Has(panel,"下月复盘"),"empty weekly tab");
            Click(panel,"剩余工作节点");
            Expect(Has(panel,"1/2") && Has(panel,"周一例会"),"return to first upcoming page");
        }

        private static void CheckTargetLine(Border panel,string expected=null)
        {
            var lines=Find<TextBlock>(panel).Where(t=>PlainText(t).StartsWith("距离目标日",StringComparison.Ordinal)).ToList();
            if(expected==null) Expect(lines.Count==0,"target countdown should be hidden");
            else Expect(lines.Count==1 && PlainText(lines[0])==expected && lines[0].TextWrapping==TextWrapping.NoWrap,
                "expected one target countdown label "+expected);
        }

        private static void CheckTargetDay(Border panel)
        {
            const string friday="选择2026年12月18日";
            CheckTargetLine(panel);
            var before=ButtonFor(panel,friday).TranslatePoint(new Point(),panel);
            Click(panel,friday);
            CheckTargetLine(panel,FridayTarget);
            var after=ButtonFor(panel,friday).TranslatePoint(new Point(),panel);
            Expect((after-before).Length<.5,"showing the target must not shift the calendar grid");
            Click(panel,friday);
            CheckTargetLine(panel);
            foreach(var label in new[]{"选择2026年12月15日","选择2026年12月14日","下个月"})
            {
                Click(panel,friday);
                CheckTargetLine(panel,FridayTarget);
                Click(panel,label);
                CheckTargetLine(panel);
            }
            Expect(Has(panel,"2027年1月"),"next month clears selected day");
            Click(panel,"选择2027年1月8日");
            CheckTargetLine(panel,ArtTarget);
            Click(panel,"上个月");
            Expect(Has(panel,"2026年12月"),"previous month clears selected day");
            CheckTargetLine(panel);
            // December 2026 spans Monday 11/30 through Sunday 1/10, inclusive.
            Click(panel,"选择2026年11月30日");
            Expect(Has(panel,"2026年12月") && DateRing(panel,"2026年11月30日").BorderThickness.Top>0,
                "first visible cell stays selected");
            CheckTargetLine(panel);
            Click(panel,"选择2026年11月30日");
            Expect(!Has(panel,"回到今天"),"second click clears a leading date");
            Click(panel,"选择2027年1月10日");
            Expect(Has(panel,"2026年12月") && DateRing(panel,"2027年1月10日").BorderThickness.Top>0,
                "last visible cell stays selected");
            Click(panel,"下个月");
            Expect(Has(panel,"2027年1月"),"next month follows the displayed page");
            CheckTargetLine(panel);
            Click(panel,"选择2026年12月31日");
            Click(panel,"上个月");
            Expect(Has(panel,"2026年12月"),"previous month follows the displayed page");
            Click(panel,"选择2027年1月4日");
            Expect(Has(panel,"2026年12月"),"selecting a trailing date keeps December");
            CheckTargetLine(panel,"距离目标日有20天(13个工作日)");
            Click(panel,"选择2027年1月8日");
            CheckTargetLine(panel,ArtTarget);
            Runner.Render(panel,"target-day");
            var back=ButtonFor(panel,"回到今天");
            var face=(Border)back.Content;
            Expect((face.Background as SolidColorBrush)?.Color==Colors.White &&
                back.TranslatePoint(new Point(),panel).Y<55,"white back-to-today button beside the date");
            Click(panel,"回到今天");
            Expect(Has(panel,"2026年12月"),"today restores current month");
            CheckTargetLine(panel);
        }

        internal static void CheckFestivalColors(FrameworkElement root)
        {
            var grid=Find<System.Windows.Controls.Primitives.UniformGrid>(root).Single(x=>x.Rows==6 && x.Columns==7);
            var labels=Find<TextBlock>(grid).ToList();
            foreach(string name in new[]{"大雪","冬至","平安夜","圣诞节","小寒"})
                Expect(labels.Single(t=>t.Text==name).Foreground==Paint(FestivalGold),"gold festival "+name);
            Expect(labels.Single(t=>t.Text=="元旦").Foreground==Paint(new DesktopInk(false).Rest),"rest day colour takes precedence");
            Expect(labels.All(t=>t.Foreground!=Paint(FestivalGold) || t.FontWeight==FontWeights.SemiBold),"ordinary days keep normal colours");
        }

        internal static void CheckCalendarGrid(FrameworkElement root,bool desktop)
        {
            var grid=Find<System.Windows.Controls.Primitives.UniformGrid>(root).Single(x=>x.Rows==6 && x.Columns==7);
            var labels=Find<TextBlock>(grid).ToList();
            Expect(labels.All(x=>x.Text!="休" && x.Text!="班"),"no duplicate day badges");
            var first=labels.Single(x=>x.Text=="元旦");
            var firstBands=(Grid)first.Parent;
            var green=Paint(new DesktopInk(false).Rest);
            Expect(Find<TextBlock>(firstBands).All(t=>t.Foreground==green),"holiday date and name are green");
            var cell=(Grid)firstBands.Parent;
            var ring=cell.Children.OfType<Border>().Single();
            var bar=firstBands.Children.OfType<Border>().Single();
            var barTop=bar.TranslatePoint(new Point(0,0),ring).Y;
            var textBottom=first.TranslatePoint(new Point(0,first.ActualHeight),ring).Y;
            Expect(barTop>=ring.BorderThickness.Top+1 && textBottom<=ring.ActualHeight-ring.BorderThickness.Bottom-2,
                "holiday label and stripe inside ring");
            var nextCell=(Grid)ButtonFor(root,(desktop ? "选择" : "")+"2027年1月8日").Content;
            // Measure in the grid's own coordinates without a round trip through the scaled window.
            var gap=nextCell.TransformToAncestor(grid).Transform(new Point(0,0)).Y
                -cell.TransformToAncestor(grid).Transform(new Point(0,cell.ActualHeight)).Y;
            Expect(gap>=(desktop ? 6 : 4),"weekly separation measured "+gap.ToString("R")+" DIPs");
        }

        private static Button CheckHolidayLine(FrameworkElement root)
        {
            var button=ButtonFor(root,HolidayText);
            var labels=Find<TextBlock>(button).ToArray();
            Expect(labels.Length==1 && PlainText(labels[0])==HolidayText,"holiday countdown is one complete label");
            var label=labels[0];
            var runs=label.Inlines.OfType<System.Windows.Documents.Run>().ToArray();
            Expect(label.TextWrapping==TextWrapping.NoWrap && runs.Length==label.Inlines.Count &&
                runs.All(r=>r.FontSize==label.FontSize && r.BaselineAlignment==BaselineAlignment.Baseline),
                "holiday countdown uses one font size and one baseline");
            var middle=label.TranslatePoint(new Point(0,label.ActualHeight/2),button).Y;
            Expect(Math.Abs(middle-button.ActualHeight/2)<=1,"holiday line vertically centered inside button");
            var accents=runs.Where(r=>r.Foreground!=label.Foreground).Select(r=>r.Text);
            Expect(accents.SequenceEqual(new[]{"17","13","3"}),"calendar, work and holiday day counts");
            Expect(button.ToolTip.ToString()=="元旦  2027年1月1日 至 1月3日","holiday name and inclusive dates");
            return button;
        }

        private static void CheckHolidayAtScale(Schedule schedule)
        {
            foreach(var scale in new[]{.7,.9,1.5})
            {
                var pane=Widget.Build(schedule,Today,new Preferences {Glass=.25});
                pane.Width=Math.Round(Widget.BaseWidth*scale);
                pane.Height=Math.Round(Widget.BaseHeight*scale);
                pane.UseLayoutRounding=true;
                var background=new Grid { Width=pane.Width+32,Height=pane.Height+32,
                    Background=new LinearGradientBrush(Paint("#152F3D").Color,Paint("#576261").Color,45) };
                background.Children.Add(pane);
                Runner.Render(background,"today-"+Math.Round(scale*100));
                CheckHolidayLine(pane);
                Click(pane,HolidayText);
                Runner.Render(background,"holiday-"+Math.Round(scale*100));
                CheckCalendarGrid(pane,true);
            }

            var prefs=new Preferences { Style=CalendarStyle.Mono,Scale=.9 };
            var mono=Widget.Build(schedule,Today,prefs);
            mono.Width=Math.Round(mono.Width*prefs.Scale);
            mono.Height=Math.Round(mono.Height*prefs.Scale);
            mono.UseLayoutRounding=true;
            var backdrop=Paint("#29393C");
            var scene=new Border { Width=mono.Width+32,Height=mono.Height+32,Padding=new Thickness(16),
                Background=backdrop,Child=mono };
            var snapshot=Runner.Render(scene,"desktop-mono-90");
            CheckHolidayLine(mono);
            // Show the rendered footer at native pixels, including its divider and lower rim.
            var bounds=new Int32Rect(0,snapshot.PixelHeight-80,snapshot.PixelWidth,80);
            var line=new Image { Width=bounds.Width,Height=bounds.Height,
                Source=new System.Windows.Media.Imaging.CroppedBitmap(snapshot,bounds) };
            Runner.Render(line,"holiday-line");
        }

        // Simulate an Excel or SVN replacement of a file in the temporary test folder.
        private static void SaveNodes(string path,string sheet,params (string Address,string Value)[] writes)
        {
            System.IO.File.Copy(path,path+".tmp");
            using(var doc=SpreadsheetDocument.Open(path+".tmp",true))
            {
                var book=doc.WorkbookPart;
                var id=book.Workbook.Descendants<Sheet.Sheet>().Single(s=>s.Name.Value==sheet).Id.Value;
                var cells=((WorksheetPart)book.GetPartById(id)).Worksheet.Descendants<Sheet.Cell>()
                    .ToDictionary(c=>c.CellReference.Value);
                foreach(var update in writes)
                {
                    var cell=cells[update.Address];
                    cell.DataType=Sheet.CellValues.InlineString;
                    cell.InlineString=new Sheet.InlineString(new Sheet.Text(update.Value));
                }
            }
            System.IO.File.Replace(path+".tmp",path,null);
        }

        internal static void TestWorkbookSave(ScheduleStore store,string path)
        {
            // Edit a scratch copy of the distributed workbook the way a spreadsheet
            // application does. This exercises the watcher, header mapping and WPF together.
            string state=path+".todos";
            var todos=new WeeklyTodos(state);
            var page=new DesktopPage();
            var prefs=new Preferences();
            Border panel=null;
            void Refresh()
            {
                todos.Sync(store.Personal.LastLoadedPath,store.Data,Today);
                panel=page.Build(store.Data,Today,prefs,store.Error,todos);
            }
            store.Changed+=Refresh;
            try
            {
                Refresh();
                Expect(panel.Height==Widget.BaseHeight,"scratch file starts empty");
                SaveNodes(path,"其他节点",("B6","2026-12-16"),("C6","测试周会"),("D6","示例 1.0"),
                    ("E6","带上评审材料"),("B7","2026-12-17"),("F7","绿色"),("B8","2026-12-21"),("C8","下周计划"));
                Runner.Wait(()=>todos.Items.Count==1);
                Runner.Render(panel,"saved-todo");
                var meeting=todos.Items.Single();
                Expect(meeting.VersionName=="示例 1.0" && meeting.Note=="带上评审材料" && meeting.Owner=="" &&
                    Has(panel,"测试周会") && ButtonFor(panel,"查看节点详情 测试周会").IsEnabled &&
                    !Has(panel,"下周计划"),"only tasks this week, including version-linked tasks");
                var tip=DesktopPage.TaskTipContent(meeting);
                tip.Measure(new Size(tip.Width,double.PositiveInfinity));
                tip.Height=Math.Ceiling(tip.DesiredSize.Height);
                Runner.Render(tip,"todo-info");
                Expect(Has(tip,meeting.Title) && Has(tip,meeting.Note) && Has(tip,meeting.VersionName),"task tip fields");
                Expect(!Find<Button>(tip).Any() && !todos.Done(meeting),"task details have no action buttons");
                var height=panel.Height;
                Click(panel,"剩余工作节点");
                Expect(Has(panel,"下周计划") && Has(panel,"1 项未完成") && !Has(panel,"测试周会") &&
                    !Find<Button>(panel).Any(b=>AutomationProperties.GetName(b).StartsWith("查看节点详情 ")) &&
                    panel.Height==height,"switch tabs without moving the calendar, plain task has no details");
                Click(panel,"本周工作节点");
                void CheckVersionCountdown()
                {
                    var next=Find<TextBlock>(ButtonFor(panel,"下个节点")).ToList();
                    Expect(next.Any(t=>PlainText(t)=="美术截止" && t.Foreground==Paint(Amber)) &&
                        next.Any(t=>PlainText(t)=="剩余17个工作日") && !Has(panel,"剩余1个工作日"),
                        "custom tasks cannot replace the version countdown");
                    Expect(Find<TextBlock>(ButtonFor(panel,"跳转到美术截止")).Any(t=>t.Text=="美术截止" && t.Foreground==Paint(Amber)),
                        "art remains the highlighted version stage");
                    Expect(DateRing(panel,"2026年12月16日").Background is SolidColorBrush && store.Data.Background(Today.AddDays(2))=="绿色" &&
                        DateRing(panel,"2026年12月17日").Background is SolidColorBrush green && green.Color==((SolidColorBrush)DateFill.Resolve(store.Data,Today.AddDays(2))).Color,
                        "custom task and date-only highlight remain on the calendar");
                }
                CheckVersionCountdown();
                Click(panel,"标记完成 测试周会");
                Expect(Has(panel,"1 / 1 已完成"),"custom task remains checkable");
                CheckVersionCountdown();
                Click(panel,"跳转到 测试周会");
                Expect(Has(panel,"回到今天") && DateRing(panel,"2026年12月16日").BorderThickness.Top>0,"completed task jumps to its date");
                Click(panel,"回到今天");
                Click(panel,"下个节点");
                Expect(Has(panel,"2026年12月") && DateRing(panel,"2027年1月8日").BorderThickness.Top>0,
                    "countdown selects the visible January deadline on December's page");
                Click(panel,"回到今天");

                var customOnly=new Schedule(new List<ProjectVersion>(),
                    new List<Milestone> { new Milestone(Today.AddDays(1),"临时周会",MilestoneKind.Custom,"") },
                    new Dictionary<DateTime,DayInfo>());
                var customTodos=new WeeklyTodos(state);
                customTodos.Sync(path,customOnly,Today);
                var withoutVersion=Widget.Build(customOnly,Today,prefs,"",customTodos);
                withoutVersion.Measure(new Size(withoutVersion.Width,withoutVersion.Height));
                withoutVersion.Arrange(new Rect(withoutVersion.DesiredSize));
                withoutVersion.UpdateLayout();
                Expect(Has(withoutVersion,"暂无版本排期") && Has(withoutVersion,"临时周会") &&
                    !Has(withoutVersion,"剩余1个工作日") && !Has(withoutVersion,"下个节点"),
                    "custom-only schedule keeps tasks without a version countdown");
                System.IO.File.Copy(Preferences.Template(WorkbookKind.Personal),path+".tmp");
                System.IO.File.Replace(path+".tmp",path,null);
                Runner.Wait(()=>todos.Items.Count==0);
                Expect(panel.Height==Widget.BaseHeight && store.Error=="","collapse after save");
                var team=store.Team.LastLoadedPath;
                var friday=Today.AddDays(3);
                SaveNodes(team,"自定义节点",("B6","2026-12-18"),("C6","团建日"),("D6","示例 1.0"),
                    ("E6","行政组"),("F6","14:00 在大堂集合"));
                Runner.Wait(()=>store.Data.On(friday).Any(m=>m.Kind==MilestoneKind.Team));
                Runner.Render(panel,"team-only");
                var tooltip=ButtonFor(panel,"选择2026年12月18日").ToolTip.ToString();
                Expect(tooltip.Contains("团建日") && tooltip.Contains("团队") &&
                    DateFill.Resolve(store.Data,friday) is SolidColorBrush,"team mark and day tooltip");
                Expect(todos.Items.Count==0 && !Has(panel,"本周工作节点") && Has(panel,"剩余17个工作日") &&
                    store.Data.Day(friday).IsWorkday,"team event is neither a todo, a release stage nor a holiday");
                SaveNodes(path,"其他节点",("B6","2026-12-18"),("C6","提交周报"));
                Runner.Wait(()=>store.Data.On(friday).Count==2);
                Runner.Render(panel,"team-and-personal");
                Expect(DateFill.Resolve(store.Data,friday) is LinearGradientBrush &&
                    todos.Items.Single().Title=="提交周报","both sources visible, only personal task is checkable");
                VerifyTeamAgenda(team,path);
                SaveNodes(team,"自定义节点",("B6","无效日期"));
                Runner.Wait(()=>store.Team.Error!="");
                Expect(store.Team.Error.Contains("自定义节点") && store.Team.Error.Contains("第 6 行") &&
                    store.Data.On(friday).Count==2,"bad team activity leaves the good snapshot visible");
                System.IO.File.Copy(Preferences.Template(WorkbookKind.Team),team+".tmp");
                System.IO.File.Replace(team+".tmp",team,null);
                Runner.Wait(()=>store.Error=="" && store.Data.On(friday).Count==1);
                Expect(store.Data.On(friday).Single().Title=="提交周报","team activity removal leaves personal item");
                Console.WriteLine("OK  Team activity reload, same-day personal todo, rollback and removal");
                Console.WriteLine("OK  XLSX save, custom milestone, date-only highlight, next week exclusion and collapse");
            }
            finally
            {
                store.Changed-=Refresh;
                System.IO.File.Delete(state);
            }
        }

        private static void VerifyTeamAgenda(string team,string personal)
        {
            using(var controller=new Controller(new Preferences { TeamPath=team, PersonalPath=personal }))
            {
                controller.Store.Observe(controller.Prefs);
                Runner.Wait(()=>controller.Store.LastRead.HasValue);
                var popup=new CalendarPopup(controller);
                try
                {
                    popup.Prepare(controller.Store.Data,Today,"",CalendarPopup.Page.Versions);
                    Runner.Render(popup.Surface,"team-version");
                    Expect(Find<TextBlock>(popup.Surface).Any(t=>PlainText(t)=="剩余17个工作日"),
                        "version page sticks to next release stage");
                    Click(popup.Surface,"查看 团建日 当天的安排");
                    Runner.Render(popup.Surface,"team-agenda");
                    var lines=Find<TextBlock>(popup.Surface).Select(PlainText).ToList();
                    Expect(lines.Contains("团建日") && lines.Contains("提交周报") && lines.Contains("个人") &&
                        lines.Any(x=>x.Contains("团队") && x.Contains("行政组") && x.Contains("大堂集合")),
                        "tray differentiates both sources and shows organizer and note");
                }
                finally { popup.Close(); }
            }
        }

        private static void Compare(Schedule schedule,WeeklyTodos todos)
        {
            var scene=new Canvas { Width=1380,Height=Widget.BaseHeight+204,ClipToBounds=true };
            var bg=new LinearGradientBrush { StartPoint=new Point(.35,0), EndPoint=new Point(.6,1) };
            bg.GradientStops.Add(new GradientStop(Paint("#142634").Color,0));
            bg.GradientStops.Add(new GradientStop(Paint("#596D79").Color,.46));
            bg.GradientStops.Add(new GradientStop(Paint("#B48871").Color,.70));
            bg.GradientStops.Add(new GradientStop(Paint("#364455").Color,1));
            scene.Background=bg;
            void Ridge(string geometry,string color)
            {
                scene.Children.Add(new System.Windows.Shapes.Path { Data=Geometry.Parse(geometry),Fill=Paint(color) });
            }
            Ridge("M0,440 L90,409 180,426 280,395 375,436 445,418 660,516 783,477 881,492 1032,436 1137,469 1305,378 1390,408 V850 H0 Z","#7060707A");
            Ridge("M0,505 L168,446 264,505 344,507 533,560 719,503 811,525 987,519 1120,474 1170,486 1390,391 V850 H0 Z","#A33E5361");
            Ridge("M0,549 L112,563 196,537 479,639 750,574 835,598 974,560 1177,584 1290,520 1390,476 V850 H0 Z","#D32C414B");
            Ridge("M0,698 L109,610 149,634 280,620 518,678 661,666 815,688 1000,638 1100,661 1390,565 V850 H0 Z","#22353A");
            Ridge("M0,673 L160,733 389,740 579,803 721,792 810,733 994,748 1076,708 1254,707 1390,651 V850 H0 Z","#16282D");
            for(int i=0;i<3;i++)
            {
                var style=(CalendarStyle)i;
                var pref=new Preferences { Glass=.25,Style=style };
                var widget=Widget.Build(schedule,Today,pref,"",todos);
                int x=24+i*450;
                var caption=Row(Text("0"+(i+1),15,Muted).Space(0,0,12),Text(DesktopInk.Title(style),22,White,true));
                Canvas.SetLeft(caption,x+3); Canvas.SetTop(caption,18);
                scene.Children.Add(caption);
                Canvas.SetLeft(widget,x);
                Canvas.SetTop(widget,66);
                scene.Children.Add(widget);
            }
            Runner.Render(scene,"styles");
        }
    }
}
