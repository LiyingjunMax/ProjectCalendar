using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ProjectCalendar.UI
{
    // Lay out the plate in real screen pixels. Only the content is scaled by the Viewbox.
    internal sealed class DesktopGlass : FrameworkElement
    {
        private const int HeaderHeight=61;
        internal const int VersionHeight=34;
        private readonly double opacity;
        private readonly bool darkInk;
        private readonly double corner;
        private DesktopGlass(double opacity,bool darkInk,double corner)
        {
            // Keep interactive regions addressable by the layered window even at 100% transparency.
            this.opacity=Math.Max(1.0/255,opacity);
            this.corner=corner;
            this.darkInk=darkInk;
            SnapsToDevicePixels=true;
        }

        internal static Border Make(Grid content,double tint,bool darkText,double corner,double height)
        {
            var layers=new Grid();
            layers.Children.Add(new DesktopGlass(tint,darkText,corner));
            // The glass and its one-pixel outline are outside the foreground cache.
            var foreground=new Border {
                Width=Widget.BaseWidth,Height=height,Child=content,
                Padding=new Thickness(19,15,19,8)
            };
            var shadow=new Border {
                OpacityMask=new VisualBrush(foreground) {
                    ViewboxUnits=BrushMappingMode.Absolute,
                    Viewbox=new Rect(0,0,Widget.BaseWidth,height),
                    AutoLayoutContent=false, Stretch=Stretch.Fill
                },
                Background=darkText ? Brushes.White : Brushes.Black,
                Opacity=darkText ? .48 : .60, IsHitTestVisible=false,
                Effect=new BlurEffect { Radius=2,RenderingBias=RenderingBias.Quality },
                RenderTransform=new TranslateTransform(0,.55)
            };
            layers.Children.Add(shadow);
            layers.Children.Add(new ForegroundView(foreground));
            return new Border { Child=layers };
        }

        // The display-mode glyph advances of a small layout do not scale cleanly
        // in a transparent window. Keep fractional advances and sample the live
        // foreground at twice the output resolution before compositing it.
        private sealed class ForegroundView : Viewbox
        {
            private readonly Border content;
            private readonly BitmapCache cache=new BitmapCache { EnableClearType=false };
            private readonly DispatcherTimer settle=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(110) };
            private bool initialized;

            internal ForegroundView(Border foreground)
            {
                Child=content=foreground;
                Stretch=Stretch.Uniform;
                TextOptions.SetTextFormattingMode(content,TextFormattingMode.Ideal);
                TextOptions.SetTextRenderingMode(content,TextRenderingMode.Grayscale);
                TextOptions.SetTextHintingMode(content,TextHintingMode.Animated);
                RenderOptions.SetBitmapScalingMode(content,BitmapScalingMode.HighQuality);
                content.CacheMode=cache;
                SizeChanged+=(s,e)=>RefreshScale();
                settle.Tick+=(s,e)=>ApplyScale();
                Unloaded+=(s,e)=>settle.Stop();
                Loaded+=(s,e)=>ApplyScale();
            }

            protected override void OnDpiChanged(DpiScale oldDpi,DpiScale newDpi)
            {
                base.OnDpiChanged(oldDpi,newDpi);
                RefreshScale();
            }

            private void RefreshScale()
            {
                if(!initialized || !IsLoaded) { ApplyScale(); return; }
                // Reuse the last texture during a drag instead of allocating one per frame.
                settle.Stop();
                settle.Start();
            }

            private void ApplyScale()
            {
                settle.Stop();
                if(ActualWidth<=0 || ActualHeight<=0) return;
                var dpi=VisualTreeHelper.GetDpi(this);
                double zoom=Math.Min(ActualWidth*dpi.DpiScaleX/content.Width,ActualHeight*dpi.DpiScaleY/content.Height);
                // Bound the memory cost on high-DPI displays and tall task lists.
                cache.RenderAtScale=Math.Min(4,2*zoom);
                initialized=true;
            }
        }

        // Coverage of the circular edge in a single physical pixel. The two counts
        // partition the pixel into clear, rim and interior, avoiding a double seam.
        private static void Corner(int x,int y,double radius,double stroke,out int inner,out int rim)
        {
            inner=rim=0;
            double outside=radius*radius,inside=(radius-stroke)*(radius-stroke);
            for(int sy=0;sy<8;sy++) {
                double dy=Math.Max(0,radius-y-(sy+.5)/8);
                for(int sx=0;sx<8;sx++) {
                    double dx=Math.Max(0,radius-x-(sx+.5)/8);
                    double distance=dx*dx+dy*dy;
                    if(distance<inside) inner++;
                    else if(distance<outside) rim++;
                }
            }
        }

        // The same frozen surface can survive a workbook refresh or a date change.
        private static BitmapSource cached;
        private static bool cachedDark;
        private static double cachedOpacity,cachedDpi,cachedCorner;
        private static BitmapSource Plate(int w,int h,double scale,double tint,bool dark,double corner)
        {
            if(cached!=null && cached.PixelWidth==w && cached.PixelHeight==h &&
                cachedOpacity==tint && cachedDark==dark && cachedDpi==scale && cachedCorner==corner) return cached;

            double radius=Math.Min(corner*w/Widget.BaseWidth,Math.Min(w,h)*.5);
            double stroke=Math.Min(radius,RimWidth(scale));
            var color=dark ? Color.FromRgb(249,249,246) : Color.FromRgb(18,23,26);
            var pixels=new uint[w*h];
            var center=Pack(color,tint,0);
            // Tint the heading within the same transparent sheet.
            double headerTint=tint+.42*tint*(1-tint);
            int titleHeight=RowEdge(HeaderHeight,w);
            var header=Pack(color,headerTint,0);
            int span=(int)Math.Ceiling(radius);
            for(int y=0;y<h;y++)
            {
                int dy=Math.Min(y,h-1-y);
                uint row=y<titleHeight ? header : center;
                double density=y<titleHeight ? headerTint : tint;
                for(int x=0;x<w;x++)
                {
                    int dx=Math.Min(x,w-1-x);
                    int inner,rim;
                    if(dx<span && dy<span) Corner(dx,dy,radius,stroke,out inner,out rim);
                    else if(dx<stroke || dy<stroke) { inner=0; rim=64; }
                    else { pixels[y*w+x]=row; continue; }
                    if(inner+rim==0) continue;
                    pixels[y*w+x]=Pack(color,inner*density/64,rim*.17/64);
                }
            }
            var image=BitmapSource.Create(w,h,96,96,PixelFormats.Pbgra32,null,pixels,w*4);
            image.Freeze();
            cachedOpacity=tint; cachedDark=dark; cachedDpi=scale; cachedCorner=corner;
            return cached=image;
        }

        private static uint Pack(Color color,double fill,double edge)
        {
            uint a=(uint)Math.Round(255*(fill+edge));
            uint r=(uint)Math.Round(color.R*fill+247*edge);
            uint g=(uint)Math.Round(color.G*fill+252*edge);
            uint b=(uint)Math.Round(color.B*fill+255*edge);
            return a<<24 | r<<16 | g<<8 | b;
        }

        protected override void OnDpiChanged(DpiScale oldDpi,DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi,newDpi);
            InvalidateVisual();
        }
        private static double RimWidth(double dpi) => Math.Max(1,Math.Round(dpi*.8));
        private static int RowEdge(int y,int width) => (int)Math.Round(y*(double)width/Widget.BaseWidth);

        protected override void OnRender(DrawingContext dc)
        {
            var dpi=VisualTreeHelper.GetDpi(this);
            int w=(int)Math.Round(ActualWidth*dpi.DpiScaleX);
            int h=(int)Math.Round(ActualHeight*dpi.DpiScaleY);
            if(w<2 || h<2) return;
            var image=Plate(w,h,dpi.DpiScaleX,opacity,darkInk,corner);
            dc.DrawImage(image,new Rect(0,0,w/dpi.DpiScaleX,h/dpi.DpiScaleY));

            // Draw the full-width band outside the text shadow, up to the physical rim.
            double edge=RimWidth(dpi.DpiScaleX);
            int top=RowEdge(HeaderHeight,w), bottom=RowEdge(HeaderHeight+VersionHeight,w);
            if(w>2*edge && bottom<h)
                dc.DrawRectangle(Design.Paint(darkInk ? "#10000000" : "#33000000"),null,
                    new Rect(edge/dpi.DpiScaleX,top/dpi.DpiScaleY,(w-2*edge)/dpi.DpiScaleX,(bottom-top)/dpi.DpiScaleY));
        }
    }

    internal sealed class DesktopInk
    {
        internal readonly string Main,Sub,Quiet,Accent,Spill,Rule,Warn,Work,Rest,Today,TodayText,Festival,TodayFestival;
        internal readonly bool Song,Mono,Dark;
        internal readonly FontFamily Face;
        internal bool Clear => !Song && !Mono;
        internal int Corner => Song ? 9 : Mono ? 4 : 10;
        internal static string Title(CalendarStyle style) => style==CalendarStyle.Song ? "宋韵" :
            style==CalendarStyle.Mono ? "等宽" : "清透";

        internal DesktopInk(bool dark,CalendarStyle style=CalendarStyle.Clear)
        {
            Song=style==CalendarStyle.Song;
            Mono=style==CalendarStyle.Mono;
            Dark=dark;
            Face=Clear ? Design.UiFont : new FontFamily(Song ? "Georgia, STKaiti, KaiTi, SimSun" :
                "Consolas, Microsoft YaHei UI");
            Main=dark ? "#1F282E" : Song ? "#FFF6DD" : "#F8F9F9";
            Sub=dark ? "#303C42" : Song ? "#FFF0D2" : "#E0E5E7";
            Quiet=dark ? "#414E53" : Song ? "#F0DEBE" : "#C9D1D4";
            Spill=dark ? "#A436454D" : Song ? "#BBF4E4C7" : "#A7D8E0E2";
            Rule=dark ? "#421A333C" : Song ? "#88F8DDAB" : "#3DFFFFFF";
            Accent=Song ? (dark ? "#962F20" : "#FFDB9D") :
                Mono ? (dark ? "#355405" : "#DBFF87") : (dark ? "#07556B" : Design.Aqua);
            Work=dark ? "#9B4B1C" : Song ? "#EFA46E" : "#EDB784";
            Rest=dark ? "#066048" : Song ? "#8DD6BA" : "#92D8B7";
            Warn=dark ? "#8E2300" : "#FFCE90";
            Today=Song ? "#BD4534" : Mono ? "#D0F775" : dark ? "#255B80" : "#BDDEF1";
            bool darkTodayFill=Song || (dark && !Mono);
            TodayText=darkTodayFill ? "#FFFFFF" : "#142733";
            Festival=dark ? Design.FestivalOchre : Design.FestivalGold;
            TodayFestival=Song ? "#FFF0B5" : darkTodayFill ? Design.FestivalGold : Design.FestivalOchre;
        }
        internal TextBlock Type(string value,double size,string color=null,bool bold=false)
        {
            var t=Design.Text(value,size+(Song ? 1 : 0),color??Main,bold);
            t.FontFamily=Face;
            return t;
        }
        internal string DotColor(Core.MilestoneKind kind)
        {
            if(!Dark) return Design.Tint(kind);
            switch (kind)
            {
                case Core.MilestoneKind.Art: return "#AE5300";
                case Core.MilestoneKind.Branch: return "#0757AF";
                case Core.MilestoneKind.Preview: return "#00674F";
                case Core.MilestoneKind.Release: return "#B61F30";
                case Core.MilestoneKind.Team: return "#972853";
                default: return "#672B96";
            }
        }
    }
}
