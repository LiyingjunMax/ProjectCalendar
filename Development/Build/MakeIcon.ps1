# Draw a multiresolution Windows application + notification area icon.
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @"
using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
public static class CalendarIcon {
    static void Round(Graphics g, string color, float x, float y, float w, float h, float r) {
        using(var path = new GraphicsPath()) {
            var d = r * 2;
            path.AddArc(x,y,d,d,180,90); path.AddArc(x+w-d,y,d,d,270,90);
            path.AddArc(x+w-d,y+h-d,d,d,0,90); path.AddArc(x,y+h-d,d,d,90,90);
            path.CloseFigure();
            using(var b = new SolidBrush(ColorTranslator.FromHtml(color))) g.FillPath(b,path);
        }
    }
    static byte[] Draw(int size) {
        using(var b=new Bitmap(size,size,PixelFormat.Format32bppArgb))
        using(var g=Graphics.FromImage(b))
        using(var stream=new MemoryStream()) {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.ScaleTransform(size/64f,size/64f);
            Round(g,"#67E7D0",2,7,60,55,13);
            Round(g,"#102630",6,22,52,36,9);
            Round(g,"#E9FFFC",15,1,7,14,3);
            Round(g,"#E9FFFC",42,1,7,14,3);
            Round(g,"#6AE7D1",13,29,10,9,2);
            Round(g,"#F0FBFD",27,29,10,9,2);
            Round(g,"#F0FBFD",41,29,10,9,2);
            Round(g,"#F0FBFD",13,43,10,9,2);
            Round(g,"#F0FBFD",27,43,10,9,2);
            Round(g,"#FFB96D",41,43,10,9,4);
            b.Save(stream,ImageFormat.Png);
            return stream.ToArray();
        }
    }
    public static void Make(string path) {
        int[] sizes={16,20,24,32,40,48,64,128,256};
        using(var w=new BinaryWriter(File.Create(path))) {
            w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
            int offset=6+16*sizes.Length;
            var pixels=Array.ConvertAll(sizes, Draw);
            for(int i=0;i<sizes.Length;i++) {
                w.Write((byte)sizes[i]); w.Write((byte)sizes[i]); w.Write((short)0);
                w.Write((short)1); w.Write((short)32);
                w.Write(pixels[i].Length); w.Write(offset); offset+=pixels[i].Length;
            }
            foreach(var data in pixels) w.Write(data);
        }
    }
}
"@ -ReferencedAssemblies 'System.Drawing.dll'
[CalendarIcon]::Make([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\Assets\Calendar.ico')))
