using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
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
        private Grid Settings()
        {
            var p=app.Prefs;
            var path=Text(p.Workbook,13,Soft);
            path.TextWrapping=TextWrapping.Wrap;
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
            var file=LabelButton("选择排期表",app.ChooseWorkbook,Aqua);
            var body=Column(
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
                LabelButton("恢复默认位置和外观",app.Reset,Aqua).Space(0,8),
                Rule().Space(0,21,0,14),
                Text("当前排期表",14).Space(6),
                path.Space(6,7,6,12),
                Row(file,LabelButton("打开所在文件夹",app.OpenFolder).Space(5)).Space(6),
                Text("内置 2026、2027 年中国大陆放假调休安排。",12,Muted).Space(6,18),
                Text("其他年份暂按双休计算，Excel 中的安排优先。",12,Muted).Space(6,4),
                Rule().Space(0,15,0,10),
                Text("本周工作节点",14).Space(6),
                Text("「其他节点」中本周的事项可在桌面打勾。",12,Soft).Space(6,5),
                Text("完成状态保存在本机，点击标题可跳到当天。",12,Muted).Space(6,4),
                Text("日期底色",14).Space(6,14),
                Text("在「其他节点」填日期和底色即可单独标色。",12,Soft).Space(6,5),
                Text("留空时按节点类型配色，选「无底色」可取消。",12,Muted).Space(6,4));
            if(error.Length>0)
            {
                var issue=Text(error,13,Amber);
                issue.TextWrapping=TextWrapping.Wrap;
                body.Children.Add(issue.Space(6,10));
            }
            return PageLayout(PageTitle("设置"),body,Footer());
        }
    }
}
