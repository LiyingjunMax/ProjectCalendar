using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using ProjectCalendar.Core;

namespace ProjectCalendar.UI
{
    // The color of each milestone is shared by both calendars and the agenda.
    internal static class Design
    {
        internal const string White = "#F5F6F7", Soft = "#D1D7DB", Muted = "#AFB9C0",
            Aqua = "#9DD4F7", Amber = "#F7CA83", Red = "#FFA29A", Blue = "#9DC9FA",
            Line = "#28F2F6F8", Violet = "#C8B5EF", Ink = "#192B36",
            FestivalGold = "#F2CE84", FestivalOchre = "#814905";
        private static readonly Dictionary<string, SolidColorBrush> Colors = new Dictionary<string, SolidColorBrush>();
        internal static readonly FontFamily UiFont = new FontFamily("Microsoft YaHei UI, Segoe UI");
        private static readonly ControlTemplate ButtonLook = MakeButton();

        internal const string ArrowLeft = "M15 5 L8 12 15 19", ArrowRight = "M9 5 L16 12 9 19",
            ArrowBack = "M19 12 H5 M12 5 L5 12 12 19",
            Clock = "M12 2 A10 10 0 1 1 11.999 2 M12 6 V12 L16 14.5",
            Layers = "M2 7 L12 2 22 7 12 12 Z M2 12 L12 17 22 12 M2 17 L12 22 22 17",
            Moon = "M21 14 A9.5 9.5 0 0 1 10 3 A9.5 9.5 0 1 0 21 14Z",
            File = "M5 2 H14 L20 8 V22 H5 Z M14 2 V8 H20 M8 12 H17 M8 16 H17 M12 12 V19",
            RefreshIcon = "M20 9 A8.5 8.5 0 1 0 20 16 M20 4 V10 H14",
            SettingsIcon = "M3 6 H6 M12 6 H21 M3 18 H12 M18 18 H21 M9 3 A3 3 0 1 1 8.999 3 M15 15 A3 3 0 1 1 14.999 15",
            Move = "M2 12 H22 M12 2 V22 M5 9 L2 12 5 15 M19 9 L22 12 19 15 M9 5 L12 2 15 5 M9 19 L12 22 15 19",
            LockIcon = "M7 10 V7 A5 5 0 0 1 17 7 V10 M5 10 H19 V21 H5Z M12 14 V17",
            CheckIcon = "M4 12 L10 18 21 6",
            DateIcon = "M4 5 H20 V21 H4 Z M4 10 H20 M8 3 V7 M16 3 V7 M9 15 H11",
            Alert = "M12 2 L23 21 H1 Z M12 9 V14 M12 17 V17.4",
            CloseIcon = "M6 6 L18 18 M6 18 L18 6";
        internal static SolidColorBrush Paint(string value)
        {
            SolidColorBrush result;
            if (!Colors.TryGetValue(value, out result))
            {
                result = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
                result.Freeze();
                Colors.Add(value, result);
            }
            return result;
        }
        internal static string Tint(MilestoneKind kind)
        {
            switch (kind)
            {
                case MilestoneKind.Art: return Amber;
                case MilestoneKind.Branch: return Blue;
                case MilestoneKind.Preview: return "#92D8C5";
                case MilestoneKind.Release: return Red;
                case MilestoneKind.Team: return "#F8ABCB";
                default: return Violet;
            }
        }
        internal static TextBlock Text(string value, double size=13, string color=White, bool bold=false)
        {
            return new TextBlock {
                Text = value ?? "", Foreground = Paint(color), FontFamily = UiFont, FontSize = size,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
        }
        internal static T Space<T>(this T element, double left=0, double top=0, double right=0, double bottom=0) where T : FrameworkElement
        {
            element.Margin = new Thickness(left, top, right, bottom);
            return element;
        }
        internal static StackPanel Row(params UIElement[] items)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var item in items) row.Children.Add(item);
            return row;
        }
        internal static StackPanel Column(params UIElement[] items)
        {
            var col = new StackPanel();
            foreach(var item in items) col.Children.Add(item);
            return col;
        }
        internal static Grid Pair(FrameworkElement left, FrameworkElement right, double height)
        {
            var grid = new Grid { Height = height };
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(right,1);
            grid.Children.Add(left);
            grid.Children.Add(right);
            return grid;
        }
        internal static Border Rule() => new Border { Height = 1, Background = Paint(Line) };
        internal static Ellipse Dot(string color, double size=6)
        {
            return new Ellipse { Width = size, Height = size, Fill = Paint(color), VerticalAlignment = VerticalAlignment.Center };
        }
        internal static FrameworkElement Icon(string geometry, double size=18, string color=Soft)
        {
            var canvas = new Canvas { Width=24, Height=24 };
            canvas.Children.Add(new Path {
                Data = Geometry.Parse(geometry), Stroke=Paint(color), StrokeThickness=1.55,
                StrokeStartLineCap=PenLineCap.Round, StrokeEndLineCap=PenLineCap.Round, StrokeLineJoin=PenLineJoin.Round
            });
            return new Viewbox { Child=canvas, Width=size, Height=size, VerticalAlignment=VerticalAlignment.Center };
        }
        internal static Border Box(UIElement child, string color, double radius, double px=0, double py=0)
        {
            return new Border { Child=child, Background=Paint(color), CornerRadius=new CornerRadius(radius),
                Padding=new Thickness(px,py,px,py), VerticalAlignment=VerticalAlignment.Center };
        }
        private static ControlTemplate MakeButton()
        {
            var result = new ControlTemplate(typeof(Button));
            var outer = new FrameworkElementFactory(typeof(Border), "Surface");
            outer.SetValue(Border.CornerRadiusProperty, new CornerRadius(2));
            outer.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            var inner = new FrameworkElementFactory(typeof(ContentPresenter));
            inner.SetValue(FrameworkElement.HorizontalAlignmentProperty,new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            inner.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            inner.SetValue(FrameworkElement.MarginProperty, new TemplateBindingExtension(Control.PaddingProperty));
            outer.AppendChild(inner);
            result.VisualTree = outer;
            foreach(var dp in new[] { UIElement.IsKeyboardFocusedProperty, UIElement.IsMouseOverProperty, ButtonBase.IsPressedProperty })
            {
                var trigger = new Trigger { Property=dp, Value=true };
                trigger.Setters.Add(new Setter(Border.BackgroundProperty,Paint(dp==ButtonBase.IsPressedProperty ? "#42B4D8EA" : "#20DAF0FF"),"Surface"));
                result.Triggers.Add(trigger);
            }
            return result;
        }
        internal static Button ActionButton(UIElement content, string name, Action click, double height=34, double width=double.NaN)
        {
            var btn = new Button {
                Content=content, Height=height, Width=width, Cursor=System.Windows.Input.Cursors.Hand,
                VerticalAlignment=VerticalAlignment.Center, HorizontalContentAlignment=HorizontalAlignment.Center,
                Background=Brushes.Transparent, Template=ButtonLook, ToolTip=name, FocusVisualStyle=null
            };
            AutomationProperties.SetName(btn,name);
            btn.Click += (s,e) => click();
            return btn;
        }
        internal static Button IconButton(string icon, string label, Action click)
            => ActionButton(Icon(icon,19), label, click, 34, 34);
        internal static Button VersionArrow(Schedule data,ProjectVersion shown,int step,Action<ProjectVersion> select,DesktopInk ink=null)
        {
            int index=data.Versions.ToList().IndexOf(shown)+step;
            bool available=index>=0 && index<data.Versions.Count;
            var icon=Icon(step<0 ? ArrowLeft : ArrowRight,ink==null ? 18 : 16,ink?.Sub??Soft);
            var button=ActionButton(icon,step<0 ? "上个版本" : "下个版本",()=>{
                if(available) select(data.Versions[index]);
            },ink==null ? 34 : 31,ink==null ? 34 : 30);
            button.Focusable=ink==null;
            button.IsEnabled=available;
            if(!available) button.Opacity=.30;
            return button;
        }

        internal static Button TodayButton(Action returnToToday,DesktopInk ink=null)
        {
            var face=Box(Text("回到今天",12.5,"#203341",true),"#FFFFFF",4,10,4);
            face.BorderBrush=Paint("#25000000");
            face.BorderThickness=new Thickness(.7);
            var button=ActionButton(face,"回到今天",returnToToday,31,76);
            button.Focusable=ink==null;
            return button;
        }

        internal static TextBlock WorkdayPhrase(Schedule data,DateTime from,DateTime target,string accent,
            DesktopInk ink=null,string prefix="剩余")
        {
            var label=ink?.Type("",14)??Text("",13);
            label.Inlines.Add(new Run(prefix+(data.IsEstimated(from,target) ? "约" : "")));
            label.Inlines.Add(new Run(data.Workdays(from,target).ToString()){
                Foreground=Paint(accent),FontWeight=FontWeights.SemiBold
            });
            label.Inlines.Add(new Run("个工作日"));
            AutomationProperties.SetName(label,PlainText(label));
            return label;
        }
        internal static string PlainText(TextBlock block) =>
            new TextRange(block.ContentStart,block.ContentEnd).Text;
        internal static Button LabelButton(string label, Action click, string color=Soft)
        {
            var btn = ActionButton(Text(label,13,color),label,click,32);
            btn.Padding=new Thickness(10,0,10,0);
            return btn;
        }

        internal static Border PopupFrame(UIElement body)
        {
            return new Border {
                Background=Paint("#FA222B32"), BorderBrush=Paint("#38FFFFFF"), BorderThickness=new Thickness(1),
                CornerRadius=new CornerRadius(5), Child=body, Padding=new Thickness(19,14,19,13)
            };
        }
        internal static string Week(DateTime date) => "周" + "日一二三四五六"[(int)date.DayOfWeek];
        internal static string SpanText(ProjectVersion v) => v.Start.ToString("yyyy.MM.dd") + "   —   " + v.Release.ToString("yyyy.MM.dd");
        internal static string Duration(Schedule data, ProjectVersion v)
        {
            bool estimated=data.IsEstimated(v.Start,v.Release);
            return $"{v.TotalDays} 天  /  可用 {(estimated ? "约 " : "")}{data.Workdays(v.Start,v.Release)} 天";
        }
        internal static string Countdown(Schedule data, DateTime day, DateTime target)
        {
            if (target.Date == day.Date) return "今天";
            if (target < day) return "已过";
            int n=data.Workdays(day,target);
            return (data.IsEstimated(day,target) ? "约 " : "") + n + " 个工作日";
        }
        internal static string StageName(Milestone m) => m.IsStage ? StageName(m.Kind) : m.Title;
        internal static string SourceLabel(Milestone m) =>
            m.Kind==MilestoneKind.Team ? "团队" : m.Kind==MilestoneKind.Custom ? "个人" : "";
        internal static string StageName(MilestoneKind kind)
        {
            switch(kind)
            {
                case MilestoneKind.Art: return "美术截止";
                case MilestoneKind.Branch: return "切分支";
                case MilestoneKind.Preview: return "开灰度";
                case MilestoneKind.Release: return "正式上线";
                case MilestoneKind.Team: return "团队节点";
                default: return "其他节点";
            }
        }
    }
}
