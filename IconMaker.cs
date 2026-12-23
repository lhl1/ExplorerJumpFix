using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Collections.Generic;

internal static class IconMaker
{
    static GraphicsPath Round(float x, float y, float w, float h, float r)
    {
        var p=new GraphicsPath();
        p.AddArc(x,y,r,r,180,90);
        p.AddArc(x+w-r,y,r,r,270,90);
        p.AddArc(x+w-r,y+h-r,r,r,0,90);
        p.AddArc(x,y+h-r,r,r,90,90);
        p.CloseFigure();
        return p;
    }
    static byte[] Render(int size)
    {
        using(var bmp=new Bitmap(size,size,PixelFormat.Format32bppArgb))
        using(var g=Graphics.FromImage(bmp))
        using(var mem=new MemoryStream())
        {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.ScaleTransform(size/64f,size/64f);
            using(var back=Round(1,10,28,22,8))
            using(var whole=Round(1,16,59,38,9))
            using(var face=Round(1,22,60,32,8))
            using(var amber=new SolidBrush(Color.FromArgb(239,155,21)))
            using(var yellow=new LinearGradientBrush(new Point(0,22),new Point(0,56),
                Color.FromArgb(255,219,99),Color.FromArgb(255,190,44)))
            using(var blue=new SolidBrush(Color.FromArgb(14,91,205)))
            using(var pen=new Pen(Color.White,4.4f))
            {
                g.FillPath(amber,back);
                g.FillPath(amber,whole);
                g.FillPath(yellow,face);
                g.FillEllipse(blue,29,27,35,35);
                pen.LineJoin=LineJoin.Round;
                pen.StartCap=LineCap.Round;
                pen.EndCap=LineCap.Round;
                g.DrawLines(pen,new Point[]{ new Point(38,44),new Point(44,50),new Point(55,39) });
            }
            bmp.Save(mem,ImageFormat.Png);
            return mem.ToArray();
        }
    }
    public static void Main()
    {
        File.WriteAllBytes("out/badge.png",Render(128));
        int[] sizes={16,20,24,32,40,48,64,96,128,256};
        using(var b=new BinaryWriter(File.Create("folder.ico")))
        {
            var images=new List<byte[]>();
            b.Write((ushort)0); b.Write((ushort)1); b.Write((ushort)sizes.Length);
            int offset=6+sizes.Length*16;
            foreach(int n in sizes)
            {
                var image=Render(n);
                images.Add(image);
                b.Write((byte)(n%256)); b.Write((byte)(n%256)); b.Write((ushort)0);
                b.Write((ushort)1); b.Write((ushort)32); b.Write(image.Length); b.Write(offset);
                offset+=image.Length;
            }
            foreach(var bytes in images) b.Write(bytes);
        }
    }
}
