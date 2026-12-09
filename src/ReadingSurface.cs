using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class ReadingSurface : Control {
    const int Gap=12;
    readonly VScrollBar bar=new VScrollBar {Dock=DockStyle.Right,TabStop=false};
    readonly Dictionary<int,Bitmap> cache=new Dictionary<int,Bitmap>();
    readonly Dictionary<int,string> errors=new Dictionary<int,string>();
    Book book;
    int pageWidth,pageHeight;
    bool rendering,arranging;
    double wheelRemainder;
    internal event Action<EntryLink> LinkClicked;
    internal event Action PositionChanged;
    internal int FirstPage {get {return PageAt(Offset);}}
    internal int LastPage {get {return PageAt(Offset+ClientSize.Height-1);}}
    internal int Offset {get {return bar.Value;}}
    internal int MaximumOffset {get {return Math.Max(0,bar.Maximum-bar.LargeChange+1);}}
    int Stride {get {return pageHeight+Gap;}}
    internal ReadingSurface() {
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);
        Dock=DockStyle.Fill;TabStop=true;BackColor=Color.FromArgb(230,237,235);
        Controls.Add(bar);
        bar.ValueChanged+=delegate{if(!arranging) ViewChanged();};
    }
    internal void Attach(Book value) {book=value;ArrangePages();}
    int PageAt(int documentY) {
        if(book==null)return 0;
        return Math.Min(book.Pages-1,Math.Max(0,(documentY-Gap)/Stride));
    }
    internal Rectangle BoundsOf(int page) {
        int left=(ClientSize.Width-bar.Width-pageWidth)/2;
        return new Rectangle(left,Gap+Stride*page-Offset,pageWidth,pageHeight);
    }
    protected override void OnSizeChanged(EventArgs e) {base.OnSizeChanged(e);if(book!=null)ArrangePages();}
    void ArrangePages() {
        if(ClientSize.Height<=0||ClientSize.Width<=0)return;
        double anchor=pageWidth>0 ? Math.Max(0,Offset-Gap)/(double)Stride : 0;
        bool atStart=Offset==0;
        pageWidth=Math.Max(100,Math.Min(1320,ClientSize.Width-bar.Width-2*Gap));
        pageHeight=(int)Math.Round(pageWidth*Book.PageHeight/Book.PageWidth);
        int total=Stride*book.Pages+Gap;
        arranging=true;
        try {
            bar.Maximum=Math.Max(0,total-1);
            bar.LargeChange=Math.Max(1,ClientSize.Height);
            bar.SmallChange=Math.Max(16,Font.Height);
            bar.Value=atStart?0:Math.Min(MaximumOffset,Gap+(int)Math.Round(anchor*Stride));
        } finally {arranging=false;}
        errors.Clear();
        ViewChanged();
    }
    void ViewChanged() {
        if(book==null||IsDisposed)return;
        int first=FirstPage,last=LastPage;
        foreach(int i in cache.Keys.Where(p=>p<first-2||p>last+2).ToArray()) {
            cache[i].Dispose();cache.Remove(i);
        }
        foreach(int i in errors.Keys.Where(p=>p<first-2||p>last+2).ToArray()) errors.Remove(i);
        Invalidate();
        if(PositionChanged!=null) PositionChanged();
        FillVisiblePages();
    }
    IEnumerable<int> InRenderOrder() {
        int first=FirstPage,last=LastPage;
        for(int i=first;i<=last;i++)yield return i;
        for(int d=1;d<=2;d++) {
            if(last+d<book.Pages)yield return last+d;
            if(first>=d)yield return first-d;
        }
    }
    async void FillVisiblePages() {
        if(rendering||pageWidth<=0||IsDisposed)return;
        rendering=true;
        try {
            while(!IsDisposed) {
                int page=-1;
                foreach(int i in InRenderOrder()) {
                    if(!errors.ContainsKey(i)&&(!cache.ContainsKey(i)||cache[i].Width!=pageWidth)) {page=i;break;}
                }
                if(page<0)break;
                int width=pageWidth;
                Bitmap image;
                try {image=await book.Render(page,width);}
                catch(Exception e) {
                    if(!IsDisposed&&width==pageWidth) {errors[page]=e.Message;Invalidate(BoundsOf(page));}
                    continue;
                }
                if(IsDisposed||width!=pageWidth||page<FirstPage-2||page>LastPage+2) {image.Dispose();continue;}
                Bitmap old;
                if(cache.TryGetValue(page,out old))old.Dispose();
                cache[page]=image;Invalidate(BoundsOf(page));
            }
        } finally {rendering=false;}
    }
    internal bool IsRendered(int page) {
        Bitmap image;
        return cache.TryGetValue(page,out image)&&image.Width==pageWidth;
    }
    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);
        if(book==null||pageWidth<=0)return;
        for(int i=FirstPage;i<=LastPage;i++) {
            var bounds=BoundsOf(i);
            if(!bounds.IntersectsWith(e.ClipRectangle))continue;
            e.Graphics.FillRectangle(Brushes.White,bounds);
            Bitmap image;
            if(cache.TryGetValue(i,out image)) {
                if(image.Width==bounds.Width && image.Height==bounds.Height)
                    e.Graphics.DrawImageUnscaled(image,bounds.Location);
                else e.Graphics.DrawImage(image,bounds);
            } else {
                string reason;
                bool failed=errors.TryGetValue(i,out reason);
                var visible=Rectangle.Intersect(ClientRectangle,bounds);
                TextRenderer.DrawText(e.Graphics,failed?"本页未能显示："+reason:"正在载入…",Font,visible,SystemColors.GrayText,
                    TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.WordBreak);
            }
        }
    }
    internal void SetOffset(int y) {bar.Value=Math.Min(MaximumOffset,Math.Max(0,y));}
    internal void ScrollWheel(int delta) {
        if(book==null)return;
        int lines=SystemInformation.MouseWheelScrollLines;
        int step=lines<0?Math.Max(1,ClientSize.Height-Font.Height):lines*Math.Max(16,Font.Height);
        double movement=wheelRemainder-(double)delta*step/120;
        int pixels=(int)movement;
        wheelRemainder=movement-pixels;
        SetOffset(Offset+pixels);
    }
    protected override void OnMouseWheel(MouseEventArgs e) {ScrollWheel(e.Delta);base.OnMouseWheel(e);}
    internal bool ScrollKey(Keys key) {
        if(book==null)return false;
        int shift=Math.Max(1,ClientSize.Height-2*Font.Height);
        switch(key) {
            case Keys.Down:SetOffset(Offset+bar.SmallChange);break;
            case Keys.Up:SetOffset(Offset-bar.SmallChange);break;
            case Keys.PageDown:SetOffset(Offset+shift);break;
            case Keys.PageUp:SetOffset(Offset-shift);break;
            case Keys.Home:case Keys.Control|Keys.Home:SetOffset(0);break;
            case Keys.End:case Keys.Control|Keys.End:SetOffset(MaximumOffset);break;
            default:return false;
        }
        return true;
    }
    internal void Reveal(int page,float pdfTop) {
        float top=Math.Max(0,Math.Min(Book.PageHeight,pdfTop));
        SetOffset(Stride*page+(int)Math.Round((Book.PageHeight-top)*pageHeight/Book.PageHeight));
    }
    internal Point PointFor(int page,float x,float y) {
        Rectangle b=BoundsOf(page);
        return new Point(b.Left+(int)Math.Round(x*b.Width/Book.PageWidth),b.Top+(int)Math.Round((Book.PageHeight-y)*b.Height/Book.PageHeight));
    }
    EntryLink LinkAt(Point point) {
        if(book==null||!ClientRectangle.Contains(point))return null;
        int page=PageAt(Offset+point.Y);
       var b=BoundsOf(page);
        if(!b.Contains(point)||!cache.ContainsKey(page))return null;
        return book.Hit(page,(point.X-b.Left)*Book.PageWidth/b.Width,Book.PageHeight-(point.Y-b.Top)*Book.PageHeight/b.Height);
    }
    protected override void OnMouseMove(MouseEventArgs e) {base.OnMouseMove(e);Cursor=LinkAt(e.Location)==null?Cursors.Default:Cursors.Hand;}
    protected override void OnMouseDown(MouseEventArgs e) {base.OnMouseDown(e);if(e.Button==MouseButtons.Left)Focus();}
    protected override void OnMouseClick(MouseEventArgs e) {
        base.OnMouseClick(e);if(e.Button==MouseButtons.Left) ActivatePoint(e.Location);
    }
    internal void ActivatePoint(Point point) {var target=LinkAt(point);if(target!=null&&LinkClicked!=null)LinkClicked(target);}
    protected override void Dispose(bool disposing) {
        if(disposing) {foreach(var image in cache.Values)image.Dispose();cache.Clear();}
        base.Dispose(disposing);
    }
}
