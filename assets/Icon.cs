using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
class IconMaker {
    static void Main(){
        using(var file=File.Create("dist/counter.ico"))
        using(var output=new BinaryWriter(file)){
            output.Write((short)0);output.Write((short)1);output.Write((short)5);
            int offset=86;
            foreach(int size in new[]{16,32,48,64,256}){
                using(var bitmap=new Bitmap(size,size))
                using(var draw=Graphics.FromImage(bitmap))
                using(var data=new MemoryStream()){
                    draw.SmoothingMode=SmoothingMode.AntiAlias;
                    draw.ScaleTransform(size/64f,size/64f);
                    var path=new GraphicsPath();
                    for(int i=0;i<4;i++)path.AddArc((i==0||i==3)?2:32,i<2?2:32,30,30,180+i*90,90);
                    path.CloseFigure();
                    draw.FillPath(new SolidBrush(Color.FromArgb(26,85,69)),path);
                    var pen=new Pen(Color.White,5){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
                    draw.DrawLines(pen,new Point[]{new Point(17,19),new Point(32,27),new Point(47,19)});
                    pen.Color=Color.FromArgb(137,238,190);draw.DrawLine(pen,20,33,44,33);
                    pen.Color=Color.White;draw.DrawLines(pen,new Point[]{new Point(17,47),new Point(32,39),new Point(47,47)});
                    bitmap.Save(data,ImageFormat.Png);
                    output.Write((byte)size);output.Write((byte)size);output.Write((short)0);
                    output.Write((short)1);output.Write((short)32);output.Write((int)data.Length);output.Write(offset);
                    var pos=file.Position;file.Position=offset;output.Write(data.ToArray());offset=(int)file.Position;file.Position=pos;
                }
            }
        }
    }
}
