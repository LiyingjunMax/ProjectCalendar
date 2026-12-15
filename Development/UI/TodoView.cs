using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using ProjectCalendar.Core;
using static ProjectCalendar.UI.Design;

namespace ProjectCalendar.UI
{
    internal sealed partial class DesktopPage
    {
        private const int PageSize=3;
        private WeeklyTodos todos;
        private int todoPage;
        private bool todoError;
        private int TodoRows=>Math.Min(PageSize,todos?.Items.Count??0);
        private int PageCount=>((todos?.Items.Count??0)+PageSize-1)/PageSize;
        internal int LogicalHeight=>Widget.BaseHeight+(TodoRows==0 ? 0 : 36+TodoRows*31);

        private StackPanel Tasks()
        {
            var actions=Row(ink.Type(todos.DoneCount+" / "+todos.Items.Count+" 已完成",12,ink.Quiet));
            if(PageCount>1)
            {
                actions.Children.Add(Arrow(-1,"上一页待办",()=>TurnPage(-1)).Space(8));
                actions.Children.Add(ink.Type((todoPage+1)+"/"+PageCount,12,ink.Sub));
                actions.Children.Add(Arrow(1,"下一页待办",()=>TurnPage(1)));
            }
            var title=todoError ? ink.Type("未保存，请重新勾选",14,ink.Warn,true) : ink.Type("本周工作节点",15,ink.Main,!ink.Clear);
            var content=Column(Divider().Space(3,1,3,1),Pair(title,actions,33).Space(5,0,5));
            foreach(var item in todos.Items.Skip(todoPage*PageSize).Take(PageSize))
                content.Children.Add(TodoRow(item));
            return content;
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
            var toggle=Control(check,(done ? "取消完成 " : "标记完成 ")+item.Title,()=>{
                try { todos.Toggle(item); todoError=false; }
                catch(Exception) { todoError=true; }
                Draw();
            },30,31);
            var name=ink.Type(item.Title,13.5,ink.Main);
            if(done) name.TextDecorations=TextDecorations.Strikethrough;
            var when=ink.Type(item.Date.ToString("MM/dd  ")+Week(item.Date),12.5,
                item.Date==today ? ink.Accent : item.Date<today && !done ? ink.Warn : ink.Sub,item.Date==today);
            var info=Pair(name.Space(4,0,10),when.Space(0,0,5),30);
            if(done) info.Opacity=.58;
            var detail=string.Join("  ·  ",new[]{item.VersionName,item.Owner,item.Note}.Where(x=>!string.IsNullOrWhiteSpace(x)));
            var jump=Control(info,"跳转到 "+item.Title+"  "+item.Date.ToString("M月d日")+(detail=="" ? "" : "\n"+detail),
                ()=>GoTo(item.Date),30);
            jump.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            var row=new DockPanel { Height=31 };
            row.Children.Add(toggle);
            row.Children.Add(jump);
            return row;
        }
    }
}
