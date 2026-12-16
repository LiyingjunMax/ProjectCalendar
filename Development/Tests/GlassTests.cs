using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ProjectCalendar.Core;
using ProjectCalendar.UI;
using static ProjectCalendar.UI.Design;

namespace ProjectCalendar.Tests
{
    internal static class GlassTests
    {
        public static void Run(Schedule data)
        {
            var today=new DateTime(2027,1,8);
            foreach(double opacity in new[]{0,Preferences.DefaultGlass,1.0})
            {
                var pane=Widget.Build(data,today,new Preferences { Glass=opacity });
                var bitmap=Runner.Render(pane,"alpha-"+Math.Round(100*opacity));
                int w=bitmap.PixelWidth,h=bitmap.PixelHeight;
                byte[] pixels=new byte[w*h*4];
                bitmap.CopyPixels(pixels,w*4,0);
                int Alpha(int x,int y)=>pixels[(y*w+x)*4+3];
                int solid=0;
                for(int y=15;y<50;y++)
                    for(int x=19;x<85;x++)
                        if(Alpha(x,y)>240) solid++;
                if(solid<30 || Alpha(0,0)!=0) throw new Exception("Text or rounded corners lost");
                int background=Alpha(10,220);
                if(opacity==0 && background!=1 || opacity==1 && background!=255 ||
                    opacity==Preferences.DefaultGlass && (background<24 || background>27))
                    throw new Exception("Unexpected background alpha "+background);
                Console.WriteLine("OK  Glass tint {0:P0}, sample alpha {1}/255, opaque heading pixels {2}",opacity,background,solid);
            }

            if(new Preferences().Frosted) throw new Exception("Default must keep desktop details sharp");
            foreach(var factor in new[]{.7,.9,1,1.25,1.5})
            {
                var pane=Widget.Build(data,today,new Preferences());
                int w=(int)Math.Round(Widget.BaseWidth*factor),h=(int)Math.Round(Widget.BaseHeight*factor);
                pane.Width=w; pane.Height=h;
                var bitmap=Runner.Render(pane,"clear-"+Math.Round(100*factor));
                AssertForeground(pane,w,h);
                var pixels=new byte[w*h*4];
                bitmap.CopyPixels(pixels,w*4,0);
                int At(int x,int y)=>pixels[(y*w+x)*4+3];
                if(At(1,1)!=0 || At(w-2,1)!=0 || At(1,h-2)!=0 || At(w-2,h-2)!=0)
                    throw new Exception("An outer corner is no longer clear");
                // The header uses a slightly denser tint. In both zones the edge
                // must end after one physical pixel, with flat colour inside.
                if(At(2, h/2)>28 || At(2, (int)(35*factor))>36)
                    throw new Exception("Unexpected desktop or header opacity");
                // The version band reaches the rim, the countdown keeps its side insets.
                int versionY=(int)Math.Round(78*factor),nextY=(int)Math.Round(182*factor);
                int band=At(2,versionY),countdown=At(w/2,nextY);
                if(band!=At(w-3,versionY) || band<55 || band>85 ||
                    At(2,nextY)>28 || At(w-3,nextY)>28 || countdown<=28 || countdown>=band)
                    throw new Exception("Unexpected version or countdown fill at "+w+"px: "+band+", "+countdown);
                int straight=(int)Math.Ceiling(22*factor)+1;
                for(int y=straight;y<h-straight;y++)
                    if(At(0,y)<40 || At(w-1,y)<40 || At(1,y)!=At(2,y) || At(w-2,y)!=At(w-3,y))
                        throw new Exception("The vertical rim must be one physical pixel");
                for(int x=straight;x<w-straight;x++)
                    if(At(x,0)<40 || At(x,h-1)<40 || At(x,1)!=At(x,2) || At(x,h-2)!=At(x,h-3))
                        throw new Exception("The horizontal rim must be one physical pixel");
                Console.WriteLine("OK  Clean single-pixel rim at {0}x{1}",w,h);
            }
            // Off-screen WPF review with test gradients. Native compositor is checked separately.
            foreach(bool light in new[]{false,true})
            {
                var surface=new Grid { Width=496, Height=Widget.BaseHeight, ClipToBounds=true };
                var backdrop=new LinearGradientBrush { StartPoint=new Point(.92,0), EndPoint=new Point(.13,1) };
                string[] colors=light ? new[]{"#EACDC0","#FCF1D9","#9FC9D9","#D6EEF7"} :
                    new[]{"#101D40","#1A697D","#634D75","#181C35"};
                for(int i=0;i<colors.Length;i++) backdrop.GradientStops.Add(new GradientStop(Paint(colors[i]).Color,i/3.0));
                surface.Background=backdrop;
                var ribbon=new System.Windows.Shapes.Path {
                    Fill=new LinearGradientBrush(Paint(light ? "#99FAFAA5" : "#8821E4CE").Color,Colors.Transparent,75),
                    Data=Geometry.Parse("M-20 225 C200 500 260 2 540 110 L520 510 C330 240 180 610 -20 350 Z")
                };
                surface.Children.Add(ribbon);
                var example=Widget.Build(data,today,new Preferences { DarkText=light });
                example.Width=Math.Round(Widget.BaseWidth*.9);
                example.Height=Math.Round(Widget.BaseHeight*.9);
                example.UseLayoutRounding=true;
                surface.Children.Add(example);
                Runner.Render(surface,light ? "glass-light" : "glass-dark");
            }
        }

        private static void AssertForeground(Border pane,int w,int h)
        {
            var layers=(Grid)pane.Child;
            var textLayer=(Border)layers.Children.OfType<Viewbox>().Single().Child;
            if(!(textLayer.CacheMode is BitmapCache cache) || cache.EnableClearType ||
                TextOptions.GetTextFormattingMode(textLayer)!=TextFormattingMode.Ideal ||
                TextOptions.GetTextRenderingMode(textLayer)!=TextRenderingMode.Grayscale ||
                TextOptions.GetTextHintingMode(textLayer)!=TextHintingMode.Animated)
                throw new Exception("Desktop text lost its fractional grayscale rendering");
            var dpi=VisualTreeHelper.GetDpi(textLayer);
            var expected=Math.Min(4,2*Math.Min(w*dpi.DpiScaleX/Widget.BaseWidth,h*dpi.DpiScaleY/Widget.BaseHeight));
            if(Math.Abs(cache.RenderAtScale-expected)>.005 || layers.Children[0].CacheMode!=null)
                throw new Exception("Text resolution or independent glass outline lost at "+w+"x"+h);
        }
    }
}
