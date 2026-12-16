using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using ProjectCalendar.Core;
using static ProjectCalendar.UI.Design;

namespace ProjectCalendar.UI
{
    internal sealed partial class CalendarPopup
    {
        private UIElement Switch(string title,bool value,Action click)
        {
            var knob=Box(null,value ? Ink : Soft,6);
            knob.Width=knob.Height=12;
            knob.HorizontalAlignment=value ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            var track=Box(knob,value ? Aqua : "Transparent",9,2,2);
            track.BorderBrush=Paint(value ? Aqua : Muted);
            track.BorderThickness=new Thickness(1);
            track.Width=34;
            var btn=ActionButton(Pair(Text(title,14),track,39).Space(6,0,5),title,click,41);
            btn.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            return btn;
        }
        private UIElement Adjust(string title,double value,double low,double high,Action<double> change)
        {
            var percentage=Text(value.ToString("0")+"%",13,Aqua);
            var slider=new Slider { Minimum=low, Maximum=high, Value=value, SmallChange=5, LargeChange=10, TickFrequency=5,
                IsSnapToTickEnabled=true, IsMoveToPointEnabled=true, Height=24, Cursor=Cursors.Hand, Foreground=Paint(Aqua) };
            System.Windows.Automation.AutomationProperties.SetName(slider,title);
            slider.ValueChanged+=(s,e)=>{ percentage.Text=slider.Value.ToString("0")+"%"; change(slider.Value); app.PreviewWidget(); };
            slider.AddHandler(Thumb.DragCompletedEvent,new DragCompletedEventHandler((s,e)=>app.Save()));
            slider.PreviewMouseLeftButtonUp+=(s,e)=>app.Save();
            slider.KeyUp+=(s,e)=>app.Save();
            return Column(Pair(Text(title,13.5),percentage,28),slider.Space(0,4)).Space(6,4,6,4);
        }
        private UIElement WorkbookSettings(WorkbookKind kind)
        {
            var source=app.Store.Source(kind);
            var name=Preferences.Title(kind);
            var path=app.Prefs.Workbook(kind);
            var failed=source.Error!="";
            var state=Text(failed ? "读取失败" : source.LastRead?.ToString("HH:mm:ss 已读取")??"等待读取",
                11.5,failed ? Amber : Muted);
            var heading=Pair(Text(name,14.5),state,25);
            var hint=Text(kind==WorkbookKind.Team ? "版本排期、休假调班、自定义节点  ·  可选 SVN 工作副本" :
                "其他节点、待办和日期底色  ·  建议保存在本机",12,Muted);
            var location=Text(path,12,Soft);
            location.TextWrapping=TextWrapping.Wrap;
            location.ToolTip=path;
            var links=Row(LabelButton("选择"+name+"表",()=>app.ChooseWorkbook(kind),Aqua),
                LabelButton("打开"+name,()=>app.OpenWorkbook(kind)),
                LabelButton("打开文件夹",()=>app.OpenFolder(kind)));
            var group=Column(heading,hint.Space(0,2),location.Space(0,6));
            string notice=failed ? source.Error : kind==WorkbookKind.Personal ? app.VersionNotice : "";
            if(notice!="")
            {
                var issue=Text(notice,12,Amber);
                issue.TextWrapping=TextWrapping.Wrap;
                group.Children.Add(issue.Space(0,4));
            }
            group.Children.Add(links.Space(-10,2));
            return group.Space(6,6,6,5);
        }

        private Grid Settings()
        {
            var p=app.Prefs;
            var themes=new UniformGrid { Columns=3,Rows=1 };
            foreach(CalendarStyle style in Enum.GetValues(typeof(CalendarStyle)))
            {
                var face=new DesktopInk(false,style);
                bool picked=p.Style==style;
                var word=DesktopInk.Title(style);
                var sample=Row(face.Type("15",18,picked ? Aqua : Soft).Space(0,0,7),
                    face.Type(word,14,picked ? Aqua : White));
                var select=ActionButton(sample,"桌面风格 · "+word,()=>app.ApplyStyle(style),42);
                themes.Children.Add(new Border { Child=select, BorderBrush=Paint(picked ? Aqua : Line),
                    BorderThickness=new Thickness(0,0,0,picked ? 2 : 1) });
            }
            var body=Column(
                WorkbookSettings(WorkbookKind.Team),
                Rule(),
                WorkbookSettings(WorkbookKind.Personal),
                Rule().Space(0,0,0,5),
                Switch("显示桌面日历",p.ShowDesktop,()=>app.Display(!p.ShowDesktop)),
                Switch("开机自动启动",Preferences.AutoStart,app.ToggleStartup),
                Rule().Space(0,9,0,12),
                Text("桌面风格",14).Space(6,0,0,5),
                themes.Space(6,0,6,10),
                Adjust("组件大小",p.Scale*100,70,150,n=>p.Scale=n/100),
                Adjust("玻璃透明度",100-p.Glass*100,0,100,n=>p.Glass=1-n/100),
                Switch("磨砂模糊（默认关闭）",p.Frosted,()=>{ p.Frosted=!p.Frosted; app.PreviewWidget(); app.Save(); Render(); }),
                Switch("浅色壁纸用深色文字",p.DarkText,()=>{ p.DarkText=!p.DarkText; app.PreviewWidget(); app.Save(); Render(); }),
                Text("长按右上角十字拖动位置，拖动边缘等比缩放。",12,Muted).Space(6,9),
                Text("在月历内向下滚动看更多月份，向上滚动放大。",12,Muted).Space(6,4),
                Text("按住 Ctrl 滚动可逐个增减月份，包括三个月同屏。",12,Muted).Space(6,4),
                LabelButton("恢复默认位置和外观",app.Reset,Aqua).Space(0,8),
                Rule().Space(0,21,0,14),
                Text("内置 2026、2027 年中国大陆放假调休安排。",12,Muted).Space(6,4),
                Text("其他年份暂按双休计算，Excel 中的安排优先。",12,Muted).Space(6,4),
                Rule().Space(0,15,0,10),
                Text("团队自定义节点",14).Space(6),
                Text("在团队表的「自定义节点」填日期和名称，如团建日。",12,Soft).Space(6,5),
                Text("粉色标记团队活动，活动不改变出勤或个人待办。",12,Muted).Space(6,4),
                Text("个人工作节点",14).Space(6,14),
                Text("跨周未完成的节点排在本周最前面，日期标红，勾选后移除。",12,Soft).Space(6,5),
                Text("「剩余」只列下周一及以后的未完成节点。",12,Muted).Space(6,4),
                Text("勾选完成，点标题跳转日期，点「！」查看版本和备注。",12,Muted).Space(6,4),
                Text("所属版本可留空，关闭个人表后从团队排期同步下拉选项。",12,Muted).Space(6,4),
                Text("日期底色",14).Space(6,14),
                Text("在「其他节点」填日期和底色即可单独标色。",12,Soft).Space(6,5),
                Text("留空时按节点类型配色，选「无底色」可取消。",12,Muted).Space(6,4));
            return PageLayout(PageTitle("设置"),body,Footer());
        }
    }
}
