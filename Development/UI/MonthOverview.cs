using System;
using System.Windows;
using System.Windows.Controls;
using ProjectCalendar.Core;
using static ProjectCalendar.UI.Design;

namespace ProjectCalendar.UI
{
    internal static partial class MonthView
    {
        private enum Layout { Full, Narrow, Wide, Mini }

        // Two narrow columns leave little room for lunar labels at a small zoom.
        internal static bool StackPair(double scale) => scale<.9;

        private static int WeeksIn(DateTime month) => ((month.AddMonths(1)-GridStart(month)).Days+6)/7;

        internal static FrameworkElement Overview(Schedule data,DateTime first,int count,DateTime today,
            DateTime selected,Action<DateTime> select,DesktopInk ink,double scale)
        {
            bool pair=count==2, stack=pair && StackPair(scale);
            var area=new Grid { Height=DesktopRowsHeight+25 };
            area.ColumnDefinitions.Add(new ColumnDefinition());
            area.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(12) });
            area.ColumnDefinitions.Add(new ColumnDefinition());
            area.RowDefinitions.Add(new RowDefinition());
            area.RowDefinitions.Add(new RowDefinition { Height=new GridLength(7) });
            area.RowDefinitions.Add(new RowDefinition());
            if(!stack)
            {
                var rule=new Border { Width=1,Background=Paint(ink.Rule) };
                Grid.SetColumn(rule,1);
                Grid.SetRow(rule,count==3 ? 2 : 0);
                Grid.SetRowSpan(rule,count==3 ? 1 : 3);
                area.Children.Add(rule);
            }
            if(!pair || stack)
            {
                var rule=new Border { Height=1,Background=Paint(ink.Rule) };
                Grid.SetRow(rule,1);
                Grid.SetColumnSpan(rule,3);
                area.Children.Add(rule);
            }

            for(int i=0;i<count;i++)
            {
                var month=first.AddMonths(i);
                bool wide=stack || (count==3 && i==0);
                bool tall=pair && !stack;
                var layout=tall ? Layout.Narrow : wide ? Layout.Wide : Layout.Mini;
                var title=ink.Type(month.ToString("M 月"),tall ? 15 : 13,
                    MonthOf(today)==month ? ink.Accent : ink.Main,true);
                title.TextAlignment=TextAlignment.Center;
                title.Height=tall ? 24 : 21;
                int index=count==3 ? i+1 : i;
                // Side-by-side months use the same week height. Allocate a sixth
                // row only when a date would otherwise fall off the last line.
                int weeks=WeeksIn(month);
                if(!wide) weeks=Math.Max(weeks,WeeksIn(month.AddMonths(index%2==0 ? 1 : -1)));
                var panel=Column(title,BuildMonth(data,month,today,selected,select,ink,layout,weeks));
                Grid.SetColumn(panel,wide ? 0 : index%2*2);
                Grid.SetRow(panel,stack ? i*2 : index/2*2);
                if(wide) Grid.SetColumnSpan(panel,3);
                if(tall) Grid.SetRowSpan(panel,3);
                area.Children.Add(panel);
            }
            return area;
        }

        // At half height the number and any holiday label share a line.
        // All layouts retain the full date and agenda in the day button tooltip.
        private static void CompactFace(Grid cell,FrameworkElement bar,TextBlock digits,TextBlock lunar,
            bool wide,FrameworkElement marks)
        {
            var rows=new Grid { Width=wide ? 49 : 22,VerticalAlignment=VerticalAlignment.Center };
            Band(rows,bar,2);
            // Leave two DIPs inside each edge of the fill, even in a six-week month.
            int textHeight=cell.Height>22 ? 15 : 12;
            if(wide)
            {
                digits.Width=17;
                digits.TextAlignment=TextAlignment.Center;
                lunar.TextAlignment=TextAlignment.Center;
                var label=new Viewbox { Width=29,Height=textHeight,StretchDirection=StretchDirection.DownOnly,Child=lunar };
                var line=Row(digits,label.Space(2));
                line.HorizontalAlignment=HorizontalAlignment.Center;
                Band(rows,line,textHeight);
            }
            else Band(rows,digits,textHeight);
            Band(rows,marks??new Border(),3);
            cell.Children.Add(rows);
        }
    }
}
