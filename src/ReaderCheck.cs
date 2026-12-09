using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class ReaderCheck {
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd,uint message,IntPtr w,IntPtr l);
    static void Require(bool value,string reason) {if(!value)throw new InvalidDataException(reason);}
    static async Task WaitFor(ReadingSurface surface,int page) {
        var timer=Stopwatch.StartNew();
        while(!surface.IsRendered(page)&&timer.ElapsedMilliseconds<10000) await Task.Delay(25);
        Require(surface.IsRendered(page),"Page render timed out: "+(page+1));
    }
    static Point WordPoint(ReadingSurface surface,EntryLink link) {
        return surface.PointFor(link.Page,(link.Left+link.Right)/2,(link.Top+link.Bottom)/2);
    }
    static void Wheel(ReadingSurface surface,int delta) {
        var cursor=surface.PointToScreen(new Point(64,64));
        int coords=(cursor.X&65535)|((cursor.Y&65535)<<16);
        SendMessage(surface.Handle,0x020A,(IntPtr)(delta<<16),(IntPtr)coords);
    }
    static async Task WaitForSpeech(Func<string> spoken,string expected) {
        var watch=Stopwatch.StartNew();
        while(spoken()!=expected && watch.ElapsedMilliseconds<5000)await Task.Delay(10);
        Require(spoken()==expected,"Audio did not start: "+expected);
    }
    internal static async Task<string> Run(ReadingSurface surface,Book book,ToolStripTextBox term,Action search,Func<string> spoken,string log) {
        var result=new StringBuilder();
        await WaitFor(surface,0);
        Rectangle first=surface.BoundsOf(0);
        surface.SetOffset(first.Bottom-surface.ClientSize.Height/2-28);
        int before=surface.Offset;
        if(SystemInformation.MouseWheelScrollLines==0)surface.ScrollKey(Keys.Down);
        else Wheel(surface,-120);
        Require(surface.Offset>before,"Wheel did not scroll.");
        Require(surface.FirstPage==0&&surface.LastPage>=1,"Adjacent pages were not visible together.");
        await WaitFor(surface,1);
        before=surface.Offset;
        using(var screenshot=new Bitmap(surface.Width,surface.Height)) {
            surface.DrawToBitmap(screenshot,surface.ClientRectangle);
            screenshot.Save(Path.ChangeExtension(log,".png"),ImageFormat.Png);
        }
        result.AppendLine("Adjacent pages 1 and 2 rendered in the same viewport. Wheel advanced by pixels.");
        var last=book.Search("reproaching");
        Require(surface.ClientRectangle.Contains(WordPoint(surface,last)),"Review word outside viewport.");
        surface.ActivatePoint(WordPoint(surface,last));
        await WaitForSpeech(spoken,last.Word);
        Require(spoken()==last.Word&&before==surface.Offset,"In-place offline audio failed.");
        await Task.Delay(220);
        var indexLink=surface.PointFor(1,110,680);
        Require(surface.ClientRectangle.Contains(indexLink),"Alphabet index outside viewport.");
        surface.ActivatePoint(indexLink);
        await WaitFor(surface,2);
        Require(surface.FirstPage==2,"Index link on the lower page did not locate A.");
        var abbreviation=book.Search("abbreviation");
        surface.ActivatePoint(WordPoint(surface,abbreviation));
        await WaitForSpeech(spoken,abbreviation.Word);
        Require(spoken()==abbreviation.Word,"Click after cross-page scroll failed.");
        result.AppendLine("Both sides of the boundary accepted clicks. Played reproaching, followed the A index and played abbreviation.");
        await Task.Delay(220);
        before=surface.Offset;
        surface.ScrollKey(Keys.PageDown);
        int moved=surface.Offset-before;
        Require(moved>0&&moved<surface.ClientSize.Height&&moved<surface.BoundsOf(2).Height,"PageDown snapped to a new page.");
        surface.ScrollKey(Keys.End);
        Require(surface.LastPage==book.Pages-1&&surface.Offset==surface.MaximumOffset,"Bottom unreachable.");
        await WaitFor(surface,book.Pages-1);
        result.AppendLine("Viewport scroll and full-range scrollbar reached page "+book.Pages+" at offset "+surface.Offset+".");
        term.Text="zeal";search();await WaitFor(surface,book.Search("zeal").Page);
        await WaitForSpeech(spoken,"zeal");
        Require(spoken()=="zeal"&&surface.ClientRectangle.Contains(WordPoint(surface,book.Search("zeal"))),"Last-page search failed.");
        term.Text="constituent";search();await WaitFor(surface,book.Search("constituent").Page);
        await WaitForSpeech(spoken,"constituent");
        Require(spoken()=="constituent"&&surface.ClientRectangle.Contains(WordPoint(surface,book.Search("constituent"))),"Return search failed.");
        surface.ScrollKey(Keys.Home);
        Require(surface.Offset==0,"Beginning unreachable.");
        result.AppendLine("Search and speech worked on pages 93 and 1. Returned to the top.");
        var burst=new Task<int>[30];
        for(int i=0;i<burst.Length;i++)burst[i]=book.PlayAsync(i==29?"assert":(i%2==0?"correlate":"zeal"));
        int[] played=await Task.WhenAll(burst);
        for(int i=0;i<29;i++)Require(played[i]==0,"Obsolete clip still marked current.");
        Require(played[29]>0,"Latest clip failed to start.");
        result.AppendLine("Rapid switch: final WAV accepted, all 29 superseded requests discarded.");
        return result.ToString();
    }
}
