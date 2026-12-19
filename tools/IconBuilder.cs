using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using Miew;
class IconBuilder {
    static void Main(){
        int[] dims={16,24,32,48,64,128,256};
        using(var file=File.Create(@"work\ui\cat.ico"))
        using(var w=new BinaryWriter(file)){
            w.Write((ushort)0);w.Write((ushort)1);w.Write((ushort)dims.Length);
            int offset=6+16*dims.Length;
            foreach(int s in dims){
                using(var image=new Bitmap(s,s))
                using(var g=Graphics.FromImage(image))
                using(var stream=new MemoryStream()){
                    g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    using(var path=Style.Round(new Rectangle(0,0,s-1,s-1),Math.Max(s/4,2)))
                    using(var brush=new SolidBrush(Style.Pine))g.FillPath(brush,path);
                    Style.Mark(g,new Rectangle(s/12,s/12,s*5/6,s*5/6));
                    image.Save(stream,ImageFormat.Png);
                    w.Write((byte)(s%256));w.Write((byte)(s%256));w.Write((ushort)0);
                    w.Write((ushort)1);w.Write((ushort)32);w.Write((int)stream.Length);w.Write(offset);
                    long here=file.Position;file.Position=offset;w.Write(stream.ToArray());
                    offset+=(int)stream.Length;file.Position=here;
                }
            }
        }
    }
}
