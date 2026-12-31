using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Collections.Generic;
class IconMaker {
    static void Main(string[] args){
        int[] sizes={16,32,48,64,128,256};var images=new List<byte[]>();
        foreach(int size in sizes){
            using(var bmp=new Bitmap(size,size))
            using(var g=Graphics.FromImage(bmp))
            using(var fill=new SolidBrush(Color.FromArgb(120,234,195)))
            using(var path=new GraphicsPath())
            using(var stroke=new Pen(Color.FromArgb(13,39,37),6))
            using(var ms=new MemoryStream()){
                g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(size/100f,size/100f);
                path.AddArc(2,2,44,44,180,90);path.AddArc(54,2,44,44,270,90);
                path.AddArc(54,54,44,44,0,90);path.AddArc(2,54,44,44,90,90);path.CloseFigure();
                g.FillPath(fill,path);stroke.LineJoin=LineJoin.Round;
                g.DrawRectangle(stroke,20,40,60,13);g.DrawRectangle(stroke,25,53,50,25);
                g.DrawLine(stroke,50,40,50,78);g.DrawBezier(stroke,50,40,20,41,32,7,50,40);
                g.DrawBezier(stroke,50,40,80,41,68,7,50,40);
                bmp.Save(ms,ImageFormat.Png);images.Add(ms.ToArray());
            }
        }
        using(var writer=new BinaryWriter(File.Create(args[0]))){
            writer.Write((short)0);writer.Write((short)1);writer.Write((short)sizes.Length);int pos=6+16*sizes.Length;
            for(int i=0;i<sizes.Length;i++){
                writer.Write((byte)sizes[i]);writer.Write((byte)sizes[i]);writer.Write((short)0);
                writer.Write((short)1);writer.Write((short)32);writer.Write(images[i].Length);writer.Write(pos);pos+=images[i].Length;
            }
            foreach(var b in images)writer.Write(b);
        }
    }
}
