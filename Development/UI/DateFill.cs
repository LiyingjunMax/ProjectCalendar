using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using ProjectCalendar.Core;
using static ProjectCalendar.UI.Design;

namespace ProjectCalendar.UI
{
    internal static class DateFill
    {
        private static readonly Dictionary<string,string> Swatches=new Dictionary<string,string> {
            {"橙色","#EC9947"}, {"蓝色","#5090E4"}, {"青色","#2BB296"}, {"红色","#EB6367"},
            {"紫色","#9B80D1"}, {"绿色","#76B75B"}, {"粉色","#DF75A9"}, {"黄色","#EDC447"}
        };
        private static string Stage(MilestoneKind kind)
        {
            switch(kind)
            {
                case MilestoneKind.Art: return "橙色";
                case MilestoneKind.Branch: return "蓝色";
                case MilestoneKind.Preview: return "青色";
                case MilestoneKind.Release: return "红色";
                case MilestoneKind.Team: return "粉色";
                default: return "紫色";
            }
        }

        private static Color Wash(string name)
        {
            string key=Swatches.TryGetValue(name,out string hex) ? hex : name;
            Color c=Paint(key).Color;
            // Keep labels legible for arbitrary light RGB entries on bright wallpaper.
            double brightness=0.2126*c.R+0.7152*c.G+0.0722*c.B;
            c.A=(byte)Math.Min(108, 18000/Math.Max(1,brightness));
            return c;
        }

        internal static Brush Resolve(Schedule data,DateTime date)
        {
            string choice=data.Background(date);
            if(choice=="无底色") return null;
            if(choice!="") return new SolidColorBrush(Wash(choice));
            var nodes=data.On(date);
            if(nodes.Count==0) return null;
            var palette=nodes.Select(x=>Stage(x.Kind)).Distinct().Select(Wash).ToArray();
            if(palette.Length==1) return new SolidColorBrush(palette[0]);
            // Split a multi-category day into equal vertical bands. Keep each original event dot.
            var fill=new LinearGradientBrush { StartPoint=new Point(0,0.5), EndPoint=new Point(1,0.5) };
            for(int i=0;i<palette.Length;i++)
            {
                fill.GradientStops.Add(new GradientStop(palette[i],(double)i/palette.Length));
                fill.GradientStops.Add(new GradientStop(palette[i],(double)(i+1)/palette.Length));
            }
            return fill;
        }
    }
}
