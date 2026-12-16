using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Collections.Generic;
using ProjectCalendar.Core;
using ProjectCalendar.UI;

namespace ProjectCalendar.Tests
{
    internal static class Runner
    {
        private static readonly DateTime Sample=new DateTime(2026,12,15);
        private static void Require(bool passed,string scenario)
        {
            if (!passed) throw new Exception("Failed: "+scenario);
        }
        [STAThread]
        public static int Main()
        {
            try
            {
                var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
                CoreTests.Run();
                RunLogTests.Run();
                TodoTests.Run();
                PersonalVersionListTests.Run();
                Schedule Read(WorkbookKind kind) => ExcelScheduleReader.Load(Preferences.Template(kind),kind);
                var model=Schedule.Merge(Read(WorkbookKind.Team),Read(WorkbookKind.Personal));
                Require(model.Versions.Count==1 && model.Milestones.Count==4,"template contents");
                var version=model.Current(Sample);
                Require(version.Name=="示例 1.0","sample version");
                Require(version.TotalDays==42 && model.Workdays(version.Start,version.Release)==29,"42/29");
                var late=new ProjectVersion("示例 2.0",new DateTime(2028,1,20),new DateTime(2028,3,2),
                    Enumerable.Empty<Milestone>());
                Require(Design.Duration(model,late)=="42 天  /  可用 约 30 天" &&
                    model.Workdays(late.Start,late.Release)==30,"estimated workdays from calendar");
                var known=new ProjectVersion("known",version.Start,version.Release,version.Milestones);
                Require(Design.Duration(model,known)=="42 天  /  可用 29 天","known holiday calendar takes priority");
                Require(model.Next(Sample).Date==new DateTime(2027,1,8) &&
                    model.Workdays(Sample,model.Next(Sample).Date)==17,"24/17");
                Console.WriteLine("OK  Included xlsx and sample countdown");
                TestReload();
                GlassTests.Run(model);
                DesktopTests.Run(model);
                ColorRules(model);
                Layout(model);
                app.Shutdown();
                return 0;
            }
            catch(Exception e) { Console.Error.WriteLine(e.ToString()); return 1; }
        }
        private static void ColorRules(Schedule model)
        {
            var dates=new Dictionary<DateTime,string>();
            var marks=model.Milestones.ToList();
            var art=new DateTime(2027,1,8);
            var branch=new DateTime(2027,1,13);
            var formal=new DateTime(2027,1,22);
            var palette=new[] {"橙色","蓝色","青色","红色","紫色","绿色","粉色","黄色","无底色","#2D79E6"};
            for(int i=0;i<palette.Length;i++) dates[formal.AddDays(i+1)]=palette[i];
            marks.Add(new Milestone(art,"评审",MilestoneKind.Custom,""));
            dates[branch]="无底色";
            dates[formal]="粉色";
            var sample=new Schedule(model.Versions.ToList(),marks,new Dictionary<DateTime,DayInfo>(),dates);
            Require(DateFill.Resolve(sample,art) is LinearGradientBrush,"multi-category date");
            Require(DateFill.Resolve(sample,branch)==null && sample.On(branch).Count==1,"explicit color removal only");
            Require(((SolidColorBrush)DateFill.Resolve(sample,formal)).Color==((SolidColorBrush)DateFill.Resolve(sample,formal.AddDays(7))).Color,"named color overrides automatic");
            Require(sample.On(formal.AddDays(2)).Count==0 && DateFill.Resolve(sample,formal.AddDays(2))!=null,"color without events");
            Require(((SolidColorBrush)DateFill.Resolve(sample,formal.AddDays(palette.Length))).Color.R==0x2D,"custom color");
            Render(Widget.Build(sample,art,new Preferences()),"colors");
            Console.WriteLine("OK  Background colors, automatic split, explicit override and color-only dates");
        }
        private static void TestReload()
        {
            var temp=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            var path=Path.Combine(temp,"test.xlsx");
            var personal=Path.Combine(temp,"personal.xlsx");
            string config=Path.Combine(temp,"settings.xml");
            try
            {
                File.Copy(Preferences.Template(WorkbookKind.Team),path);
                File.Copy(Preferences.Template(WorkbookKind.Personal),personal);
                var p=new Preferences { Scale=1.15, Glass=.67, ShowDesktop=false, Style=CalendarStyle.Mono,
                    Left=-264, Top=45, DesktopMonths=3 };
                var select=p.SelectWorkbook(WorkbookKind.Team,path);
                Wait(()=>select.IsCompleted);
                select.GetAwaiter().GetResult();
                select=p.SelectWorkbook(WorkbookKind.Personal,personal);
                Wait(()=>select.IsCompleted);
                select.GetAwaiter().GetResult();
                foreach(var invalid in new[]{personal,Preferences.Template(WorkbookKind.Personal),path+".xls"})
                {
                    select=p.SelectWorkbook(WorkbookKind.Team,invalid);
                    Wait(()=>select.IsCompleted);
                    Require(select.Exception?.GetBaseException() is InvalidDataException &&
                        p.TeamPath==path && p.PersonalPath==personal,"reject duplicate, swapped and non-xlsx selections");
                }
                p.Save(config);
                p.Save(config);
                var saved=Preferences.Load(config);
                Require(saved.DesktopMonths==3,"three-month desktop survives restart");
                Require(saved.Style==CalendarStyle.Mono && !saved.ShowDesktop && saved.Scale==1.15 && saved.Glass==.67 && saved.Left==-264 &&
                    saved.Workbook(WorkbookKind.Team)==path && saved.Workbook(WorkbookKind.Personal)==personal,"two-path settings");
                File.WriteAllText(config,"<Preferences><Glass>0.82</Glass><Scale>0.9</Scale><Left>-1280</Left><Top>320</Top></Preferences>");
                var migration=Preferences.Load(config);
                Require(migration.DesktopMonths==1,"legacy settings open with a single month");
                foreach(int count in new[]{0,5})
                {
                    File.WriteAllText(config,"<Preferences><DesktopMonths>"+count+"</DesktopMonths></Preferences>");
                    int restored=Preferences.Load(config).DesktopMonths;
                    Require(restored>=1 && restored<=4,"invalid month count "+count);
                }
                Require(migration.Glass==Preferences.DefaultGlass && migration.Scale==.9 && migration.Left==-1280 && migration.Top==320 && !migration.Frosted,"migrate former opaque default");
                migration.Glass=0;
                migration.Frosted=false;
                migration.Save(config);
                var clear=Preferences.Load(config);
                Require(clear.Glass==0 && !clear.Frosted,"fully transparent glass survives restart");
                using(var source=new ScheduleStore())
                {
                    source.Observe(saved);
                    Wait(()=>source.LastRead.HasValue);
                    var previous=source.Data;
                    Require(previous.Milestones.Count==4,source.Error);
                    File.WriteAllText(path,"partial save");
                    Wait(()=>source.Error.Contains("团队排期"));
                    Require(ReferenceEquals(previous,source.Data),"retain last good data");
                    var lastPersonal=source.Personal.Data;
                    File.Copy(Preferences.Template(WorkbookKind.Personal),personal+".tmp");
                    File.Replace(personal+".tmp",personal,null);
                    Wait(()=>source.Personal.Data!=lastPersonal);
                    Require(source.Error.Contains("团队排期") && source.Data.Versions.Count==1,"personal reload during team error");
                    File.Copy(Preferences.Template(WorkbookKind.Team),path+".tmp");
                    var elapsed=Stopwatch.StartNew();
                    File.Replace(path+".tmp",path,null);
                    Wait(()=>source.Error.Length==0 && !ReferenceEquals(source.Data,previous));
                    Require(elapsed.ElapsedMilliseconds<2000,"restore after replace");
                    Console.WriteLine("OK  Two workbook selections, retained snapshots and replacement refresh in "+elapsed.ElapsedMilliseconds+" ms");
                    File.WriteAllText(personal,"partial save");
                    Wait(()=>source.Error.Contains("个人节点"));
                    var lastTeam=source.Team.Data;
                    File.Copy(Preferences.Template(WorkbookKind.Team),path+".tmp");
                    File.Replace(path+".tmp",path,null);
                    Wait(()=>source.Team.Data!=lastTeam);
                    Require(source.Error.Contains("个人节点") && source.Data.Versions.Count==1,"team reload during personal error");
                    File.Copy(Preferences.Template(WorkbookKind.Personal),personal+".tmp");
                    File.Replace(personal+".tmp",personal,null);
                    Wait(()=>source.Error=="");
                    DesktopTests.TestWorkbookSave(source,personal);
                }
            } finally {
                File.Delete(personal); File.Delete(personal+".tmp");
                File.Delete(path); File.Delete(path+".tmp"); File.Delete(config); File.Delete(config+".new"); Directory.Delete(temp);
            }
        }

        internal static void Wait(Func<bool> pass)
        {
            var timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(20) };
            var frame=new DispatcherFrame();
            var start=Stopwatch.StartNew();
            timer.Tick+=(s,e)=>{ if(pass()||start.ElapsedMilliseconds>=6000) frame.Continue=false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
            timer.Stop();
            Require(pass(),"dispatcher timeout");
        }
        private static void Layout(Schedule model)
        {
            var prefs=new Preferences();
            using (var ctl=new Controller(prefs))
            {
                ctl.Store.Observe(prefs);
                Wait(()=>ctl.Store.LastRead!=null);
                var surface=Widget.Build(model,Sample,prefs);
                Render(surface,"desktop");
                Require(Labels(surface).Contains("剩余17个工作日"),"desktop countdown");
                Render(Widget.Build(model,new DateTime(2027,1,8),prefs),"jan");
                Render(Widget.Build(Schedule.Empty,Sample,prefs),"move");
                var popup=new CalendarPopup(ctl);
                popup.Prepare(model,Sample,"");
                Render(popup.Surface,"popup");
                DesktopTests.CheckFestivalColors(popup.Surface);
                Require(Labels(popup.Surface).Any(t=>t.Contains("美术")),"empty day with future milestone");
                popup.SelectDay(new DateTime(2026,12,22));
                Render(popup.Surface,"tray-festival");
                DesktopTests.Click(popup.Surface,"查看元旦假期");
                Render(popup.Surface,"tray-holiday");
                Require(Labels(popup.Surface).Contains("2026 年 12 月"),"visible holiday keeps the popup on December");
                DesktopTests.CheckCalendarGrid(popup.Surface,false);
                DesktopTests.Click(popup.Surface,"2027年1月8日");
                Render(popup.Surface,"day");
                Require(Labels(popup.Surface).Contains("2026 年 12 月") && Labels(popup.Surface).Contains("美术截止"),
                    "January cell opens its agenda on December's page");
                DesktopTests.Click(popup.Surface,"回到今天");
                Render(popup.Surface,"tray-today");
                Require(Labels(popup.Surface).Contains("剩余17个工作日"),"return today on popup");
                popup.Navigate(CalendarPopup.Page.Versions);
                Render(popup.Surface,"versions");
                Require(Labels(popup.Surface).Contains("示例 1.0"),"version");
                // Keep the build machine's path out of published settings previews.
                prefs.TeamPath=@"项目工作副本\团队排期.xlsx";
                prefs.PersonalPath=@"本机文档\个人节点.xlsx";
                popup.Navigate(CalendarPopup.Page.Settings);
                Render(popup.Surface,"settings");
                Require(Labels(popup.Surface).Contains("选择团队排期表") && Labels(popup.Surface).Contains("选择个人节点表"),
                    "separate workbook pickers");
                prefs.TeamPath=prefs.PersonalPath=null;
                var more=model.Versions.Concat(new[]{new ProjectVersion("示例 1.1",Sample,Sample.AddDays(10),
                    Enumerable.Empty<Milestone>())}).ToList();
                var two=new Schedule(more,model.Milestones.ToList(),new Dictionary<DateTime,DayInfo>());
                popup.Prepare(two,Sample,"",CalendarPopup.Page.Versions);
                Render(popup.Surface,"overlap");
                Require(Labels(popup.Surface).Contains("示例 1.1"),"nearest release in popup");
                Require(!DesktopTests.ButtonFor(popup.Surface,"上个版本").IsEnabled,"popup first version bound");
                DesktopTests.Click(popup.Surface,"下个版本");
                Render(popup.Surface,"switch");
                Require(Labels(popup.Surface).Contains("示例 1.0"),"browse overlapping versions");
                Require(!DesktopTests.ButtonFor(popup.Surface,"下个版本").IsEnabled,"popup last version bound");
                DesktopTests.Click(popup.Surface,"上个版本");
                Render(popup.Surface,"tray-back");
                Require(Labels(popup.Surface).Contains("示例 1.1"),"previous version");
                CheckPopupNavigation(popup,model);
                popup.Close();
            }
            Console.WriteLine("OK  WPF desktop, month, date, version and settings surfaces rendered");
        }

        private static void CheckPopupNavigation(CalendarPopup popup,Schedule model)
        {
            const string december="2026 年 12 月", january="2027 年 1 月";
            void Click(string name)
            {
                DesktopTests.Click(popup.Surface,name);
                Arrange(popup.Surface);
            }
            void Press(Key key)
            {
                Require(popup.NavigateCalendar(key),"calendar key "+key);
                Arrange(popup.Surface);
            }
            void Check(string month,string detail)
            {
                var labels=Labels(popup.Surface).ToList();
                Require(labels.Contains(month) && labels.Any(t=>t.Contains(detail)),month+" with "+detail+" selected");
            }

            popup.Prepare(model,Sample,"",CalendarPopup.Page.Versions);
            Arrange(popup.Surface);
            Click("查看 美术 当天的安排");
            Check(december,"美术截止");
            popup.Sync(model,Sample,"");
            popup.Navigate(CalendarPopup.Page.Calendar); // Sync defers rendering while the popup is hidden.
            Arrange(popup.Surface);
            Check(december,"1 月 8 日");
            Click("查看所有版本的排期");
            Click("查看 分支 当天的安排");
            Check(january,"切分支");
            Click("回到今天");
            Check(december,"今天   12 月 15 日");

            Click("2026年11月30日");
            Check(december,"11 月 30 日");
            Press(Key.Left);
            Check("2026 年 11 月","11 月 29 日");
            Press(Key.Home);
            Click("2027年1月10日");
            Check(december,"1 月 10 日");
            Press(Key.Right);
            Check(january,"1 月 11 日");
            Click("2026年12月31日");
            Check(january,"12 月 31 日");
            Press(Key.PageUp);
            Check(december,"12 月 31 日");
            Click("2027年1月8日");
            Press(Key.PageDown);
            Check(january,"1 月 8 日");

            popup.Prepare(model,new DateTime(2026,12,30),"");
            Arrange(popup.Surface);
            Click("2027年1月8日");
            Click("下个月");
            Check(january,"1 月 8 日");
            Click("2026年12月30日");
            Check(january,"回到今天");
            Press(Key.Home);
            Check(december,"今天   12 月 30 日");
        }

        private static IEnumerable<string> Labels(DependencyObject root)
        {
            if(root is TextBlock block) yield return Design.PlainText(block);
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
                foreach(string text in Labels(VisualTreeHelper.GetChild(root,i))) yield return text;
        }
        internal static void Arrange(FrameworkElement root)
        {
            int w=(int)root.Width, h=(int)root.Height;
            root.Measure(new Size(w,h));
            root.Arrange(new Rect(0,0,w,h));
            root.UpdateLayout();
        }
        internal static RenderTargetBitmap Render(FrameworkElement root,string name)
        {
            int w=(int)root.Width, h=(int)root.Height;
            Arrange(root);
            var image=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            image.Render(root);
            var png=new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(image));
            var dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"preview");
            Directory.CreateDirectory(dir);
            using(var stream=File.Create(Path.Combine(dir,name+".png"))) png.Save(stream);
            return image;
        }
    }
}
