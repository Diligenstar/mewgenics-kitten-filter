using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Miew {
internal static class Style {
    public static readonly Color Pine=Color.FromArgb(23,62,61), Teal=Color.FromArgb(16,109,91),
        Base=Color.FromArgb(243,246,244), Ink=Color.FromArgb(30,53,52),
        Muted=Color.FromArgb(82,104,104), Line=Color.FromArgb(217,227,224),
        Mint=Color.FromArgb(220,242,232), Amber=Color.FromArgb(255,209,129),
        Rust=Color.FromArgb(167,69,32), Paper=Color.White;
    public static float Scale=1;
    public static int U(int x){return (int)Math.Round(x*Scale);}
    public static Font FontOf(float size,bool bold=false){
        return new Font("Microsoft YaHei UI",size*Scale,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
    }
    public static GraphicsPath Round(Rectangle rect,int r){
        int d=Math.Max(2,Math.Min(2*r,Math.Min(rect.Width,rect.Height)));
        var path=new GraphicsPath();
        path.AddArc(rect.X,rect.Y,d,d,180,90);path.AddArc(rect.Right-d,rect.Y,d,d,270,90);
        path.AddArc(rect.Right-d,rect.Bottom-d,d,d,0,90);path.AddArc(rect.X,rect.Bottom-d,d,d,90,90);path.CloseFigure();
        return path;
    }
    public static void Mark(Graphics g,Rectangle box) {
        var saved=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TranslateTransform(box.X,box.Y);
        g.ScaleTransform(box.Width/64f,box.Height/64f);
        using(var face=new GraphicsPath())
        using(var fill=new SolidBrush(Amber))
        using(var dark=new SolidBrush(Pine))
        using(var pen=new Pen(Pine,2.7f)){
            pen.StartCap=pen.EndCap=LineCap.Round;
            face.AddBezier(7,25,7,19,6,5,10,6);
            face.AddLine(10,6,24,15);face.AddBezier(24,15,29,14,35,14,40,15);
            face.AddLine(40,15,54,6);face.AddBezier(54,6,58,5,57,19,57,25);
            face.AddBezier(57,25,68,51,49,58,32,58);
            face.AddBezier(32,58,15,58,-4,51,7,25);
            g.FillPath(fill,face);
            g.FillEllipse(dark,17,29,5,7);g.FillEllipse(dark,42,29,5,7);
            g.FillPolygon(dark,new[]{new Point(28,37),new Point(36,37),new Point(32,42)});
            g.DrawBezier(pen,32,41,31,46,27,47,24,44);g.DrawBezier(pen,32,41,33,46,37,47,40,44);
            g.DrawLine(pen,26,15,28,21);g.DrawLine(pen,34,15,34,21);
        }
        g.Restore(saved);
    }
}
internal class Surface : Panel {
    public Surface(){DoubleBuffered=true;ResizeRedraw=true;}
}
internal class ActionButton : Button {
    internal bool Primary,Highlight;
    bool over;
    public ActionButton() {
        SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;Cursor=Cursors.Hand;
        Font=Style.FontOf(14,true);UseVisualStyleBackColor=false;
    }
    protected override void OnMouseEnter(EventArgs e){over=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){over=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        g.Clear(Parent.BackColor);
        Color back=Highlight?Style.Amber:Primary?Style.Teal:Color.White;
        Color fore=Primary&&!Highlight?Color.White:Style.Pine;
        if(over&&Enabled)back=ControlPaint.Light(back,0.12f);
        if(!Enabled){back=Color.FromArgb(231,236,234);fore=Color.FromArgb(130,147,142);}
        var box=new Rectangle(1,1,Width-3,Height-3);
        using(var path=Style.Round(box,Style.U(8)))
        using(var brush=new SolidBrush(back))
        using(var line=new Pen(Primary||Highlight?back:Color.FromArgb(195,210,205))){
            g.FillPath(brush,path);g.DrawPath(line,path);
            if(Focused && ShowFocusCues)g.DrawRectangle(Pens.DarkOrange,4,4,Width-9,Height-9);
        }
        TextRenderer.DrawText(g,Text,Font,ClientRectangle,fore,
            TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine);
    }
}
internal sealed class Metric : Button {
    internal int Count;internal bool Active;
    internal Color Accent=Style.Teal;
    bool over;
    readonly Font value=Style.FontOf(25,true);
    public Metric(){
        SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        Font=Style.FontOf(14,true);FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;Cursor=Cursors.Hand;
    }
    protected override void Dispose(bool disposing){if(disposing)value.Dispose();base.Dispose(disposing);}
    protected override void OnMouseEnter(EventArgs e){over=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){over=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnPaint(PaintEventArgs e) {
        var g=e.Graphics;g.Clear(Parent.BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
        var box=new Rectangle(1,1,Width-3,Height-3);
        using(var path=Style.Round(box,Style.U(9)))
        using(var brush=new SolidBrush(Active?Style.Pine:over?Style.Mint:Color.White))
        using(var edge=new Pen(Active?Style.Pine:Style.Line)) {
            g.FillPath(brush,path);g.DrawPath(edge,path);
        }
        TextFormatFlags fmt=TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding;
        int pad=Style.U(14);
        var area=new Rectangle(pad,0,Width-pad*2,Height);
        TextRenderer.DrawText(g,Text,Font,area,Active?Color.White:Style.Muted,fmt|TextFormatFlags.Left);
        TextRenderer.DrawText(g,Count.ToString(),value,area,Active?Style.Amber:Accent,fmt|TextFormatFlags.Right);
        if(Focused&&ShowFocusCues)g.DrawRectangle(Pens.DarkOrange,4,4,Width-9,Height-9);
    }
}
internal sealed class CatGrid : DataGridView {
    public CatGrid(){
        DoubleBuffered=true;
        BorderStyle=BorderStyle.None;BackgroundColor=Color.White;
        ReadOnly=true;MultiSelect=false;AllowUserToAddRows=false;AllowUserToDeleteRows=false;AllowUserToResizeRows=false;
        RowHeadersVisible=false;SelectionMode=DataGridViewSelectionMode.FullRowSelect;
        AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
        EnableHeadersVisualStyles=false;ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        ColumnHeadersHeight=Style.U(39);RowTemplate.Height=Style.U(42);
        CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;
        GridColor=Color.FromArgb(232,238,235);ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None;
        DefaultCellStyle.Font=Style.FontOf(14);
        DefaultCellStyle.BackColor=Color.White;DefaultCellStyle.ForeColor=Style.Ink;
        DefaultCellStyle.SelectionBackColor=Style.Mint;DefaultCellStyle.SelectionForeColor=Style.Pine;
        DefaultCellStyle.Padding=new Padding(Style.U(9),0,Style.U(4),0);
        AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(249,251,250);
        ColumnHeadersDefaultCellStyle=new DataGridViewCellStyle{
            Font=Style.FontOf(13,true),ForeColor=Style.Muted,BackColor=Color.FromArgb(229,237,233),
            SelectionForeColor=Style.Muted, SelectionBackColor=Color.FromArgb(229,237,233),
            Padding=new Padding(Style.U(9),0,0,0),Alignment=DataGridViewContentAlignment.MiddleLeft};
        string[] headers={"猫咪","编号","年龄","所在位置","先天缺陷","疾病","筛选结果"};
        int[] weights={18,9,10,14,16,19,14};
        for(int i=0;i<headers.Length;i++){
            var col=new DataGridViewTextBoxColumn{HeaderText=headers[i],Name="col"+i,FillWeight=weights[i],SortMode=DataGridViewColumnSortMode.Programmatic};
            Columns.Add(col);
        }
        Columns[0].DefaultCellStyle.Font=Style.FontOf(14,true);
        Columns[1].DefaultCellStyle.ForeColor=Style.Muted;
        Columns[6].DefaultCellStyle.Font=Style.FontOf(13,true);
    }
}
}
