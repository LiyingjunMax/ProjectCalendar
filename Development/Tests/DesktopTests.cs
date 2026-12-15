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
    internal static class DesktopTests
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
            Expect(Has(updated,"2027年1月") && Has(updated,"2026年12月15日"),"date stays fixed");
            CheckTargetLine(updated,ArtTarget);
            Click(updated,"回到今天");
            CheckTargetLine(updated);
            Click(updated,HolidayText);
            Expect(Has(updated,"2027年1月"),"holiday link");
            CheckTargetLine(updated,"距离目标日有17天(13个工作日)");
            Runner.Render(updated,"holiday-jump");
            CheckCalendarGrid(updated,true);
            Click(updated,"回到今天");
            Expect(!Has(updated,"回到今天") && Has(updated,"2026年12月"),"clear holiday selection");
            CheckTargetDay(updated);
            CheckHolidayAtScale(original);
            try
            {
                events.Add(new Milestone(Today.AddDays(1),"确认设计素材清单",MilestoneKind.Custom,"","美术"));
                events.Add(new Milestone(Today.AddDays(3),"整理本周测试反馈",MilestoneKind.Custom,""));
                var schedule=new Schedule(versions,events,rules);
                todos.Sync("preview.xlsx",schedule,Today);
                var sheet=page.Build(schedule,Today,prefs,"",todos);
                Runner.Render(sheet,"todo");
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
                Expect(sheet.Height==Widget.BaseHeight,"collapse next week");
            }
            finally { System.IO.File.Delete(path); }
            Console.WriteLine("OK  Desktop navigation, holiday, WPF todo actions, three styles");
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
            Click(panel,"选择2027年1月4日");
            Expect(Has(panel,"2027年1月"),"selecting a trailing date opens its month");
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
            var next=Find<TextBlock>(grid).Single(x=>x.Text=="8");
            var nextCell=(Grid)((Grid)next.Parent).Parent;
            var gap=nextCell.TranslatePoint(new Point(0,0),grid).Y-cell.TranslatePoint(new Point(0,cell.ActualHeight),grid).Y;
            Expect(gap>=(desktop ? 6 : 4),"weekly separation");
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
                System.IO.File.Copy(path,path+".tmp");
                using(var doc=SpreadsheetDocument.Open(path+".tmp",true))
                {
                    var book=doc.WorkbookPart;
                    var id=book.Workbook.Descendants<Sheet.Sheet>().Single(s=>s.Name.Value=="其他节点").Id.Value;
                    var cells=((WorksheetPart)book.GetPartById(id)).Worksheet.Descendants<Sheet.Cell>()
                        .ToDictionary(c=>c.CellReference.Value);
                    void Write(string address,string value)
                    {
                        var cell=cells[address];
                        cell.DataType=Sheet.CellValues.InlineString;
                        cell.InlineString=new Sheet.InlineString(new Sheet.Text(value));
                    }
                    Write("B6","2026-12-16"); Write("C6","测试周会"); Write("D6","示例 1.0");
                    Write("B7","2026-12-17"); Write("G7","绿色");
                    Write("B8","2026-12-21"); Write("C8","下周计划");
                }
                System.IO.File.Replace(path+".tmp",path,null);
                Runner.Wait(()=>todos.Items.Count==1);
                Runner.Render(panel,"saved-todo");
                Expect(todos.Items.Single().VersionName=="示例 1.0" && Has(panel,"测试周会") &&
                    !Has(panel,"下周计划"),"only tasks this week, including version-linked tasks");
                Border DateRing(string number)
                {
                    var grid=Find<System.Windows.Controls.Primitives.UniformGrid>(panel).Single(g=>g.Rows==6 && g.Columns==7);
                    var day=Find<TextBlock>(grid).Single(t=>t.Text==number);
                    return ((Grid)((Grid)day.Parent).Parent).Children.OfType<Border>().Single();
                }
                void CheckVersionCountdown()
                {
                    var next=Find<TextBlock>(ButtonFor(panel,"下个节点")).ToList();
                    Expect(next.Any(t=>PlainText(t)=="美术截止" && t.Foreground==Paint(Amber)) &&
                        next.Any(t=>PlainText(t)=="剩余17个工作日") && !Has(panel,"剩余1个工作日"),
                        "custom tasks cannot replace the version countdown");
                    Expect(Find<TextBlock>(ButtonFor(panel,"跳转到美术截止")).Any(t=>t.Text=="美术截止" && t.Foreground==Paint(Amber)),
                        "art remains the highlighted version stage");
                    Expect(DateRing("16").Background is SolidColorBrush && store.Data.Background(Today.AddDays(2))=="绿色" &&
                        DateRing("17").Background is SolidColorBrush green && green.Color==((SolidColorBrush)DateFill.Resolve(store.Data,Today.AddDays(2))).Color,
                        "custom task and date-only highlight remain on the calendar");
                }
                CheckVersionCountdown();
                Click(panel,"标记完成 测试周会");
                Expect(Has(panel,"1 / 1 已完成"),"custom task remains checkable");
                CheckVersionCountdown();
                Click(panel,"跳转到 测试周会");
                Expect(Has(panel,"回到今天") && DateRing("16").BorderThickness.Top>0,"completed task jumps to its date");
                Click(panel,"回到今天");
                Click(panel,"下个节点");
                Expect(Has(panel,"2027年1月") && DateRing("8").BorderThickness.Top>0,"version countdown jumps to art deadline");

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
                Console.WriteLine("OK  XLSX save, custom milestone, date-only highlight, next week exclusion and collapse");
            }
            finally
            {
                store.Changed-=Refresh;
                System.IO.File.Delete(state);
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
