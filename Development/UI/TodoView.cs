using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using ProjectCalendar.Core;
using ProjectCalendar.Native;
using static ProjectCalendar.UI.Design;

namespace ProjectCalendar.UI
{
    internal sealed partial class DesktopPage
    {
        private const int PageSize=3;
        private WeeklyTodos todos;
        private int todoPage;
        private bool todoError,showRemaining;
        private Milestone lastCarryover,lastFuture;
        private Milestone UndoItem=>showRemaining ? lastFuture : lastCarryover;
        private Popup taskTip;
        private IReadOnlyList<Milestone> ActiveTasks=>showRemaining ? todos.Remaining : todos.Items;
        private int TodoRows { get; set; }
        private int PageCount=>Math.Max(1,(ActiveTasks.Count+PageSize-1)/PageSize);
        internal int LogicalHeight=>Widget.BaseHeight+(TodoRows==0 ? 0 : 36+TodoRows*31);

        private void PrepareTasks(WeeklyTodos weekly,DateTime day)
        {
            bool reset=weekly!=todos || today!=day || TodoRows==0;
            todos=weekly;
            // Reserve the same slots for both tabs so switching never shifts the calendar.
            TodoRows=weekly==null ? 0 : Math.Min(PageSize,Math.Max(weekly.Items.Count,weekly.Remaining.Count));
            if(reset || TodoRows==0)
            {
                todoPage=0;
                showRemaining=TodoRows>0 && weekly.Items.Count==0;
                lastCarryover=lastFuture=null;
                todoError=false;
            }
            if(TodoRows==0) return;
            if(!todos.Done(lastCarryover)) lastCarryover=null;
            if(!todos.Done(lastFuture)) lastFuture=null;
            if(ActiveTasks.Count==0 && UndoItem==null) showRemaining=weekly.Items.Count==0;
            todoPage=Math.Min(todoPage,PageCount-1);
        }

        private Button TaskTab(bool remaining)
        {
            string title=remaining ? "剩余工作节点" : "本周工作节点";
            bool active=remaining==showRemaining;
            var text=ink.Type(title,13.5,active ? ink.Main : ink.Quiet,active);
            var face=new Border {
                Child=text,BorderThickness=new Thickness(0,0,0,1.5),
                BorderBrush=Paint(active ? ink.Accent : "#00000000"),Height=27
            };
            var tab=Control(face,title,()=>{
                if(showRemaining==remaining) return;
                showRemaining=remaining;
                todoPage=0;
                todoError=false;
                Draw();
            },31);
            tab.Padding=new Thickness(0);
            tab.ToolTip=remaining ? "下周一及以后的未完成个人节点" : "本周之前未完成的个人节点排在最前面";
            return tab;
        }

        private StackPanel Tasks()
        {
            var tabs=Row(TaskTab(false),TaskTab(true).Space(14));
            var actions=Row();
            if(todoError) actions.Children.Add(ink.Type("保存失败，请重试",12,ink.Warn));
            else
            {
                var restore=UndoItem;
                if(restore!=null)
                {
                    actions.Children.Add(Control(ink.Type("撤销",12,ink.Accent),"撤销完成 "+restore.Title,
                        ()=>ToggleTask(restore),28,37).Space(0,0,5));
                }
                if(ActiveTasks.Count>0)
                {
                    var count=showRemaining ? todos.Remaining.Count+" 项未完成" : todos.DoneCount+" / "+todos.Items.Count+" 已完成";
                    actions.Children.Add(ink.Type(count,12,ink.Quiet));
                }
            }
            if(PageCount>1)
            {
                actions.Children.Add(Arrow(-1,"上一页待办",()=>TurnPage(-1)).Space(4));
                actions.Children.Add(ink.Type((todoPage+1)+"/"+PageCount,12,ink.Sub));
                actions.Children.Add(Arrow(1,"下一页待办",()=>TurnPage(1)));
            }
            var content=Column(Divider().Space(3,1,3,1),Pair(tabs,actions,33).Space(5,0,5));
            if(ActiveTasks.Count==0)
            {
                var empty=ink.Type(showRemaining ? "本周之后暂无未完成节点" : "本周暂无工作节点",13,ink.Quiet);
                empty.TextAlignment=TextAlignment.Center;
                content.Children.Add(Box(empty,"#00000000",0,0,6));
            }
            foreach(var item in ActiveTasks.Skip(todoPage*PageSize).Take(PageSize))
                content.Children.Add(TodoRow(item));
            return content;
        }

        private void ToggleTask(Milestone item)
        {
            try
            {
                todos.Toggle(item);
                if(showRemaining) lastFuture=todos.Done(item) ? item : null;
                else if(todos.IsCarryover(item)) lastCarryover=todos.Done(item) ? item : null;
                todoPage=Math.Min(todoPage,PageCount-1);
                todoError=false;
            }
            catch(Exception) { todoError=true; }
            Draw();
        }

        private void TurnPage(int offset)
        {
            todoPage=(todoPage+PageCount+offset)%PageCount;
            Draw();
        }

        private FrameworkElement TodoRow(Milestone item)
        {
            bool done=todos.Done(item);
            var check=new Border {
                Width=15,Height=15,BorderBrush=Paint(done ? ink.Rest : ink.Quiet),BorderThickness=new Thickness(1),
                CornerRadius=new CornerRadius(1.5),
                Background=Paint(done ? "#1492D8B7" : "#09000000"),
                Child=done ? Icon(CheckIcon,13,ink.Rest) : null
            };
            var toggle=Control(check,(done ? "取消完成 " : "标记完成 ")+item.Title,()=>ToggleTask(item),30,31);
            var name=ink.Type(item.Title,13.5,ink.Main);
            if(done) name.TextDecorations=TextDecorations.Strikethrough;
            bool overdue=item.Date<today && !done;
            string overdueColor=ink.Dark ? "#B61F30" : "#FF7979";
            var when=ink.Type(item.Date.ToString("MM/dd  ")+Week(item.Date),12.5,
                overdue ? overdueColor : item.Date==today ? ink.Accent : ink.Sub,overdue || item.Date==today);
            var info=Pair(name.Space(4,0,7),when,30);
            if(done) info.Opacity=.58;
            var jump=Control(info,"跳转到 "+item.Title+"  "+item.Date.ToString("yyyy年M月d日")+(overdue ? "  已逾期" : ""),()=>GoTo(item.Date),30);
            jump.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            var row=new DockPanel { Height=31 };
            row.Children.Add(toggle);
            FrameworkElement detail=new Border { Width=24 };
            if(!string.IsNullOrWhiteSpace(item.VersionName) || !string.IsNullOrWhiteSpace(item.Note))
            {
                var symbol=Icon("M12 2 A10 10 0 1 1 11.999 2 M12 7 V13 M12 17 V17.25",16,ink.Accent);
                Button more=null;
                more=Control(symbol,"查看节点详情 "+item.Title,()=>ShowTaskTip(more,item),29,24);
                more.Padding=new Thickness(0);
                more.ToolTip=null;
                more.Unloaded+=(s,e)=>{ if(taskTip?.PlacementTarget==more) CloseTaskTip(); };
                detail=more;
            }
            DockPanel.SetDock(detail,Dock.Right);
            row.Children.Add(detail);
            row.Children.Add(jump);
            return row;
        }

        private void CloseTaskTip()
        {
            if(taskTip!=null) taskTip.IsOpen=false;
            taskTip=null;
        }

        internal static Border TaskTipContent(Milestone item)
        {
            var fields=Column();
            void Field(string caption,string value)
            {
                if(string.IsNullOrWhiteSpace(value)) return;
                if(fields.Children.Count>0) fields.Children.Add(Rule().Space(0,8,0,8));
                fields.Children.Add(Text(caption,11,Aqua));
                var text=Text(value,13);
                text.TextTrimming=TextTrimming.None;
                text.TextWrapping=TextWrapping.Wrap;
                fields.Children.Add(text.Space(0,3));
            }
            Field("所属版本",item.VersionName);
            Field("备注",item.Note);
            var title=Text(item.Title,13,White,true);
            title.TextWrapping=TextWrapping.Wrap;
            title.LineHeight=19;
            title.MaxHeight=2*title.LineHeight;
            title.ToolTip=item.Title;
            var scroll=new ScrollViewer { Content=fields,MaxHeight=210,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled };
            var card=Box(Column(title,scroll.Space(0,7)),"#FA1B242B",6,12,10);
            card.Width=252;
            card.BorderBrush=Paint(Line);
            card.BorderThickness=new Thickness(1);
            return card;
        }

        private void ShowTaskTip(Button anchor,Milestone item)
        {
            bool same=taskTip?.PlacementTarget==anchor;
            CloseTaskTip();
            if(same) return;
            var card=TaskTipContent(item);
            var tip=new Popup {
                PlacementTarget=anchor,Placement=PlacementMode.Custom,
                // WPF supplies screen sizes here, including the widget's own scale.
                CustomPopupPlacementCallback=(size,button,offset)=>new[] {
                    new CustomPopupPlacement(new Point(button.Width-size.Width,-size.Height-3),PopupPrimaryAxis.Horizontal),
                    new CustomPopupPlacement(new Point(button.Width-size.Width,button.Height+3),PopupPrimaryAxis.Horizontal)
                },
                StaysOpen=false,AllowsTransparency=true,Child=card
            };
            // A non-activating desktop window can miss clicks sent to another app.
            // Watch only while visible, and never close on a drag that started inside.
            bool IsPressed()=>WindowApi.GetAsyncKeyState(1)<0 || WindowApi.GetAsyncKeyState(2)<0;
            bool pressed=IsPressed();
            var outside=new DispatcherTimer(DispatcherPriority.Input) { Interval=TimeSpan.FromMilliseconds(16) };
            outside.Tick+=(s,e)=>{
                bool down=IsPressed();
                bool started=down && !pressed;
                pressed=down;
                if(!started || !tip.IsOpen || !card.IsVisible) return;
                // The popup can detach from WPF before the last timer tick.
                var source=PresentationSource.FromVisual(card) as HwndSource;
                if(source==null || source.IsDisposed || !WindowApi.GetWindowRect(source.Handle,out var rect) ||
                    !WindowApi.GetCursorPos(out var point)) return;
                if(point.X<rect.Left || point.X>=rect.Right || point.Y<rect.Top || point.Y>=rect.Bottom)
                    tip.IsOpen=false;
            };
            tip.Opened+=(s,e)=>outside.Start();
            tip.Closed+=(s,e)=>{
                outside.Stop();
                if(taskTip==tip) taskTip=null;
            };
            tip.PreviewKeyDown+=(s,e)=>{ if(e.Key==Key.Escape) CloseTaskTip(); };
            taskTip=tip;
            tip.IsOpen=true;
        }
    }
}
